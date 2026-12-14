using System.Text.Json;
using System.Text.RegularExpressions;
using SackSpace.Core.Storage;
using SackSpace.Core.Widgets;

namespace SackSpace.Core.Plugins;

/// <summary>
/// plugin.json next to a plugin's DLL (docs/diseno/widgets-v2.md). A folder without one is a
/// 0.5 plugin: it runs inside SackSpace, as before.
/// </summary>
public sealed partial class PluginManifest
{
    public const int Contract = 2;

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    public int ContractVersion { get; set; } = Contract;
    /// <summary>"process" (its own low-rights process, the default) or "inproc" (inside SackSpace).</summary>
    public string Isolation { get; set; } = "process";
    /// <summary>The DLL, a file name in the plugin's folder.</summary>
    public string Entry { get; set; } = "";
    public List<string> Permissions { get; set; } = [];

    public bool Isolated => Isolation == "process";

    /// <summary>The declared permissions; unknown names were already refused by Read.</summary>
    public WidgetPermission PermissionFlags =>
        Permissions.Aggregate(WidgetPermission.None, (all, p) => all | Enum.Parse<WidgetPermission>(p, ignoreCase: true));

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*(\\.[a-z0-9][a-z0-9-]*)+$")]
    private static partial Regex IdPattern();

    /// <summary>
    /// The folder's manifest; null when it has none (a 0.5 plugin). Throws InvalidDataException
    /// with the reason (in Spanish, for Settings) when it is there but wrong.
    /// </summary>
    public static PluginManifest? Read(string folder)
    {
        var path = Path.Combine(folder, "plugin.json");
        if (!File.Exists(path)) return null;
        PluginManifest? m;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            m = doc.Deserialize<PluginManifest>(ConfigStore.Json);
            // "contract" in the file; the property has another name so it does not hide the constant.
            if (m is not null && doc.RootElement.TryGetProperty("contract", out var c) && c.TryGetInt32(out var v)) m.ContractVersion = v;
        }
        catch (JsonException) { throw new InvalidDataException("plugin.json está dañado."); }
        if (m is null) throw new InvalidDataException("plugin.json está vacío.");
        m.Permissions ??= [];
        m.Isolation = (m.Isolation ?? "process").ToLowerInvariant();

        if (!IdPattern().IsMatch(m.Id ?? "") || m.Id!.Length > 64) throw new InvalidDataException("El id del plugin debe ser como «autor.nombre», en minúsculas.");
        if (string.IsNullOrWhiteSpace(m.Name)) m.Name = m.Id;
        if (m.Isolation is not ("process" or "inproc")) throw new InvalidDataException("«isolation» debe ser «process» o «inproc».");
        if (m.ContractVersion is < 1 or > Contract) throw new InvalidDataException("El plugin es para otra versión de SackSpace.");
        if (m.Isolated && m.ContractVersion < 2) throw new InvalidDataException("Un plugin aislado necesita «contract»: 2.");
        if (string.IsNullOrEmpty(m.Entry) || Path.GetFileName(m.Entry) != m.Entry || !m.Entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("«entry» debe ser el nombre de la DLL, sin carpetas.");
        if (!File.Exists(Path.Combine(folder, m.Entry))) throw new InvalidDataException($"Falta {m.Entry}.");
        foreach (var p in m.Permissions)
            if (!Enum.TryParse<WidgetPermission>(p, ignoreCase: true, out var flag) || flag == WidgetPermission.None || !Enum.IsDefined(flag))
                throw new InvalidDataException($"Permiso desconocido: {p}.");
        return m;
    }
}
