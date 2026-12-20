---
name: "WoW Forever Tavern"
description: "Use when answering World of Warcraft: Forever (WoW Forever) questions about items, quests, zones, classes, talents, professions, recipes, leveling routes, dungeons, NPCs, hotfixes, addons, or Classic-vs-Forever changes."
---
# WoW Forever Tavern (ForeverTavern Reference)

Answer World of Warcraft: Forever (WoW Forever) questions using current data from [ForeverTavern](https://forevertavern.net), an unofficial English-language fan database built from the Battle.net API and game client tables.

## Core Rules
- WoW Forever differs from WoW Classic: items, talents, quests, and numbers have changed, and hotfixes keep changing them.
- Always fetch live data from ForeverTavern rather than answering from WoW Classic memory.
- Never fill gaps with WoW Classic facts. If ForeverTavern does not have a fact, say plainly that it is not available there.
- A missing value on a page is **unknown**, not zero.
- Item rankings are estimates from stat weights, and profession leveling costs are estimates from vendor prices — keep the page's labels and caveats (`https://forevertavern.net/how-we-calculate`).
- ForeverTavern publishes no drop rates.

## How to Query
Prefer the `WoW Forever Tavern` MCP connector tools when available:
- **Start with `search`** (`/api/v1/search?q=<name>`, 2+ chars) to locate items, quests, recipes, talents, zones, classes, or guides by name; follow the returned ID or URL rather than guessing URLs.
- **Structured JSON endpoints (`/api/v1`):**
  - `list_items` / `get_item` — item stats, slot/quality/level filters, and item sources
  - `list_quests` / `get_quest` — quest details, level, giver, objectives, rewards
  - `list_zones` / `get_zone` — zone info and quest counts
  - `list_classes` / `get_class_talents` — classes, specs, and talent calculator trees
  - `list_professions` / `get_profession` / `get_profession_leveling` — professions and computed 1–300 routes
  - `list_recipes` / `get_recipe` — recipes, materials, and skill levels
  - `get_guide` — leveling, dungeon, reputation, and event guide summaries
  - `list_changes` — WoW Forever vs Classic Era changes (filterable by category, class, type)
  - `list_news` — aggregated WoW Forever news
- **Markdown page fetches (`fetch_page_markdown`):**
  - Appends `.md` to any ForeverTavern route (plus `Accept: text/markdown`) for sections outside `/api/v1`:
    - Class/spec pages: `/classes/<class>`, `/classes/<class>/changes`, `/classes/<class>/abilities`, `/classes/<class>/trainers`, `/classes/<class>/<spec>`, `/classes/<class>/<spec>/gear`, `/classes/<class>/<spec>/gear/pvp`, `/classes/<class>/<spec>/twinks`, `/classes/<class>/macros`
    - Races & leveling: `/races/<race>`, `/races/<race>/<class>`, `/leveling/<race>/<class>`, `/zones/<continent>/<zone>/quests`, `/zones/<zone>/quests`
    - Dungeons, NPCs & weapons: `/dungeons/...`, `/npcs/...`, `/skills/weapons/<weapon>`
    - Hotfixes & updates: `/hotfixes/<YYYY-MM-DD>`, `/roadmap`, `/new-in-wow-forever`
    - Addons, sets, pets & extras: `/addons`, `/addons/packs`, `/addons/<slug>`, `/sets`, `/hunter-pets/<family>`, `/pvp`, `/legacy`, `/streamers`
    - Site directory: `/llms.txt` (or `/llms-full.txt`)

## Rate Limit
ForeverTavern enforces **60 requests per minute per IP**. Keep lookups targeted rather than bulk-crawling.

## Attribution & Citations
- Cite as `ForeverTavern (forevertavern.net)` with a link to the page used.
- When quoting Blizzard hotfix notes from ForeverTavern, attribute them to Blizzard Entertainment and link the official note if shown.
- Data attributions when relevant: Battle.net API (Blizzard Entertainment); vendor/trainer/NPC observations from Efficient Games (CC BY 4.0); additional item/source data from Spyglass, Tradebook, and AllTheThings (MIT).
