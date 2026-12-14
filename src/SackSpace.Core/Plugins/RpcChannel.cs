using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SackSpace.Core.Plugins;

/// <summary>
/// JSON-RPC 2.0 between SackSpace and a plugin process: one compact JSON object per line
/// (compact JSON never holds a raw newline). Messages over 1 MB are refused on both sides.
/// Sending is thread-safe; reading is for one reader.
/// </summary>
public sealed class RpcChannel(Stream stream) : IDisposable
{
    public const int MaxMessage = 1 << 20;

    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly byte[] _buffer = new byte[64 * 1024];
    private int _start, _end;

    public static JsonObject Notification(string method, JsonObject parameters) =>
        new() { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters };

    public static JsonObject Request(int id, string method, JsonObject parameters) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters };

    public static JsonObject Result(JsonNode? id, JsonNode result) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result };

    public async Task SendAsync(JsonObject message, CancellationToken ct = default)
    {
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString());
        if (bytes.Length > MaxMessage) throw new InvalidDataException("Mensaje de más de 1 MB.");
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
            await stream.WriteAsync("\n"u8.ToArray(), ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally { _write.Release(); }
    }

    /// <summary>The next message; null when the other side closed. InvalidDataException for oversize or broken JSON.</summary>
    public async Task<JsonObject?> ReadAsync(CancellationToken ct = default)
    {
        using var line = new MemoryStream();
        while (true)
        {
            var nl = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            if (nl >= 0)
            {
                line.Write(_buffer, _start, nl - _start);
                _start = nl + 1;
                if (line.Length > MaxMessage) throw new InvalidDataException("Mensaje de más de 1 MB.");
                try
                {
                    return JsonNode.Parse(line.GetBuffer().AsSpan(0, (int)line.Length)) as JsonObject
                        ?? throw new InvalidDataException("El mensaje no es un objeto JSON.");
                }
                catch (JsonException) { throw new InvalidDataException("Mensaje con JSON roto."); }
            }
            line.Write(_buffer, _start, _end - _start);
            if (line.Length > MaxMessage) throw new InvalidDataException("Mensaje de más de 1 MB.");
            _start = _end = 0;
            var n = await stream.ReadAsync(_buffer, ct).ConfigureAwait(false);
            if (n == 0) return null;
            _end = n;
        }
    }

    public void Dispose()
    {
        stream.Dispose();
        _write.Dispose();
    }
}
