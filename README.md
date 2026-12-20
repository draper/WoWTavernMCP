# WoWTavernMCP

A read-only [Model Context Protocol](https://modelcontextprotocol.io) server for [ForeverTavern](https://forevertavern.net), the unofficial WoW Forever fan database. It is a plain ASP.NET Core app on .NET 10 with no NuGet packages: MCP is JSON-RPC 2.0 over HTTP POST, handled with `System.Text.Json`. A Blazor page on `/` shows the server status, lists every tool and lets you run one from the browser.

## Run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
dotnet run
```

The console prints `Now listening on: http://localhost:5247`. `dotnet run` uses the Development environment, which is what serves the Blazor script from an unpublished build. To run in Production, publish first: `dotnet publish -c Release -o publish` and then `dotnet publish/WoWTavernMCP.dll`.

If the `PORT` environment variable is set, the process listens on `http://0.0.0.0:$PORT` instead of the launch profile URL.

## Docker

```bash
docker build -t wowtavernmcp .
docker run --rm -p 8080:8080 wowtavernmcp
```

The container listens on port 8080 by default, or on `PORT` when that variable is set.

| URL | Purpose |
| --- | --- |
| `http://localhost:5247/` | Status page and tool tester |
| `http://localhost:5247/mcp` | MCP endpoint (`POST`, JSON-RPC 2.0) |
| `http://localhost:5247/api/health` | Health check (JSON) |

## Try it with curl

```bash
# initialize
curl -s http://localhost:5247/mcp -H 'Content-Type: application/json' -d '{
  "jsonrpc": "2.0", "id": 1, "method": "initialize",
  "params": { "protocolVersion": "2025-03-26", "capabilities": {}, "clientInfo": { "name": "curl", "version": "1.0" } }
}'

# list the tools
curl -s http://localhost:5247/mcp -H 'Content-Type: application/json' -d '{
  "jsonrpc": "2.0", "id": 2, "method": "tools/list"
}'

# call a tool
curl -s http://localhost:5247/mcp -H 'Content-Type: application/json' -d '{
  "jsonrpc": "2.0", "id": 3, "method": "tools/call",
  "params": { "name": "search", "arguments": { "q": "peacebloom" } }
}'
```

Supported methods: `initialize`, `ping`, `tools/list`, `tools/call`. Requests without an `id` (such as `notifications/initialized`) get `202 Accepted` with no body. Unknown methods return `-32601`; unknown tools and invalid arguments return `-32602`. A tool that fails (network error, 404, rate limit) returns a normal result with `isError: true`.

## Tools

All tools are read-only. Only `https://forevertavern.net` is contacted, at most 55 requests per minute (the site allows 60 per IP).

| Tool | Endpoint |
| --- | --- |
| `search` | `GET /api/v1/search` |
| `list_items` | `GET /api/v1/items` |
| `get_item` | `GET /api/v1/items/{id}` |
| `list_quests` | `GET /api/v1/quests` |
| `get_quest` | `GET /api/v1/quests/{id}` |
| `list_zones` | `GET /api/v1/zones` |
| `get_zone` | `GET /api/v1/zones/{id}` |
| `list_classes` | `GET /api/v1/classes` |
| `get_class_talents` | `GET /api/v1/classes/{id}/talents` |
| `list_professions` | `GET /api/v1/professions` |
| `get_profession` | `GET /api/v1/professions/{id}` |
| `get_profession_leveling` | `GET /api/v1/professions/{id}/leveling` |
| `list_recipes` | `GET /api/v1/recipes` |
| `get_recipe` | `GET /api/v1/recipes/{id}` |
| `get_guide` | `GET /api/v1/guides/{slug}` |
| `list_changes` | `GET /api/v1/changes` |
| `list_news` | `GET /api/v1/news` |
| `fetch_page_markdown` | Any ForeverTavern page as Markdown |

## Layout

- `Program.cs` - service wiring and endpoints
- `Services/ForeverTavernClient.cs` - typed HTTP client, rate limiter, URL building
- `Mcp/McpToolRegistry.cs` - the tool definitions and JSON schemas
- `Mcp/McpHandler.cs` - JSON-RPC 2.0 handling and tool dispatch
- `Components/` - Blazor status page and tool tester
- `Dockerfile` - multi-stage image that publishes and runs the app on .NET 10

## Contact

Built by **Ed Draper**. Interested in custom WoW Forever data tooling, MCP servers, or .NET integrations? Reach out via [github.com/draper](https://github.com/draper) or open an issue on this repository.

