#!/usr/bin/env node
// ForeverTavern MCP server: read-only, stdio transport, no build step.
// Data source: https://forevertavern.net (unofficial WoW Forever fan database).
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

const ORIGIN = "https://forevertavern.net";
const HOST = "forevertavern.net";
const USER_AGENT = "ForeverTavern-MCP/1.0";
const MAX_REQUESTS = 55; // ForeverTavern allows 60 per minute per IP
const WINDOW_MS = 60_000;
const TIMEOUT_MS = 30_000;
const MAX_TEXT_CHARS = 400_000;
const MAX_REDIRECTS = 3;

// ---------- sliding 60-second rate limiter (serialized queue) ----------
const stamps = [];
let queue = Promise.resolve();

function acquireSlot() {
  const turn = queue.then(async () => {
    for (;;) {
      const now = Date.now();
      while (stamps.length > 0 && now - stamps[0] >= WINDOW_MS) stamps.shift();
      if (stamps.length < MAX_REQUESTS) {
        stamps.push(now);
        return;
      }
      const wait = WINDOW_MS - (now - stamps[0]) + 25;
      await new Promise((resolve) => setTimeout(resolve, wait));
    }
  });
  queue = turn.catch(() => {});
  return turn;
}

class ToolFailure extends Error {}

async function limitedGet(url, accept) {
  let current = new URL(url);
  for (let hop = 0; hop <= MAX_REDIRECTS; hop++) {
    assertAllowed(current);
    await acquireSlot();
    let res;
    try {
      res = await fetch(current, {
        method: "GET",
        redirect: "manual",
        headers: { "User-Agent": USER_AGENT, Accept: accept },
        signal: AbortSignal.timeout(TIMEOUT_MS),
      });
    } catch (err) {
      const reason = err && err.name === "TimeoutError" ? "request timed out after " + TIMEOUT_MS / 1000 + "s" : String((err && err.message) || err);
      throw new ToolFailure("Network error contacting ForeverTavern: " + reason);
    }
    if (res.status >= 300 && res.status < 400 && res.headers.get("location")) {
      current = new URL(res.headers.get("location"), current);
      continue;
    }
    return { res, finalUrl: current };
  }
  throw new ToolFailure("Too many redirects from ForeverTavern.");
}

function assertAllowed(u) {
  if (u.protocol !== "https:" || u.hostname !== HOST || u.port !== "" || u.username || u.password) {
    throw new ToolFailure("Refused: only https://" + HOST + " URLs are allowed.");
  }
}

async function failureForStatus(res, what) {
  const body = (await res.text().catch(() => "")).slice(0, 300).replace(/\s+/g, " ").trim();
  if (res.status === 404) return new ToolFailure("Not found (404): " + what + ". ForeverTavern does not have that. Do not fill the gap from WoW Classic memory; say it is not available there.");
  if (res.status === 429) {
    const ra = res.headers.get("retry-after");
    return new ToolFailure("Rate limited by ForeverTavern (429)." + (ra ? " Retry-After: " + ra + " seconds." : " Wait a minute and retry.") + " Limit is 60 requests per minute per IP.");
  }
  if (res.status === 400 || res.status === 422) return new ToolFailure("Bad request (" + res.status + ") for " + what + (body ? ": " + body : ""));
  return new ToolFailure("ForeverTavern returned HTTP " + res.status + " for " + what + (body ? ": " + body : ""));
}

// ---------- API helpers ----------
function buildApiUrl(pathTemplate, params, spec) {
  let path = pathTemplate;
  const query = new URLSearchParams();
  for (const [name, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === "") continue;
    if (spec.pathParams.includes(name)) {
      path = path.replace("{" + name + "}", encodeURIComponent(String(value)));
    } else {
      query.set(name, String(value));
    }
  }
  const qs = query.toString();
  return ORIGIN + path + (qs ? "?" + qs : "");
}

async function callApi(pathTemplate, params, spec) {
  const url = buildApiUrl(pathTemplate, params, spec);
  const { res } = await limitedGet(url, "application/json");
  if (!res.ok) throw await failureForStatus(res, url.slice(ORIGIN.length));
  const text = await res.text();
  let data;
  try {
    data = JSON.parse(text);
  } catch {
    throw new ToolFailure("ForeverTavern returned a non-JSON response for " + pathTemplate + ".");
  }
  return JSON.stringify(data, null, 2);
}

function toResult(text) {
  return { content: [{ type: "text", text }] };
}

function toError(err) {
  const message = err instanceof ToolFailure ? err.message : "Unexpected error: " + String((err && err.message) || err);
  return { isError: true, content: [{ type: "text", text: message }] };
}

// ---------- shared parameter schemas ----------
const lang = z.enum(["en", "fr"]).optional().describe("Label language: en (default) or fr");
const page = z.number().int().min(1).optional().describe("Page number (default 1)");
const perPage = z.number().int().min(1).max(200).optional().describe("Results per page (1-200)");
const numId = (what) => z.number().int().describe(what);

const TOOLS = [
  {
    name: "search",
    path: "/api/v1/search",
    description: "Universal ForeverTavern search (items, quests, NPCs, zones, guides, classes...). Free text such as 'frost mage build' or 'where to get peacebloom'. Returns typed results with URLs; follow the right result.",
    shape: { q: z.string().min(2).describe("Search text, 2+ characters"), lang },
  },
  {
    name: "list_items",
    path: "/api/v1/items",
    description: "List WoW Forever items with filters. q matches the start of the item name.",
    shape: {
      q: z.string().optional().describe("Start of the item name"),
      slot: z.string().optional().describe("Slot, e.g. head, feet, one-hand"),
      quality: z.string().optional().describe("POOR ... LEGENDARY"),
      min_level: z.number().int().optional().describe("Minimum required level"),
      max_level: z.number().int().optional().describe("Maximum required level"),
      lang, page, per_page: perPage,
    },
  },
  {
    name: "get_item",
    path: "/api/v1/items/{id}",
    pathParams: ["id"],
    description: "Get one item: stats and where to get it.",
    shape: { id: numId("Item id"), lang },
  },
  {
    name: "list_quests",
    path: "/api/v1/quests",
    description: "List quests, filtered by zone id, level range or faction.",
    shape: {
      zone: z.number().int().optional().describe("Zone id"),
      min_level: z.number().int().optional().describe("Minimum quest level"),
      max_level: z.number().int().optional().describe("Maximum quest level"),
      faction: z.enum(["alliance", "horde"]).optional().describe("alliance or horde"),
      lang, page, per_page: perPage,
    },
  },
  {
    name: "get_quest",
    path: "/api/v1/quests/{id}",
    pathParams: ["id"],
    description: "Get one quest: level, giver, objectives, rewards.",
    shape: { id: numId("Quest id"), lang },
  },
  {
    name: "list_zones",
    path: "/api/v1/zones",
    description: "List zones.",
    shape: { lang, page, per_page: perPage },
  },
  {
    name: "get_zone",
    path: "/api/v1/zones/{id}",
    pathParams: ["id"],
    description: "Get one zone.",
    shape: { id: numId("Zone id"), lang },
  },
  {
    name: "list_classes",
    path: "/api/v1/classes",
    description: "List playable classes with their ids (ids are needed for talents and for list_changes class filter).",
    shape: { lang },
  },
  {
    name: "get_class_talents",
    path: "/api/v1/classes/{id}/talents",
    pathParams: ["id"],
    description: "Get a class talent tree by class id. Optionally pass a build code (for example 5002--3) to validate it.",
    shape: { id: numId("Class id"), code: z.string().optional().describe("Talent build code to validate, e.g. 5002--3"), lang },
  },
  {
    name: "list_professions",
    path: "/api/v1/professions",
    description: "List professions with their ids.",
    shape: { lang },
  },
  {
    name: "get_profession",
    path: "/api/v1/professions/{id}",
    pathParams: ["id"],
    description: "Get one profession.",
    shape: { id: numId("Profession id"), lang },
  },
  {
    name: "get_profession_leveling",
    path: "/api/v1/professions/{id}/leveling",
    pathParams: ["id"],
    description: "Get the 1-300 leveling route for a profession. Costs are estimates from vendor prices.",
    shape: { id: numId("Profession id"), lang },
  },
  {
    name: "list_recipes",
    path: "/api/v1/recipes",
    description: "List profession recipes, filtered by profession id, category (English) or name prefix.",
    shape: {
      profession: z.number().int().optional().describe("Profession id"),
      category: z.string().optional().describe("Category name (English)"),
      q: z.string().optional().describe("Start of the recipe name"),
      lang, page, per_page: perPage,
    },
  },
  {
    name: "get_recipe",
    path: "/api/v1/recipes/{id}",
    pathParams: ["id"],
    description: "Get one recipe.",
    shape: { id: numId("Recipe id"), lang },
  },
  {
    name: "get_guide",
    path: "/api/v1/guides/{slug}",
    pathParams: ["slug"],
    description: "Get a written guide (leveling route, dungeon, reputation, event) by slug.",
    shape: { slug: z.string().min(1).describe("Guide slug"), lang },
  },
  {
    name: "list_changes",
    path: "/api/v1/changes",
    description: "List what WoW Forever changed versus WoW Classic, filtered by category, class id or change type.",
    shape: {
      category: z.string().optional().describe("talent, item, recipe, spell, race, profession"),
      class: z.number().int().optional().describe("Class id"),
      type: z.string().optional().describe("added, removed, buffed, nerfed, changed"),
      lang, page, per_page: perPage,
    },
  },
  {
    name: "list_news",
    path: "/api/v1/news",
    description: "List ForeverTavern news.",
    shape: { lang, page, per_page: perPage },
  },
];

const SERVER_INSTRUCTIONS = [
  "ForeverTavern (forevertavern.net) is an unofficial fan database for World of Warcraft: Forever (WoW Forever), built from the Battle.net API and game client tables.",
  "WoW Forever differs from WoW Classic: items, talents, quests and numbers have changed and hotfixes keep changing them. Answer from these tools, not from memory of WoW Classic.",
  "Do not fill gaps with WoW Classic facts. If ForeverTavern does not have a fact, say it is not available there. A value missing from a page is unknown, not zero.",
  "Item rankings are estimates from stat weights and profession costs are estimates from vendor prices; keep the caveats of the page. The site publishes no drop rates.",
  "Use search first to locate things by name, then follow the right result. Use fetch_page_markdown for sections outside the JSON API (hotfixes, dungeons, NPCs, hunter pets, addons, spec gear, class macros, PvP, legacy).",
  "Cite as 'ForeverTavern (forevertavern.net)' with a link to the page used. Game data comes from the Battle.net API (Blizzard Entertainment). Hotfix text is Blizzard's: attribute it to Blizzard.",
].join("\n");

const server = new McpServer({ name: "forevertavern", version: "1.0.0" }, { instructions: SERVER_INSTRUCTIONS });

for (const tool of TOOLS) {
  const spec = { pathParams: tool.pathParams ?? [] };
  server.registerTool(
    tool.name,
    {
      description: tool.description + " (Read-only GET " + tool.path + ")",
      inputSchema: tool.shape,
      annotations: { readOnlyHint: true, destructiveHint: false, idempotentHint: true, openWorldHint: true },
    },
    async (args) => {
      try {
        return toResult(await callApi(tool.path, args, spec));
      } catch (err) {
        return toError(err);
      }
    },
  );
}

// ---------- fetch_page_markdown ----------
function resolveRoute(input) {
  const raw = String(input).trim();
  if (!raw) throw new ToolFailure("route is empty.");
  let u;
  try {
    u = new URL(raw, ORIGIN + "/");
  } catch {
    throw new ToolFailure("Invalid route or URL: " + raw);
  }
  if (raw.startsWith("//") || /^[a-z][a-z0-9+.-]*:/i.test(raw)) {
    if (u.protocol !== "https:" || u.hostname !== HOST) throw new ToolFailure("Refused: only https://" + HOST + " pages can be fetched.");
  }
  assertAllowed(u);
  return u;
}

function withMarkdownPath(u) {
  const out = new URL(u.toString());
  out.hash = "";
  let p = out.pathname;
  if (p === "/" || p === "") {
    out.pathname = "/";
    return out;
  }
  if (p.length > 1 && p.endsWith("/")) p = p.replace(/\/+$/, "");
  const lower = p.toLowerCase();
  const isApi = lower === "/api" || lower.startsWith("/api/");
  if (!isApi && !lower.endsWith(".md") && !lower.endsWith(".txt") && !lower.endsWith(".json") && !lower.endsWith(".xml")) p += ".md";
  out.pathname = p;
  return out;
}

server.registerTool(
  "fetch_page_markdown",
  {
    description:
      "Fetch any ForeverTavern page as clean Markdown. Takes a route like /changes, /classes/shaman/changes, /hotfixes/2026-12-01, /dungeons/..., /npcs/..., /addons, or a full https://forevertavern.net/... URL (other hosts are refused). Appends .md to content routes automatically and sends Accept: text/markdown. Returns the canonical page URL followed by the Markdown.",
    inputSchema: { route: z.string().min(1).describe("Route such as /classes/shaman/changes, or a full https://forevertavern.net/... URL") },
    annotations: { readOnlyHint: true, destructiveHint: false, idempotentHint: true, openWorldHint: true },
  },
  async ({ route }) => {
    try {
      const target = withMarkdownPath(resolveRoute(route));
      const { res, finalUrl } = await limitedGet(target, "text/markdown, text/plain;q=0.9, */*;q=0.1");
      if (!res.ok) throw await failureForStatus(res, target.pathname);
      let text = await res.text();
      let note = "";
      if (text.length > MAX_TEXT_CHARS) {
        text = text.slice(0, MAX_TEXT_CHARS);
        note = "\n\n[Truncated at " + MAX_TEXT_CHARS + " characters. Fetch a narrower route for the rest.]";
      }
      const type = res.headers.get("content-type") || "";
      const warn = /text\/html/i.test(type) ? "[Warning: server returned HTML, not Markdown, for this route.]\n\n" : "";
      const canonical = new URL(finalUrl.toString());
      if (canonical.pathname.endsWith(".md")) canonical.pathname = canonical.pathname.slice(0, -3) || "/";
      return toResult("Source: " + canonical.toString() + "\nCite as: ForeverTavern (forevertavern.net)\n\n" + warn + text + note);
    } catch (err) {
      return toError(err);
    }
  },
);

await server.connect(new StdioServerTransport());
