using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WoWTavernMCP.Services;

/// <summary>A failure that is safe to show to the caller of a tool.</summary>
public sealed class ToolFailure(string message) : Exception(message);

/// <summary>Read-only client for https://forevertavern.net. Only that host is ever contacted.</summary>
public sealed partial class ForeverTavernClient(HttpClient http)
{
    public const string Origin = "https://forevertavern.net";
    public const string UserAgent = "ForeverTavern-MCP/1.0";
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    const string Host = "forevertavern.net";
    const int MaxRedirects = 3;
    const int MaxTextChars = 400_000;

    // ForeverTavern allows 60 requests per minute per IP; stay under it.
    static readonly SlidingWindowLimiter Limiter = new(maxRequests: 55, TimeSpan.FromSeconds(60));

    static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>GET a JSON API route and return the response re-serialized with indentation.</summary>
    public async Task<string> GetApiAsync(
        string pathTemplate,
        IReadOnlyDictionary<string, string> pathValues,
        IEnumerable<KeyValuePair<string, string>> query,
        CancellationToken ct)
    {
        var url = BuildApiUrl(pathTemplate, pathValues, query);
        var (response, _) = await GetAsync(new Uri(url), "application/json", ct);
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await FailureForStatusAsync(response, url[Origin.Length..]);

            var text = await response.Content.ReadAsStringAsync(ct);
            try
            {
                return JsonNode.Parse(text)?.ToJsonString(Pretty) ?? "null";
            }
            catch (JsonException)
            {
                throw new ToolFailure($"ForeverTavern returned a non-JSON response for {pathTemplate}.");
            }
        }
    }

    /// <summary>Fetch any ForeverTavern page as Markdown, prefixed with its canonical URL.</summary>
    public async Task<string> FetchPageMarkdownAsync(string route, CancellationToken ct)
    {
        var target = WithMarkdownPath(ResolveRoute(route));
        var (response, finalUrl) = await GetAsync(target, "text/markdown, text/plain;q=0.9, */*;q=0.1", ct);
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await FailureForStatusAsync(response, target.AbsolutePath);

            var text = await response.Content.ReadAsStringAsync(ct);
            var note = "";
            if (text.Length > MaxTextChars)
            {
                text = text[..MaxTextChars];
                note = $"\n\n[Truncated at {MaxTextChars} characters. Fetch a narrower route for the rest.]";
            }

            var type = response.Content.Headers.ContentType?.ToString() ?? "";
            var warn = type.Contains("text/html", StringComparison.OrdinalIgnoreCase)
                ? "[Warning: server returned HTML, not Markdown, for this route.]\n\n"
                : "";

            var path = finalUrl.AbsolutePath;
            if (path.EndsWith(".md", StringComparison.Ordinal))
                path = path.Length > 3 ? path[..^3] : "/";
            var canonical = Origin + path + finalUrl.Query;

            return $"Source: {canonical}\nCite as: ForeverTavern (forevertavern.net)\n\n{warn}{text}{note}";
        }
    }

    // ---------- URL building ----------

    static string BuildApiUrl(
        string pathTemplate,
        IReadOnlyDictionary<string, string> pathValues,
        IEnumerable<KeyValuePair<string, string>> query)
    {
        var path = pathTemplate;
        foreach (var (name, value) in pathValues)
            path = path.Replace("{" + name + "}", Uri.EscapeDataString(value));

        var qs = string.Join("&", query.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        return Origin + path + (qs.Length > 0 ? "?" + qs : "");
    }

    static Uri ResolveRoute(string input)
    {
        var raw = input.Trim();
        if (raw.Length == 0) throw new ToolFailure("route is empty.");

        if (!Uri.TryCreate(new Uri(Origin + "/"), raw, out var uri))
            throw new ToolFailure($"Invalid route or URL: {raw}");

        if (raw.StartsWith("//") || SchemePrefix().IsMatch(raw))
        {
            if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != Host)
                throw new ToolFailure($"Refused: only https://{Host} pages can be fetched.");
        }

        AssertAllowed(uri);
        return uri;
    }

    static Uri WithMarkdownPath(Uri uri)
    {
        var path = uri.AbsolutePath;
        if (path is "/" or "") return new Uri(Origin + "/" + uri.Query);

        if (path.Length > 1) path = path.TrimEnd('/');
        var lower = path.ToLowerInvariant();
        var isApi = lower == "/api" || lower.StartsWith("/api/", StringComparison.Ordinal);
        var hasExtension = lower.EndsWith(".md") || lower.EndsWith(".txt") || lower.EndsWith(".json") || lower.EndsWith(".xml");
        if (!isApi && !hasExtension) path += ".md";

        return new Uri(Origin + path + uri.Query);
    }

    static void AssertAllowed(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != Host || !uri.IsDefaultPort || uri.UserInfo.Length > 0)
            throw new ToolFailure($"Refused: only https://{Host} URLs are allowed.");
    }

    [GeneratedRegex("^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase)]
    private static partial Regex SchemePrefix();

    // ---------- transport ----------

    async Task<(HttpResponseMessage Response, Uri FinalUrl)> GetAsync(Uri url, string accept, CancellationToken ct)
    {
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            AssertAllowed(current);
            await Limiter.WaitAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.TryAddWithoutValidation("Accept", accept);

            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new ToolFailure($"Network error contacting ForeverTavern: request timed out after {RequestTimeout.TotalSeconds:0}s");
            }
            catch (HttpRequestException ex)
            {
                throw new ToolFailure($"Network error contacting ForeverTavern: {ex.Message}");
            }

            if (response.StatusCode is >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest
                && response.Headers.Location is { } location)
            {
                response.Dispose();
                current = new Uri(current, location);
                continue;
            }

            return (response, current);
        }

        throw new ToolFailure("Too many redirects from ForeverTavern.");
    }

    static async Task<ToolFailure> FailureForStatusAsync(HttpResponseMessage response, string what)
    {
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync();
        body = Whitespace().Replace(body.Length > 300 ? body[..300] : body, " ").Trim();

        return status switch
        {
            404 => new ToolFailure($"Not found (404): {what}. ForeverTavern does not have that. Do not fill the gap from WoW Classic memory; say it is not available there."),
            429 => new ToolFailure("Rate limited by ForeverTavern (429)."
                + (response.Headers.RetryAfter?.Delta is { } delta
                    ? $" Retry-After: {delta.TotalSeconds:0} seconds."
                    : " Wait a minute and retry.")
                + " Limit is 60 requests per minute per IP."),
            400 or 422 => new ToolFailure($"Bad request ({status}) for {what}" + (body.Length > 0 ? ": " + body : "")),
            _ => new ToolFailure($"ForeverTavern returned HTTP {status} for {what}" + (body.Length > 0 ? ": " + body : "")),
        };
    }

    [GeneratedRegex("\\s+")]
    private static partial Regex Whitespace();
}

/// <summary>Sliding-window rate limiter; callers wait in arrival order until a slot frees up.</summary>
sealed class SlidingWindowLimiter(int maxRequests, TimeSpan window)
{
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Queue<long> stamps = new();

    public async Task WaitAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            while (true)
            {
                var now = Stopwatch.GetTimestamp();
                while (stamps.Count > 0 && Stopwatch.GetElapsedTime(stamps.Peek(), now) >= window)
                    stamps.Dequeue();

                if (stamps.Count < maxRequests)
                {
                    stamps.Enqueue(now);
                    return;
                }

                var wait = window - Stopwatch.GetElapsedTime(stamps.Peek(), now) + TimeSpan.FromMilliseconds(25);
                await Task.Delay(wait, ct);
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
