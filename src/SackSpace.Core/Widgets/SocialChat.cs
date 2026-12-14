using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SackSpace.Core.Widgets;

public sealed record SocialChatMessage(string Key, string Platform, string Author, string Text, DateTimeOffset At);
public sealed record SocialChatBatch(string Instance, long Cursor, bool HasMore, IReadOnlyList<SocialChatMessage> Messages);

/// <summary>SSApp's local captured-event protocol. Chat is text, never executable HTML or remote images.</summary>
public static class SocialChat
{
    public const int HistoryLimit = 100;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(50);
    private static readonly Regex Blocks = new(@"<(?:script|style)\b[^>]*>.*?</(?:script|style)\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, MatchTimeout);
    private static readonly Regex Images = new("<img\\b[^<>]*?\\balt\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)')[^<>]*>", RegexOptions.IgnoreCase, MatchTimeout);
    private static readonly Regex Tags = new(@"<[^<>]*>", RegexOptions.None, MatchTimeout);

    public static SocialChatBatch? Parse(string json)
    {
        if (json.Length > 4 * 1024 * 1024) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
            var root = doc.RootElement;
            var instance = Str(root, "instanceId");
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True
                || instance.Length == 0 || instance.Length > 200 || !root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object
                || !payload.TryGetProperty("cursor", out var cursor) || cursor.ValueKind != JsonValueKind.Number || !cursor.TryGetInt64(out var next) || next < 0
                || !payload.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array) return null;
            var messages = new List<SocialChatMessage>();
            foreach (var e in events.EnumerateArray().Take(200))
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var number) || number <= 0
                    || !e.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) continue;
                var raw = Str(data, "chatmessage");
                if (raw.Length == 0 && Str(e, "type") == "message") raw = Str(data, "summary");
                var text = Plain(raw, 4000);
                if (text.Length == 0) continue;
                var platform = Plain(Str(data, "type"), 32);
                platform = platform.ToLowerInvariant() switch { "twitch" => "Twitch", "kick" => "Kick", "youtube" => "YouTube", "tiktok" => "TikTok", _ => platform };
                var at = DateTimeOffset.TryParse(Str(e, "at"), out var date) ? date : DateTimeOffset.UtcNow;
                messages.Add(new SocialChatMessage(instance + ":" + number, platform, Plain(Str(data, "chatname"), 100), text, at));
            }
            return new SocialChatBatch(instance, next, payload.TryGetProperty("hasMore", out var more) && more.ValueKind == JsonValueKind.True, messages);
        }
        catch (JsonException) { return null; }
    }

    private static string Str(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static string Plain(string html, int limit)
    {
        if (html.Length == 0) return "";
        html = html[..Math.Min(html.Length, 8000)];
        try
        {
            html = Blocks.Replace(html, "");
            html = Images.Replace(html, m => " " + (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) + " ");
            html = Tags.Replace(html, "");
        }
        catch (RegexMatchTimeoutException) { return ""; }
        var text = WebUtility.HtmlDecode(html);
        text = new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray()).Trim();
        return text[..Math.Min(text.Length, limit)];
    }
}
