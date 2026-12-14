using System.Text.Json.Serialization;

namespace SackSpace.Core.Plugins;

/// <summary>
/// The declarative view an isolated plugin sends; SackSpace draws it with its own controls,
/// so a plugin looks like the built-in widgets. Build it with the static helpers.
/// </summary>
public sealed class ViewNode
{
    public static readonly string[] Types = ["column", "row", "list", "text", "glyph", "bar", "pill", "toggle", "input", "image", "spacer"];
    public const int MaxNodes = 1000;
    public const int MaxDepth = 32;
    public const int MaxText = 10_000;
    /// <summary>256 KB of PNG, as base64.</summary>
    public const int MaxImageChars = 256 * 1024 / 3 * 4 + 4;

    public string Type { get; set; } = "";
    /// <summary>For pill, toggle and input: the target of the events they raise.</summary>
    public string? Id { get; set; }
    public string? Text { get; set; }
    /// <summary>text: "title", "body" or "caption" (default).</summary>
    public string? Style { get; set; }
    public string? Glyph { get; set; }
    /// <summary>bar: 0 to 1.</summary>
    public double? Value { get; set; }
    /// <summary>toggle: on or off.</summary>
    public bool? Checked { get; set; }
    /// <summary>pill: the accent colour.</summary>
    public bool? Accent { get; set; }
    /// <summary>image: a PNG in base64.</summary>
    public string? Image { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ViewNode>? Children { get; set; }

    public static ViewNode Column(params ViewNode[] children) => new() { Type = "column", Children = [.. children] };
    public static ViewNode Row(params ViewNode[] children) => new() { Type = "row", Children = [.. children] };
    public static ViewNode List(params ViewNode[] children) => new() { Type = "list", Children = [.. children] };
    public static ViewNode Label(string text, string style = "caption") => new() { Type = "text", Text = text, Style = style };
    public static ViewNode Icon(string glyph) => new() { Type = "glyph", Glyph = glyph };
    public static ViewNode Bar(double value) => new() { Type = "bar", Value = value };
    public static ViewNode Pill(string id, string text, bool accent = false, string? glyph = null) => new() { Type = "pill", Id = id, Text = text, Accent = accent, Glyph = glyph };
    public static ViewNode Toggle(string id, string text, bool on) => new() { Type = "toggle", Id = id, Text = text, Checked = on };
    public static ViewNode Input(string id, string text) => new() { Type = "input", Id = id, Text = text };
    public static ViewNode Picture(byte[] png) => new() { Type = "image", Image = Convert.ToBase64String(png) };
    public static ViewNode Spacer() => new() { Type = "spacer" };

    /// <summary>Null when SackSpace can draw it; otherwise why not.</summary>
    public static string? Validate(ViewNode? root)
    {
        if (root is null) return "vista vacía";
        var count = 0;
        var stack = new Stack<(ViewNode Node, int Depth)>();
        stack.Push((root, 1));
        while (stack.Count > 0)
        {
            var (n, depth) = stack.Pop();
            if (n is null) return "nodo vacío";
            if (++count > MaxNodes) return $"más de {MaxNodes} nodos";
            if (depth > MaxDepth) return $"más de {MaxDepth} niveles";
            if (!Types.Contains(n.Type)) return $"tipo desconocido: {n.Type}";
            if ((n.Text?.Length ?? 0) > MaxText || (n.Glyph?.Length ?? 0) > 8 || (n.Id?.Length ?? 0) > 100) return "texto demasiado largo";
            if ((n.Image?.Length ?? 0) > MaxImageChars) return "imagen de más de 256 KB";
            if (n.Value is { } v && !double.IsFinite(v)) return "valor no válido";
            if (n.Children is { } children)
            {
                if (n.Type is not ("column" or "row" or "list")) return $"{n.Type} no lleva hijos";
                foreach (var c in children) stack.Push((c, depth + 1));
            }
        }
        return null;
    }
}
