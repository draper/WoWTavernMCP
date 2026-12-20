using System.Runtime.InteropServices;
using Microsoft.AspNetCore.HttpOverrides;
using WoWTavernMCP.Components;
using WoWTavernMCP.Mcp;
using WoWTavernMCP.Services;

var builder = WebApplication.CreateBuilder(args);

// Hosted environments inject PORT and expect the process to bind on all interfaces.
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services
    .AddHttpClient<ForeverTavernClient>(http =>
    {
        http.BaseAddress = new Uri(ForeverTavernClient.Origin);
        http.Timeout = ForeverTavernClient.RequestTimeout;
        http.DefaultRequestHeaders.UserAgent.ParseAdd(ForeverTavernClient.UserAgent);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<McpHandler>();

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseAntiforgery();
app.MapStaticAssets();

app.MapGet("/api/health", () => Results.Json(new
{
    status = "ok",
    server = McpHandler.ServerName,
    version = McpHandler.ServerVersion,
    runtime = RuntimeInformation.FrameworkDescription,
    tools = McpToolRegistry.Tools.Count,
}));

app.MapPost("/mcp", async (HttpContext http, McpHandler mcp) =>
{
    using var reader = new StreamReader(http.Request.Body);
    var reply = await mcp.HandleAsync(await reader.ReadToEndAsync(), http.RequestAborted);
    return reply is null
        ? Results.StatusCode(StatusCodes.Status202Accepted)
        : Results.Text(reply, "application/json");
});

app.MapMethods("/mcp", ["GET", "DELETE"], () =>
    Results.StatusCode(StatusCodes.Status405MethodNotAllowed));

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
