using System.Text.Json.Nodes;

namespace WoWTavernMCP.Mcp;

/// <summary>One input parameter of a tool. Mirrors a single JSON Schema property.</summary>
public sealed record ToolParam(
    string Name,
    string Type,
    string Description,
    bool Required = false,
    bool InPath = false,
    string[]? Enum = null,
    int? Min = null,
    int? Max = null,
    int? MinLength = null);

/// <summary>A read-only tool. <see cref="Path"/> is the API route; null means the tool fetches Markdown pages.</summary>
public sealed record ToolSpec(string Name, string? Path, string Description, ToolParam[] Params, string ExampleArguments)
{
    public JsonObject ToJson()
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var p in Params)
        {
            var prop = new JsonObject { ["type"] = p.Type };
            if (p.Enum is not null) prop["enum"] = new JsonArray(p.Enum.Select(e => (JsonNode)e).ToArray());
            if (p.MinLength is { } minLength) prop["minLength"] = minLength;
            if (p.Min is { } min) prop["minimum"] = min;
            if (p.Max is { } max) prop["maximum"] = max;
            prop["description"] = p.Description;
            properties[p.Name] = prop;
            if (p.Required) required.Add(p.Name);
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0) schema["required"] = required;
        schema["additionalProperties"] = false;
        schema["$schema"] = "http://json-schema.org/draft-07/schema#";

        return new JsonObject
        {
            ["name"] = Name,
            ["description"] = Description,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject
            {
                ["readOnlyHint"] = true,
                ["destructiveHint"] = false,
                ["idempotentHint"] = true,
                ["openWorldHint"] = true,
            },
        };
    }
}

/// <summary>The 18 ForeverTavern tools: 17 JSON API wrappers plus a Markdown page fetcher.</summary>
public static class McpToolRegistry
{
    public const string Instructions =
        "ForeverTavern (forevertavern.net) is an unofficial fan database for World of Warcraft: Forever (WoW Forever), built from the Battle.net API and game client tables.\n" +
        "WoW Forever differs from WoW Classic: items, talents, quests and numbers have changed and hotfixes keep changing them. Answer from these tools, not from memory of WoW Classic.\n" +
        "Do not fill gaps with WoW Classic facts. If ForeverTavern does not have a fact, say it is not available there. A value missing from a page is unknown, not zero.\n" +
        "Item rankings are estimates from stat weights and profession costs are estimates from vendor prices; keep the caveats of the page. The site publishes no drop rates.\n" +
        "Use search first to locate things by name, then follow the right result. Use fetch_page_markdown for sections outside the JSON API (hotfixes, dungeons, NPCs, hunter pets, addons, spec gear, class macros, PvP, legacy).\n" +
        "Cite as 'ForeverTavern (forevertavern.net)' with a link to the page used. Game data comes from the Battle.net API (Blizzard Entertainment). Hotfix text is Blizzard's: attribute it to Blizzard.";

    static readonly ToolParam Lang = new("lang", "string", "Label language: en (default) or fr", Enum: ["en", "fr"]);
    static readonly ToolParam Page = new("page", "integer", "Page number (default 1)", Min: 1);
    static readonly ToolParam PerPage = new("per_page", "integer", "Results per page (1-200)", Min: 1, Max: 200);

    static ToolParam Id(string what) => new("id", "integer", what, Required: true, InPath: true);
    static ToolParam Int(string name, string description) => new(name, "integer", description);
    static ToolParam Str(string name, string description) => new(name, "string", description);

    static ToolSpec Api(string name, string path, string description, string example, params ToolParam[] parameters) =>
        new(name, path, description + " (Read-only GET " + path + ")", parameters, example);

    public static IReadOnlyList<ToolSpec> Tools { get; } =
    [
        Api("search", "/api/v1/search",
            "Universal ForeverTavern search (items, quests, NPCs, zones, guides, classes...). Free text such as 'frost mage build' or 'where to get peacebloom'. Returns typed results with URLs; follow the right result.",
            """{ "q": "peacebloom" }""",
            new("q", "string", "Search text, 2+ characters", Required: true, MinLength: 2), Lang),

        Api("list_items", "/api/v1/items", "List WoW Forever items with filters. q matches the start of the item name.",
            """{ "q": "Linen", "per_page": 5 }""",
            Str("q", "Start of the item name"),
            Str("slot", "Slot, e.g. head, feet, one-hand"),
            Str("quality", "POOR ... LEGENDARY"),
            Int("min_level", "Minimum required level"),
            Int("max_level", "Maximum required level"),
            Lang, Page, PerPage),

        Api("get_item", "/api/v1/items/{id}", "Get one item: stats and where to get it.",
            """{ "id": 2589 }""", Id("Item id"), Lang),

        Api("list_quests", "/api/v1/quests", "List quests, filtered by zone id, level range or faction.",
            """{ "min_level": 10, "max_level": 12, "per_page": 5 }""",
            Int("zone", "Zone id"),
            Int("min_level", "Minimum quest level"),
            Int("max_level", "Maximum quest level"),
            new("faction", "string", "alliance or horde", Enum: ["alliance", "horde"]),
            Lang, Page, PerPage),

        Api("get_quest", "/api/v1/quests/{id}", "Get one quest: level, giver, objectives, rewards.",
            """{ "id": 783 }""", Id("Quest id"), Lang),

        Api("list_zones", "/api/v1/zones", "List zones.", """{ "per_page": 5 }""", Lang, Page, PerPage),

        Api("get_zone", "/api/v1/zones/{id}", "Get one zone.", """{ "id": 12 }""", Id("Zone id"), Lang),

        Api("list_classes", "/api/v1/classes",
            "List playable classes with their ids (ids are needed for talents and for list_changes class filter).",
            "{}", Lang),

        Api("get_class_talents", "/api/v1/classes/{id}/talents",
            "Get a class talent tree by class id. Optionally pass a build code (for example 5002--3) to validate it.",
            """{ "id": 7 }""",
            Id("Class id"), Str("code", "Talent build code to validate, e.g. 5002--3"), Lang),

        Api("list_professions", "/api/v1/professions", "List professions with their ids.", "{}", Lang),

        Api("get_profession", "/api/v1/professions/{id}", "Get one profession.",
            """{ "id": 171 }""", Id("Profession id"), Lang),

        Api("get_profession_leveling", "/api/v1/professions/{id}/leveling",
            "Get the 1-300 leveling route for a profession. Costs are estimates from vendor prices.",
            """{ "id": 171 }""", Id("Profession id"), Lang),

        Api("list_recipes", "/api/v1/recipes",
            "List profession recipes, filtered by profession id, category (English) or name prefix.",
            """{ "profession": 171, "per_page": 5 }""",
            Int("profession", "Profession id"),
            Str("category", "Category name (English)"),
            Str("q", "Start of the recipe name"),
            Lang, Page, PerPage),

        Api("get_recipe", "/api/v1/recipes/{id}", "Get one recipe.",
            """{ "id": 1353 }""", Id("Recipe id"), Lang),

        Api("get_guide", "/api/v1/guides/{slug}",
            "Get a written guide (leveling route, dungeon, reputation, event) by slug.",
            """{ "slug": "leveling" }""",
            new("slug", "string", "Guide slug", Required: true, InPath: true, MinLength: 1), Lang),

        Api("list_changes", "/api/v1/changes",
            "List what WoW Forever changed versus WoW Classic, filtered by category, class id or change type.",
            """{ "category": "talent", "per_page": 5 }""",
            Str("category", "talent, item, recipe, spell, race, profession"),
            Int("class", "Class id"),
            Str("type", "added, removed, buffed, nerfed, changed"),
            Lang, Page, PerPage),

        Api("list_news", "/api/v1/news", "List ForeverTavern news.", """{ "per_page": 3 }""", Lang, Page, PerPage),

        new ToolSpec("fetch_page_markdown", null,
            "Fetch any ForeverTavern page as clean Markdown. Takes a route like /changes, /classes/shaman/changes, /hotfixes/2026-12-01, /dungeons/..., /npcs/..., /addons, or a full https://forevertavern.net/... URL (other hosts are refused). Appends .md to content routes automatically and sends Accept: text/markdown. Returns the canonical page URL followed by the Markdown.",
            [new("route", "string", "Route such as /classes/shaman/changes, or a full https://forevertavern.net/... URL", Required: true, MinLength: 1)],
            """{ "route": "/changes" }"""),
    ];

    public static ToolSpec? Find(string name) => Tools.FirstOrDefault(t => t.Name == name);
}
