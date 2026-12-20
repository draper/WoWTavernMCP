# .NET on Grok Apps — Smoke Test

Minimal ASP.NET Core app used to check whether this environment can build and run server-side C#, and whether Grok Apps can host a live .NET runtime.

## Endpoints

- `GET /` — HTML status page rendered by C# with runtime, OS, and the current UTC timestamp
- `GET /api/health` — JSON `{ "ok": true, "runtime": "<FrameworkDescription>", "utc": "<iso>" }`

## Run locally

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --urls http://127.0.0.1:5080
```

Then open:

- http://127.0.0.1:5080/
- http://127.0.0.1:5080/api/health

If the host sets `PORT`, the app binds to `http://0.0.0.0:$PORT`.
