# WoWTavernMCP

A minimal Blazor WebAssembly (.NET 10) app. The C# code is compiled to WebAssembly and runs entirely in the browser, so the published output is plain static files that any static host can serve. No server-side .NET runtime is needed.

The home page shows the live .NET runtime version, OS and architecture, the current UTC time, and a button that updates a counter and the timestamp to show C# executing client-side.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Run locally

```bash
dotnet run
```

Then open the URL printed in the console (for example `http://localhost:5247`).

## Publish static files

```bash
dotnet publish -c Release -o publish
```

The static site is in `publish/wwwroot`. Serve that folder with any static file server, for example:

```bash
cd publish/wwwroot
python3 -m http.server 8080
```

## Project layout

- `WoWTavernWasm.csproj` - Blazor WebAssembly project (`net10.0`)
- `Program.cs` - host setup
- `Pages/Home.razor` - home page
- `wwwroot/` - `index.html` and styles
