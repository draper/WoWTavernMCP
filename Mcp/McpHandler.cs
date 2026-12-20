using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WoWTavernMCP.Services;

namespace WoWTavernMCP.Mcp;

/// <summary>Raised for arguments that do not match a tool's input schema (JSON-RPC -32602).</summary>
public sealed class InvalidParamsException(string message) : Exception(message);

/// <summary>JSON-RPC 2.0 handler implementing the MCP request/response methods over HTTP POST.</summary>
public sealed class McpHandler(IServiceProvider services)
{
    public const string ServerName = "WoWTavernMCP";
    public const string ServerVersion = "1.0.0";
    const string DefaultProtocol = "2025-03-26";
    static readonly string[] SupportedProtocols = ["2025-06-18", "2025-03-26", "2024-11-05"];

    static readonly JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    const int ParseError = -32700;
    const int InvalidRequest = -32600;
    const int MethodNotFound = -32601;
    const int InvalidParams = -32602;

    /// <summary>Handles one request body. Returns the response JSON, or null for a notification (HTTP 202).</summary>
    public async Task<string?> HandleAsync(string body, CancellationToken ct)
    {
        JsonNode? request;
        try
        {
            request = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return Error(null, ParseError, "Parse error").ToJsonString(Compact);
        }

        if (request is not JsonObject message || message["method"]?.GetValue<string>() is not { } method)
            return Error(null, InvalidRequest, "Invalid Request").ToJsonString(Compact);

        var id = message["id"]?.DeepClone();
        if (message["id"] is null) return null; // notification: no reply

        try
        {
            var result = method switch
            {
                "initialize" => Initialize(message["params"]),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = new JsonArray(McpToolRegistry.Tools.Select(t => (JsonNode)t.ToJson()).ToArray()) },
                "tools/call" => await CallToolAsync(message["params"], ct),
                _ => throw new MethodNotFoundException(method),
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString(Compact);
        }
        catch (MethodNotFoundException ex)
        {
            return Error(id, MethodNotFound, $"Method not found: {ex.Message}").ToJsonString(Compact);
        }
        catch (InvalidParamsException ex)
        {
            return Error(id, InvalidParams, ex.Message).ToJsonString(Compact);
        }
    }

    static JsonObject Initialize(JsonNode? parameters)
    {
        var requested = parameters?["protocolVersion"]?.GetValue<string>();
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && SupportedProtocols.Contains(requested) ? requested : DefaultProtocol,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = ServerVersion },
            ["instructions"] = McpToolRegistry.Instructions,
        };
    }

    async Task<JsonObject> CallToolAsync(JsonNode? parameters, CancellationToken ct)
    {
        if (parameters?["name"] is not JsonValue nameNode || !nameNode.TryGetValue<string>(out var name))
            throw new InvalidParamsException("Missing tool name.");

        var arguments = parameters["arguments"] switch
        {
            null => new JsonObject(),
            JsonObject o => o,
            _ => throw new InvalidParamsException("arguments must be an object."),
        };

        return await CallToolAsync(name, arguments, ct);
    }

    /// <summary>Runs a tool by name. Tool failures come back as an isError result, not an exception.</summary>
    public async Task<JsonObject> CallToolAsync(string name, JsonObject arguments, CancellationToken ct)
    {
        var tool = McpToolRegistry.Find(name) ?? throw new InvalidParamsException($"Unknown tool: {name}");
        var query = Validate(tool, arguments);

        try
        {
            // The typed HttpClient is transient, so resolve it per call rather than pinning one in this singleton.
            var client = services.GetRequiredService<ForeverTavernClient>();
            var text = tool.Path is null
                ? await client.FetchPageMarkdownAsync(query.Single(p => p.Key == "route").Value, ct)
                : await client.GetApiAsync(
                    tool.Path,
                    tool.Params.Where(p => p.InPath).Select(p => (p.Name, query.FirstOrDefault(q => q.Key == p.Name).Value))
                        .Where(p => p.Value is not null).ToDictionary(p => p.Name, p => p.Value),
                    query.Where(q => !tool.Params.First(p => p.Name == q.Key).InPath),
                    ct);
            return ToolResult(text, isError: false);
        }
        catch (ToolFailure ex)
        {
            return ToolResult(ex.Message, isError: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ToolResult("Unexpected error: " + ex.Message, isError: true);
        }
    }

    /// <summary>Checks arguments against the schema; returns the non-empty values as strings in argument order.</summary>
    static List<KeyValuePair<string, string>> Validate(ToolSpec tool, JsonObject arguments)
    {
        foreach (var p in tool.Params.Where(p => p.Required))
            if (arguments[p.Name] is null)
                throw new InvalidParamsException($"Missing required argument: {p.Name}");

        var values = new List<KeyValuePair<string, string>>();
        foreach (var (key, node) in arguments)
        {
            var param = tool.Params.FirstOrDefault(p => p.Name == key);
            if (param is null || node is null) continue; // unknown or null arguments are ignored

            var text = ToText(param, node);
            if (text.Length > 0) values.Add(new(key, text));
        }
        return values;
    }

    static string ToText(ToolParam param, JsonNode node)
    {
        if (node is not JsonValue value)
            throw new InvalidParamsException($"Argument {param.Name} must be a {param.Type}.");

        if (param.Type == "integer")
        {
            if (!value.TryGetValue<long>(out var n))
                throw new InvalidParamsException($"Argument {param.Name} must be an integer.");
            if (param.Min is { } min && n < min) throw new InvalidParamsException($"Argument {param.Name} must be at least {min}.");
            if (param.Max is { } max && n > max) throw new InvalidParamsException($"Argument {param.Name} must be at most {max}.");
            return n.ToString(CultureInfo.InvariantCulture);
        }

        if (!value.TryGetValue<string>(out var s))
            throw new InvalidParamsException($"Argument {param.Name} must be a string.");
        if (param.MinLength is { } minLength && s.Length < minLength)
            throw new InvalidParamsException($"Argument {param.Name} must be at least {minLength} characters.");
        if (param.Enum is { } allowed && s.Length > 0 && !allowed.Contains(s))
            throw new InvalidParamsException($"Argument {param.Name} must be one of: {string.Join(", ", allowed)}.");
        return s;
    }

    static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    sealed class MethodNotFoundException(string method) : Exception(method);
}
