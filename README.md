# WoW Forever Tavern

A read-only [Model Context Protocol](https://modelcontextprotocol.io) server and companion skill for **World of Warcraft: Forever**, backed by [ForeverTavern](https://forevertavern.net), an unofficial English-language fan database.

WoW Forever differs from WoW Classic: items, talents, quests and numbers have changed, and hotfixes keep changing them. This plugin gives your MCP client live ForeverTavern data to answer from, plus a skill that tells it to stay off Classic memory, say when a fact is not available, and cite its sources.

Author: Ed Draper. License: MIT.

## What is in the box

- `server.mjs`: a plain Node.js ESM stdio MCP server (Node 18 or newer, no build step).
- `skills/wow-forever-tavern/SKILL.md`: the companion skill with the ForeverTavern route map and citation rules.
- `plugin.json` and `.cursor-plugin/plugin.json`: the plugin manifest.
- `mcp.json`: the MCP server configuration (runs the server through `npx`).
- `assets/logo.svg`: the plugin logo.

## Tools (18, all read-only GET)

| Tool | Endpoint |
| --- | --- |
| `search` | /api/v1/search |
| `list_items` | /api/v1/items |
| `get_item` | /api/v1/items/{id} |
| `list_quests` | /api/v1/quests |
| `get_quest` | /api/v1/quests/{id} |
| `list_zones` | /api/v1/zones |
| `get_zone` | /api/v1/zones/{id} |
| `list_classes` | /api/v1/classes |
| `get_class_talents` | /api/v1/classes/{id}/talents |
| `list_professions` | /api/v1/professions |
| `get_profession` | /api/v1/professions/{id} |
| `get_profession_leveling` | /api/v1/professions/{id}/leveling |
| `list_recipes` | /api/v1/recipes |
| `get_recipe` | /api/v1/recipes/{id} |
| `get_guide` | /api/v1/guides/{slug} |
| `list_changes` | /api/v1/changes |
| `list_news` | /api/v1/news |
| `fetch_page_markdown` | any ForeverTavern page as Markdown |

`fetch_page_markdown` takes a route such as `/classes/shaman/changes` or a full `https://forevertavern.net/...` URL. Any other host is refused. It appends `.md` to content routes, sends `Accept: text/markdown`, and returns the canonical page URL followed by the Markdown. Use it for pages outside the JSON API: hotfixes, dungeons, NPCs, hunter pets, addons, spec gear, and more.

Errors come back as MCP tool errors: 404 (not available on ForeverTavern), 429 (with Retry-After), other non-200 statuses, timeouts, and refused hosts.

## Run locally

```bash
npm install
node server.mjs
```

The server speaks MCP over stdio, so point an MCP client at it:

```json
{ "command": "node", "args": ["/path/to/wow-forever-tavern-mcp/server.mjs"] }
```

Once `wow-forever-tavern-mcp` is published to npm, `npx -y wow-forever-tavern-mcp` works out of the box, and that is what `mcp.json` uses.

## Reviewer test steps

1. Install the plugin (or run `node server.mjs` from a clone after `npm install`).
2. Confirm 18 tools are listed.
3. Ask: "What is the best agility food for a level 31 character in WoW Forever?" The answer should come from ForeverTavern recipe and item data, with a citation link.
4. Ask: "Look up the item Heavy Crocolisk Stew." The client should call `search`, then `get_item`.
5. Ask: "Tell me about the zone Duskwood and its quests." The client should call `search` or `list_zones`, then `get_zone`.
6. Ask: "What is the cheapest route to level Cooking from 1 to 300?" The client should call `list_professions` and `get_profession_leveling`, and keep the page's note that costs are estimates.
7. Ask: "What changed for Shamans compared with Classic?" The client should call `fetch_page_markdown` with `/classes/shaman/changes`.
8. Ask for a fact the site does not publish (for example, drop rates). The client should say it is not available on ForeverTavern.

## Publishing

1. `npm publish` to release `wow-forever-tavern-mcp` to npm (the `mcp.json` configuration depends on it).
2. Change the repository visibility to public when ready.
3. Submit the repository at <https://grok.com/marketplace/submit-a-plugin>.

## Rate limit

ForeverTavern allows 60 requests per minute per IP. The server has a built-in sliding 60-second limiter capped at 55 requests per 60 seconds, so it stays under that limit. Excess calls wait in a queue. Because the server runs on each user's own machine, every user has their own per-IP allowance.

## Attribution

Data comes from [ForeverTavern (forevertavern.net)](https://forevertavern.net), an unofficial fan database. This project is not affiliated with ForeverTavern or Blizzard Entertainment. Cite ForeverTavern with a link to the page used.

ForeverTavern's upstream sources:

- Game data from the Battle.net API (Blizzard Entertainment).
- Vendor, trainer and NPC observations from [Efficient Games](https://efficient.games), licensed under CC BY 4.0, changed by ForeverTavern.
- Item data from [Spyglass](https://github.com/Karl-HeinzSchneider/WoW-Spyglass) by Karl-HeinzSchneider (MIT).
- [Tradebook](https://github.com/TankerALane/Tradebook) (MIT).
- [AllTheThings](https://github.com/ATTWoWAddon/AllTheThings) (MIT).
- Hotfix text quoted on ForeverTavern is Blizzard Entertainment's.

World of Warcraft is a trademark of Blizzard Entertainment, Inc.
