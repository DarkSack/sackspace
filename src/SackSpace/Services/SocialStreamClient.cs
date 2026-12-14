using System.Net.Http;
using System.IO;
using System.Net.Http.Json;
using SackSpace.Core.Widgets;

namespace SackSpace.Services;

/// <summary>Reads captured chat from SSApp on loopback. It has no send-chat or source-control commands.</summary>
public sealed class SocialStreamClient : IDisposable
{
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(35), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
    private readonly CancellationTokenSource _cts = new();
    private readonly Queue<SocialChatMessage> _history = new();
    private readonly Uri _command;
    private volatile bool _connected;
    private long _cursor;
    private string? _instance;

    public bool Connected => _connected;
    public IReadOnlyList<SocialChatMessage> Recent { get { lock (_history) return _history.ToArray(); } }
    public event Action<SocialChatMessage>? MessageReceived;
    public event Action? ConnectionChanged;

    public SocialStreamClient(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != "http" || endpoint.Host != "127.0.0.1" || endpoint.UserInfo.Length > 0
            || endpoint.AbsolutePath != "/" || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
            throw new ArgumentException("SSApp must use an uncredentialed loopback HTTP address.", nameof(endpoint));
        _command = new Uri(endpoint, "api/v1/command");
        _ = ReadAsync();
    }

    private async Task ReadAsync()
    {
        var recent = true;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var after = _cursor;
                var request = new { action = recent ? "getRecentSourceEvents" : "waitForSourceEvents", value = new { afterId = after, limit = 100, timeoutMs = 20000 } };
                using var response = await _http.PostAsJsonAsync(_command, request, _cts.Token);
                response.EnsureSuccessStatusCode();
                var batch = SocialChat.Parse(await response.Content.ReadAsStringAsync(_cts.Token)) ?? throw new InvalidDataException("Invalid SSApp response.");
                if (_instance is not null && _instance != batch.Instance)
                {
                    _instance = batch.Instance;
                    _cursor = 0;
                    recent = true;
                    continue;
                }
                _instance = batch.Instance;
                SetConnected(true);
                foreach (var message in batch.Messages)
                {
                    // Responses can replay the retained history after a reconnect.
                    if (long.TryParse(message.Key[(message.Key.LastIndexOf(':') + 1)..], out var id) && id <= after) continue;
                    lock (_history)
                    {
                        if (_history.Any(m => m.Key == message.Key)) continue;
                        _history.Enqueue(message);
                        while (_history.Count > SocialChat.HistoryLimit) _history.Dequeue();
                    }
                    MessageReceived?.Invoke(message);
                }
                _cursor = Math.Max(_cursor, batch.Cursor);
                recent = batch.HasMore;
                if (!recent) await Task.Delay(200, _cts.Token);
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { break; }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
            {
                SetConnected(false);
                recent = true;
                try { await Task.Delay(3000, _cts.Token); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private void SetConnected(bool connected)
    {
        if (_connected == connected) return;
        _connected = connected;
        ConnectionChanged?.Invoke();
    }

    public void Dispose()
    {
        _cts.Cancel();
        _http.Dispose();
    }
}
