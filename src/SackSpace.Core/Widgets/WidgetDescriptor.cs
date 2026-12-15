using System.Text.Json.Nodes;
using SackSpace.Core.Model;

namespace SackSpace.Core.Widgets;

public enum WidgetSettingKind { Toggle, Choice, Number, Text }

/// <summary>An option the user changes in the widget's settings sheet. The sheet is built from these.</summary>
public sealed record WidgetSetting(
    string Key,
    string Label,
    WidgetSettingKind Kind,
    string Default,
    IReadOnlyList<string>? Options = null,
    double Min = 0,
    double Max = 0,
    double Step = 1);

/// <summary>Where a widget can show. Only Panel exists today; Dock and Popover arrive with the Dock (docs/diseno/widgets-v2.md).</summary>
[Flags]
public enum WidgetSurface { Panel = 1, Dock = 2, Popover = 4 }

public enum WidgetCategory { System, Productivity, Media, Network, Personalization, Entertainment, Integrations }

/// <summary>What a widget reaches beyond its own panel. Shown in the gallery; not enforced (see widgets-v2.md).</summary>
[Flags]
public enum WidgetPermission
{
    None = 0,
    Internet = 1,
    /// <summary>Services on this PC or the local network (OBS, SSApp, SackClips).</summary>
    LocalNetwork = 2,
    /// <summary>Reads the user's files or folders.</summary>
    Files = 4,
    /// <summary>Reads other apps' processes or windows.</summary>
    Processes = 8,
    Clipboard = 16,
    /// <summary>Changes the volume or the audio output.</summary>
    Audio = 32,
    /// <summary>Uses saved tokens or accounts.</summary>
    Accounts = 64,
}

/// <summary>What the gallery shows about a widget and how big it starts.</summary>
/// <remarks>Contract v2 only adds init properties, so plugins built against 0.5 keep loading.</remarks>
public sealed record WidgetDescriptor(
    string Id,
    string Name,
    string Description,
    string Glyph,
    double DefaultWidth,
    double DefaultHeight,
    double MinWidth,
    double MinHeight,
    IReadOnlyList<WidgetSetting> Settings)
{
    public WidgetCategory Category { get; init; } = WidgetCategory.Productivity;
    public WidgetSurface Surfaces { get; init; } = WidgetSurface.Panel;
    public WidgetPermission Permissions { get; init; }
    /// <summary>Width in the Dock, in icons (1 to 4).</summary>
    public int DockSlots { get; init; } = 1;
}

/// <summary>
/// The widgets that ship with the app. The app maps each id to its view; a new widget
/// is a descriptor here (or from a plugin) plus a factory registered in WidgetRegistry.
/// </summary>
public static class BuiltInWidgets
{
    public const string Clock = "clock";
    public const string Calendar = "calendar";
    public const string Notes = "notes";
    public const string Tasks = "tasks";
    public const string SystemMonitor = "system";
    public const string Media = "media";
    public const string Shortcuts = "shortcuts";
    public const string Disks = "disks";
    public const string Network = "network";
    public const string Weather = "weather";
    public const string Timer = "timer";
    public const string Schedule = "schedule";
    public const string Usage = "aiusage";
    public const string Storage = "storage";
    public const string Obs = "obs";
    public const string PlayTime = "playtime";
    public const string Twitch = "twitch";
    public const string Clipboard = "clipboard";
    public const string Battery = "battery";
    public const string Volume = "volume";
    public const string Connection = "connection";
    public const string Calculator = "calculator";
    public const string Reminders = "reminders";
    public const string Processes = "processes";
    public const string Gpu = "gpu";
    public const string Bluetooth = "bluetooth";
    public const string News = "news";
    public const string Dates = "dates";

    private static Tuple<string, IReadOnlyList<WidgetDescriptor>>? _all;

    /// <summary>In the app's language: loading the config already asks for them, before the language in it is known.</summary>
    public static IReadOnlyList<WidgetDescriptor> All
    {
        get
        {
            if (_all is not { } all || all.Item1 != Loc.Language) _all = all = Tuple.Create(Loc.Language, Describe());
            return all.Item2;
        }
    }

    private static IReadOnlyList<WidgetDescriptor> Describe() =>
    [
        new(Clock, Loc.T("Reloj"), Loc.T("La hora y la fecha en grande."), Glyphs.Clock, 360, 168, 200, 110,
        [
            new("format24", Loc.T("Formato de 24 horas"), WidgetSettingKind.Toggle, "true"),
            new("seconds", Loc.T("Mostrar segundos"), WidgetSettingKind.Toggle, "false"),
            new("date", Loc.T("Mostrar la fecha"), WidgetSettingKind.Toggle, "true"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover },
        new(Calendar, Loc.T("Calendario"), Loc.T("El mes de un vistazo, con el día de hoy marcado."), Glyphs.Calendar, 300, 300, 240, 250,
        [
            new("weekNumbers", Loc.T("Números de semana"), WidgetSettingKind.Toggle, "false"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        new(Notes, Loc.T("Notas"), Loc.T("Apuntes rápidos que se guardan solos."), Glyphs.Note, 300, 250, 180, 140,
        [
            new("title", Loc.T("Título"), WidgetSettingKind.Text, "Notas"),
            new("fontSize", Loc.T("Tamaño de letra"), WidgetSettingKind.Number, "14", Min: 11, Max: 24),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        new(Tasks, Loc.T("Tareas"), Loc.T("Una lista de pendientes para marcar y tachar."), Glyphs.Tasks, 360, 330, 220, 180,
        [
            new("title", Loc.T("Título"), WidgetSettingKind.Text, "Tareas"),
            new("hideDone", Loc.T("Ocultar las completadas"), WidgetSettingKind.Toggle, "false"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        new(SystemMonitor, Loc.T("Monitor del sistema"), Loc.T("Uso de procesador, memoria y gráfica en tiempo real."), Glyphs.Gauge, 360, 220, 220, 150,
        [
            new("interval", Loc.T("Actualizar cada"), WidgetSettingKind.Choice, "2 s", ["1 s", "2 s", "5 s"]),
            new("gpu", Loc.T("Mostrar la tarjeta gráfica"), WidgetSettingKind.Toggle, "false"),
        ]) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover, Permissions = WidgetPermission.Processes },
        new(Media, Loc.T("Reproductor"), Loc.T("Lo que suena en Spotify, el navegador o cualquier app, con sus controles."), Glyphs.Music, 360, 150, 260, 120,
        []) { Category = WidgetCategory.Media, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover },
        new(Shortcuts, Loc.T("Accesos"), Loc.T("Un grupo de apps, archivos y carpetas a un clic. Arrastra aquí desde el Explorador."), Glyphs.Apps, 360, 200, 160, 120,
        [
            new("title", Loc.T("Título"), WidgetSettingKind.Text, "Accesos"),
            new("iconSize", Loc.T("Tamaño de los iconos"), WidgetSettingKind.Choice, "Mediano", ["Pequeño", "Mediano", "Grande"]),
            new("labels", Loc.T("Mostrar nombres"), WidgetSettingKind.Toggle, "true"),
            new("autoRemove", Loc.T("Quitar solos los que se desinstalen o borren"), WidgetSettingKind.Toggle, "true"),
            new("autoAddGames", Loc.T("Añadir solos los juegos que instales en Steam o Epic"), WidgetSettingKind.Toggle, "false"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel, Permissions = WidgetPermission.Files },
        new(Disks, Loc.T("Discos"), Loc.T("Espacio libre en cada unidad."), Glyphs.Drive, 320, 180, 220, 110,
        [
            new("removable", Loc.T("Incluir memorias USB"), WidgetSettingKind.Toggle, "true"),
        ]) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock },
        new(Storage, Loc.T("Almacenamiento"), Loc.T("En qué se te va el espacio de cada disco: juegos, sistema, programas, datos de apps, fotos, archivos, desarrollo… Toca una categoría para ver sus carpetas más grandes. Se mide en tu PC, sin internet."), Glyphs.Storage, 400, 460, 260, 180,
        [
            new("extra", Loc.T(@"Carpetas propias: Categoría=carpeta, separadas por ; (p. ej. Juegos=D:\JUEGOS; Desarrollo=E:\Dev)"), WidgetSettingKind.Text, ""),
            new("interval", Loc.T("Medir de nuevo cada"), WidgetSettingKind.Choice, "1 día", ["6 h", "12 h", "1 día", "1 semana", "Solo a mano"]),
        ]) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel, Permissions = WidgetPermission.Files },
        new(Obs, Loc.T("OBS"), Loc.T("Controla OBS y lee el chat multistream de Social Stream Ninja. Usa el servidor WebSocket de OBS y la API local de SSApp en tu PC."), Glyphs.Broadcast, 420, 560, 260, 150,
        [
            new("chat", Loc.T("Mostrar chat de Social Stream Ninja"), WidgetSettingKind.Toggle, "true"),
            new("scenes", Loc.T("Mostrar las escenas"), WidgetSettingKind.Toggle, "true"),
            new("confirmStream", Loc.T("Preguntar antes de iniciar o terminar el directo"), WidgetSettingKind.Toggle, "true"),
            new("sackclips", Loc.T("Dirección del panel de SackClips (para el botón Clip)"), WidgetSettingKind.Text, "http://127.0.0.1:28790"),
        ]) { Category = WidgetCategory.Integrations, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover, Permissions = WidgetPermission.LocalNetwork },
        new(PlayTime, Loc.T("Tiempo de juego"), Loc.T("Las horas por juego hoy, en la semana, en el mes y en total, y tu juego más jugado del mes. Cuenta solo mientras el juego está delante (Steam, Epic o cualquiera en pantalla completa exclusiva). Se guarda en tu PC."), Glyphs.Game, 340, 300, 240, 170,
        [
            new("count", Loc.T("Cuántos juegos mostrar"), WidgetSettingKind.Number, "6", Min: 1, Max: 20),
        ]) { Category = WidgetCategory.Entertainment, Surfaces = WidgetSurface.Panel, Permissions = WidgetPermission.Processes },
        new(Twitch, Loc.T("Twitch"), Loc.T("Tu canal: si estás en directo, espectadores, seguidores y los nuevos, y el título y la categoría para cambiarlos desde aquí. Se conecta con un código en twitch.tv/activate; usa internet."), Glyphs.Broadcast, 360, 330, 260, 170,
        [
            new("clientId", Loc.T("Client ID de tu app de Twitch (solo si SackSpace no trae uno)"), WidgetSettingKind.Text, ""),
        ]) { Category = WidgetCategory.Integrations, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock, Permissions = WidgetPermission.Internet | WidgetPermission.Accounts },
        new(Clipboard, Loc.T("Portapapeles"), Loc.T("Lo último que copiaste (textos y archivos); un clic lo vuelve a copiar para pegarlo. Solo en memoria: se borra al cerrar SackSpace y no guarda lo que los gestores de contraseñas marcan como privado."), Glyphs.Document, 340, 320, 220, 150,
        [
            new("keep", Loc.T("Cuántos recordar"), WidgetSettingKind.Number, "25", Min: 5, Max: 100, Step: 5),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover, Permissions = WidgetPermission.Clipboard },
        new(Network, Loc.T("Red"), Loc.T("Velocidad de bajada y subida en tiempo real."), Glyphs.Network, 360, 160, 220, 120,
        [
            new("interval", Loc.T("Actualizar cada"), WidgetSettingKind.Choice, "2 s", ["1 s", "2 s", "5 s"]),
        ]) { Category = WidgetCategory.Network, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock },
        new(Weather, Loc.T("Clima"), Loc.T("El tiempo de ahora y de los próximos días (Open-Meteo, sin cuenta). Usa internet."), Glyphs.Weather, 340, 200, 220, 120,
        [
            new("city", Loc.T("Ciudad"), WidgetSettingKind.Text, ""),
            new("days", Loc.T("Mostrar los próximos días"), WidgetSettingKind.Toggle, "true"),
        ]) { Category = WidgetCategory.Entertainment, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover, Permissions = WidgetPermission.Internet },
        new(Timer, Loc.T("Temporizador"), Loc.T("Cuenta atrás, Pomodoro o cronómetro, con aviso al terminar."), Glyphs.Timer, 300, 190, 220, 150,
        [
            new("mode", Loc.T("Modo"), WidgetSettingKind.Choice, "Temporizador", ["Temporizador", "Pomodoro", "Cronómetro"]),
            new("minutes", Loc.T("Minutos del temporizador"), WidgetSettingKind.Number, "10", Min: 1, Max: 180),
            new("work", Loc.T("Minutos de trabajo (Pomodoro)"), WidgetSettingKind.Number, "25", Min: 5, Max: 90, Step: 5),
            new("break", Loc.T("Minutos de descanso (Pomodoro)"), WidgetSettingKind.Number, "5", Min: 1, Max: 30),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover },
        new(Schedule, Loc.T("Horario"), Loc.T("Tu turno de hoy, cuánto falta para entrar, comer o salir, tus actividades y la semana. Los turnos se escriben en sus opciones; las actividades, con el +."), Glyphs.Work, 760, 520, 240, 150,
        [
            new("mon", Loc.T("Lunes (p. ej. 09:00-18:00 comida 14:00-15:00, o Descanso)"), WidgetSettingKind.Text, ""),
            new("tue", Loc.T("Martes"), WidgetSettingKind.Text, ""),
            new("wed", Loc.T("Miércoles"), WidgetSettingKind.Text, ""),
            new("thu", Loc.T("Jueves"), WidgetSettingKind.Text, ""),
            new("fri", Loc.T("Viernes"), WidgetSettingKind.Text, ""),
            new("sat", Loc.T("Sábado"), WidgetSettingKind.Text, ""),
            new("sun", Loc.T("Domingo"), WidgetSettingKind.Text, ""),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel },
        new(Usage, Loc.T("Uso de IA"), Loc.T("Cuánto llevas de las 5 horas y de la semana en tus cuentas de Claude y ChatGPT. Con una carpeta de Claude Code se pregunta a Anthropic con tu sesión (usa internet); con una de Claude Desktop se lee lo que la app guarda cada 15 min mientras está abierta; ChatGPT se lee de las sesiones de Codex en tu PC."), Glyphs.Gauge, 340, 280, 240, 150,
        [
            new("claude", Loc.T("Cuentas de Claude: Nombre=carpeta de Claude Code o de Claude Desktop, separadas por ;"), WidgetSettingKind.Text, @"Escritorio=%APPDATA%\Claude; Claude Code=%USERPROFILE%\.claude"),
            new("chatgpt", Loc.T("Cuentas de ChatGPT: Nombre=carpeta de Codex, separadas por ;"), WidgetSettingKind.Text, @"Principal=%USERPROFILE%\.codex"),
        ]) { Category = WidgetCategory.Integrations, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover, Permissions = WidgetPermission.Internet | WidgetPermission.Files | WidgetPermission.Accounts },
        // ── Fase 5, tanda 1 ──
        new(Battery, Loc.T("Batería"), Loc.T("Carga, si está enchufada y cuánto queda. En un PC de escritorio dice que no hay batería."), Glyphs.Battery, 280, 130, 200, 100,
        []) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock },
        new(Volume, Loc.T("Volumen"), Loc.T("El volumen y el silencio de la salida de sonido, y a qué altavoz o auriculares va el sonido."), Glyphs.Volume, 340, 220, 240, 120,
        [
            new("outputs", Loc.T("Mostrar las salidas para cambiar de una a otra"), WidgetSettingKind.Toggle, "true"),
        ]) { Category = WidgetCategory.Media, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock, Permissions = WidgetPermission.Audio },
        new(Connection, Loc.T("IP y Wi-Fi"), Loc.T("Tu IP en la red local, la red Wi-Fi y su señal, o el cable. La IP pública es opcional y la pregunta a internet."), Glyphs.Globe, 320, 170, 220, 110,
        [
            new("publicIp", Loc.T("Mostrar la IP pública (pregunta a api.ipify.org)"), WidgetSettingKind.Toggle, "false"),
        ]) { Category = WidgetCategory.Network, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock, Permissions = WidgetPermission.Internet },
        new(Calculator, Loc.T("Calculadora"), Loc.T("Escribe una cuenta y pulsa Intro: + − × ÷ ^, paréntesis y %. Guarda las últimas."), Glyphs.Calculator, 300, 260, 220, 140,
        [
            new("keep", Loc.T("Cuántas cuentas recordar"), WidgetSettingKind.Number, "8", Min: 0, Max: 30),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        new(Reminders, Loc.T("Recordatorios"), Loc.T("Avisos a una hora: «15:30», «en 20 min», «mañana 9:00» o «24/12 18:00». Avisan junto al reloj aunque el panel no se vea."), Glyphs.Bell, 340, 280, 240, 150,
        [
            new("title", Loc.T("Título"), WidgetSettingKind.Text, "Recordatorios"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        // ── Fase 5, tanda 2 ──
        new(Processes, Loc.T("Procesos"), Loc.T("Los programas que más procesador o memoria gastan ahora. Solo mira: para cerrar uno, el Administrador de tareas."), Glyphs.Processes, 340, 280, 240, 150,
        [
            new("sort", Loc.T("Ordenar por"), WidgetSettingKind.Choice, "Procesador", ["Procesador", "Memoria"]),
            new("count", Loc.T("Cuántos mostrar"), WidgetSettingKind.Number, "6", Min: 3, Max: 15),
        ]) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover, Permissions = WidgetPermission.Processes },
        new(Gpu, Loc.T("Tarjeta gráfica"), Loc.T("Uso y memoria de vídeo de la gráfica, AMD, NVIDIA o Intel, con los contadores de Windows."), Glyphs.Monitor, 320, 170, 220, 120,
        []) { Category = WidgetCategory.System, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock },
        new(Bluetooth, Loc.T("Bluetooth"), Loc.T("Tus dispositivos Bluetooth emparejados y cuáles están conectados."), Glyphs.Bluetooth, 320, 220, 220, 120,
        []) { Category = WidgetCategory.Network, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover },
        new(News, Loc.T("Noticias"), Loc.T("Los últimos titulares de las fuentes RSS o Atom que elijas. Usa internet."), Glyphs.News, 380, 320, 260, 160,
        [
            new("feeds", Loc.T("Direcciones RSS o Atom, separadas por ;"), WidgetSettingKind.Text, ""),
            new("count", Loc.T("Cuántos titulares"), WidgetSettingKind.Number, "8", Min: 3, Max: 30),
        ]) { Category = WidgetCategory.Entertainment, Surfaces = WidgetSurface.Panel | WidgetSurface.Popover, Permissions = WidgetPermission.Internet },
        new(Dates, Loc.T("Fechas"), Loc.T("Cuántos días faltan para tus fechas: cumpleaños, aniversarios o un viaje. Se escriben como Nombre=25/12 o Nombre=03/01/1990, separadas por ;."), Glyphs.History, 300, 220, 200, 120,
        [
            new("dates", Loc.T("Fechas (Nombre=dd/mm o Nombre=dd/mm/aaaa; separadas por ;)"), WidgetSettingKind.Text, "Navidad=25/12; Año nuevo=01/01"),
            new("yearly", Loc.T("Las fechas con año se repiten cada año y cuentan los años"), WidgetSettingKind.Toggle, "true"),
        ]) { Category = WidgetCategory.Productivity, Surfaces = WidgetSurface.Panel | WidgetSurface.Dock | WidgetSurface.Popover },
    ];

    public static WidgetDescriptor? Find(string id) => All.FirstOrDefault(w => w.Id == id);
}

/// <summary>Typed reads and writes of a panel's settings object.</summary>
public static class PanelSettings
{
    public static bool GetBool(this JsonObject s, string key, bool fallback) =>
        s[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b
        : s[key] is JsonValue t && t.TryGetValue<string>(out var str) && bool.TryParse(str, out var parsed) ? parsed
        : fallback;

    public static double GetDouble(this JsonObject s, string key, double fallback) =>
        s[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d
        : s[key] is JsonValue n && n.TryGetValue<int>(out var i) ? i // set in code as an int, not yet saved
        : s[key] is JsonValue t && t.TryGetValue<string>(out var str) && double.TryParse(str, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed
        : fallback;

    public static string GetString(this JsonObject s, string key, string fallback) =>
        s[key] is JsonValue v && v.TryGetValue<string>(out var str) ? str : fallback;

    /// <summary>A setting's value, or its declared default.</summary>
    public static string Value(this JsonObject s, WidgetSetting setting) => setting.Kind switch
    {
        WidgetSettingKind.Toggle => s.GetBool(setting.Key, bool.Parse(setting.Default)) ? "true" : "false",
        WidgetSettingKind.Number => s.GetDouble(setting.Key, double.Parse(setting.Default, System.Globalization.CultureInfo.InvariantCulture))
            .ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => s.GetString(setting.Key, setting.Default),
    };
}
