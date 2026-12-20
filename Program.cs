using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    await next();
});

app.MapGet("/", () =>
{
    var runtime = RuntimeInformation.FrameworkDescription;
    var os = RuntimeInformation.OSDescription;
    var utc = DateTime.UtcNow.ToString("O");

    var html = $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <meta http-equiv="Cache-Control" content="no-store" />
          <title>.NET on Grok Apps — Smoke Test</title>
          <style>
            :root {
              color-scheme: light;
              --bg: #f4f1ea;
              --card: #fffdf8;
              --ink: #1c1915;
              --muted: #5c564c;
              --line: #ddd4c4;
              --accent: #0f6b4c;
              --accent-soft: #e5f4ee;
            }
            * { box-sizing: border-box; }
            body {
              margin: 0;
              min-height: 100vh;
              font-family: "Iowan Old Style", "Palatino Linotype", Palatino, "Times New Roman", serif;
              background:
                radial-gradient(1200px 500px at 10% -10%, #efe6d4 0%, transparent 55%),
                var(--bg);
              color: var(--ink);
            }
            main {
              max-width: 42rem;
              margin: 0 auto;
              padding: 3.5rem 1.25rem 4rem;
            }
            .badge {
              display: inline-block;
              font-family: ui-sans-serif, system-ui, sans-serif;
              font-size: 0.75rem;
              letter-spacing: 0.08em;
              text-transform: uppercase;
              color: var(--accent);
              background: var(--accent-soft);
              border: 1px solid #b7dccb;
              border-radius: 999px;
              padding: 0.3rem 0.7rem;
              margin-bottom: 1rem;
            }
            h1 {
              font-size: clamp(1.8rem, 4vw, 2.4rem);
              line-height: 1.15;
              margin: 0 0 0.6rem;
              font-weight: 600;
            }
            p.lead {
              margin: 0 0 1.75rem;
              color: var(--muted);
              font-size: 1.05rem;
            }
            dl {
              margin: 0;
              background: var(--card);
              border: 1px solid var(--line);
              border-radius: 1rem;
              overflow: hidden;
              box-shadow: 0 10px 30px rgba(40, 32, 18, 0.06);
            }
            .row {
              display: grid;
              grid-template-columns: 10.5rem 1fr;
              gap: 0.75rem;
              padding: 1rem 1.15rem;
              border-top: 1px solid var(--line);
            }
            .row:first-child { border-top: 0; }
            dt {
              font-family: ui-sans-serif, system-ui, sans-serif;
              font-size: 0.78rem;
              letter-spacing: 0.04em;
              text-transform: uppercase;
              color: var(--muted);
              padding-top: 0.2rem;
            }
            dd {
              margin: 0;
              font-family: ui-monospace, "Cascadia Code", "SFMono-Regular", Menlo, Consolas, monospace;
              font-size: 0.95rem;
              word-break: break-word;
            }
            footer {
              margin-top: 1.25rem;
              font-family: ui-sans-serif, system-ui, sans-serif;
              font-size: 0.9rem;
              color: var(--muted);
            }
            a { color: var(--accent); }
            @media (max-width: 640px) {
              .row { grid-template-columns: 1fr; gap: 0.25rem; }
            }
          </style>
        </head>
        <body>
          <main>
            <div class="badge">Live server-side C#</div>
            <h1>.NET on Grok Apps — Smoke Test</h1>
            <p class="lead">This page is rendered by ASP.NET Core on each request. Refresh to confirm the UTC timestamp changes.</p>
            <dl>
              <div class="row">
                <dt>Runtime</dt>
                <dd>{{WebUtility.HtmlEncode(runtime)}}</dd>
              </div>
              <div class="row">
                <dt>Server OS</dt>
                <dd>{{WebUtility.HtmlEncode(os)}}</dd>
              </div>
              <div class="row">
                <dt>Server UTC</dt>
                <dd>{{WebUtility.HtmlEncode(utc)}}</dd>
              </div>
            </dl>
            <footer>
              Health check: <a href="/api/health">/api/health</a>
            </footer>
          </main>
        </body>
        </html>
        """;

    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapGet("/api/health", () =>
{
    var payload = new
    {
        ok = true,
        runtime = RuntimeInformation.FrameworkDescription,
        utc = DateTime.UtcNow.ToString("O")
    };

    return Results.Json(payload, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });
});

app.Run();
