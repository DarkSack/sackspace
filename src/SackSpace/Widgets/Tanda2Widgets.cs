using Loc = SackSpace.Core.Loc;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Shell;

namespace SackSpace.Widgets;

internal static class Shell
{
    /// <summary>Opens a web page, a settings page or a program the way Explorer would.</summary>
    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Warn($"No se pudo abrir {target}: {ex.Message}"); }
    }

    public static FrameworkElement Line(string name, string value, double? bar)
    {
        var top = new DockPanel();
        var v = Ui.Text(value);
        DockPanel.SetDock(v, Dock.Right);
        top.Children.Add(v);
        top.Children.Add(new TextBlock { Text = name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        row.Children.Add(top);
        if (bar is { } b) row.Children.Add(Ui.Bar(b));
        return row;
    }
}

/// <summary>The programs using most processor or memory, grouped by name. Read every 3 s while shown; never closes anything.</summary>
public sealed class ProcessesWidget : DockPanel, IDisposable
{
    private readonly WidgetContext _c;
    private readonly StackPanel _list = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
    private Dictionary<int, TimeSpan> _lastCpu = [];
    private DateTime _lastAt;

    public ProcessesWidget(WidgetContext c)
    {
        _c = c;
        var open = Ui.IconButton(Glyphs.Apps, Loc.T("Abrir el Administrador de tareas"), () => Shell.Open("taskmgr.exe"), 28);
        var header = Ui.Header(Glyphs.Processes, Loc.T("Procesos"), open);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    private void Refresh()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastAt).TotalMilliseconds * Environment.ProcessorCount;
        var cpu = new Dictionary<int, TimeSpan>();
        var groups = new Dictionary<string, (double Cpu, long Memory, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == 0) continue; // the idle process is not a program
                    var memory = p.WorkingSet64;
                    double share = 0;
                    try
                    {
                        var total = p.TotalProcessorTime;
                        cpu[p.Id] = total;
                        if (_lastCpu.TryGetValue(p.Id, out var before) && elapsed > 0) share = (total - before).TotalMilliseconds / elapsed;
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { } // protected processes
                    var g = groups.GetValueOrDefault(p.ProcessName);
                    groups[p.ProcessName] = (g.Cpu + share, g.Memory + memory, g.Count + 1);
                }
                catch (InvalidOperationException) { } // it ended meanwhile
            }
        }
        var first = _lastCpu.Count == 0;
        _lastCpu = cpu;
        _lastAt = now;

        var byMemory = _c.Settings.GetString("sort", "Procesador") == "Memoria" || first;
        var count = (int)_c.Settings.GetDouble("count", 6);
        var top = (byMemory ? groups.OrderByDescending(g => g.Value.Memory) : groups.OrderByDescending(g => g.Value.Cpu)).Take(count).ToList();
        var maxMemory = Math.Max(1, top.Max(g => g.Value.Memory));
        _list.Children.Clear();
        foreach (var (name, (share, memory, n)) in top)
        {
            var label = n > 1 ? $"{name} ({n})" : name;
            var mb = memory / (1024d * 1024);
            var text = string.Format(Ui.Culture, "{0:0.0} %  ·  {1}", Math.Clamp(share, 0, 1) * 100, mb >= 1024 ? string.Format(Ui.Culture, "{0:0.0} GB", mb / 1024) : string.Format(Ui.Culture, "{0:0} MB", mb));
            _list.Children.Add(Shell.Line(label, text, byMemory ? memory / (double)maxMemory : Math.Clamp(share, 0, 1)));
        }
    }

    public void Dispose() => _timer.Stop();
}

/// <summary>Use and video memory of the graphics card, from Windows' own counters (any vendor).</summary>
public sealed class GpuWidget : DockPanel, IDisposable
{
    private readonly GpuCounter _usage = new();
    private readonly GpuCounter _memory = new(GpuCounter.DedicatedMemory);
    private readonly StackPanel _body = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
    private readonly (string Name, long Bytes) _card = Card();

    public GpuWidget(WidgetContext c)
    {
        var header = Ui.Header(Glyphs.Monitor, _card.Name.Length > 0 ? _card.Name : Loc.T("Tarjeta gráfica"));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(_body);
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    /// <summary>The adapter with the most video memory, from the display class in the registry.</summary>
    public static (string Name, long Bytes) Card()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return ("", 0);
            var best = ("", 0L);
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
            {
                using var k = cls.OpenSubKey(sub);
                var bytes = k?.GetValue("HardwareInformation.qwMemorySize") switch { long l => l, byte[] b when b.Length >= 8 => BitConverter.ToInt64(b), _ => 0L };
                if (bytes > best.Item2) best = ((k?.GetValue("DriverDesc") as string) ?? "", bytes);
            }
            return best;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return ("", 0); }
    }

    private void Refresh()
    {
        var use = _usage.Read();
        var used = _memory.Sum();
        _body.Children.Clear();
        _body.Children.Add(Shell.Line(Loc.T("Uso (3D)"), use is { } u ? $"{u * 100:0} %" : "—", use ?? 0));
        const double gb = 1024d * 1024 * 1024;
        if (used is { } bytes)
            _body.Children.Add(Shell.Line(Loc.T("Memoria de vídeo"),
                _card.Bytes > 0 ? string.Format(Ui.Culture, Loc.T("{0:0.0} de {1:0} GB"), bytes / gb, _card.Bytes / gb) : string.Format(Ui.Culture, "{0:0.0} GB", bytes / gb),
                _card.Bytes > 0 ? Math.Clamp(bytes / _card.Bytes, 0, 1) : null));
        if (!_usage.Available) _body.Children.Add(Ui.Text(Loc.T("Windows no da los contadores de la gráfica en este PC."), wrap: true));
    }

    public void Dispose()
    {
        _timer.Stop();
        _usage.Dispose();
        _memory.Dispose();
    }
}

/// <summary>Paired Bluetooth devices (classic and LE) and whether each is connected. Looked at every 30 s.</summary>
public sealed class BluetoothWidget : DockPanel, IDisposable
{
    private readonly StackPanel _list = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
    private bool _disposed;

    public BluetoothWidget(WidgetContext c)
    {
        var open = Ui.IconButton(Glyphs.Settings, Loc.T("Abrir la configuración de Bluetooth"), () => Shell.Open("ms-settings:bluetooth"), 28);
        var header = Ui.Header(Glyphs.Bluetooth, Loc.T("Bluetooth"), open);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _list.Children.Add(Ui.Text(Loc.T("Buscando…")));
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    public static async Task<List<(string Name, bool Connected)>> PairedAsync()
    {
        const string connected = "System.Devices.Aep.IsConnected";
        var found = new Dictionary<string, bool>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var selector in new[]
        {
            Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true),
            Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
        })
        {
            var devices = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector, [connected], Windows.Devices.Enumeration.DeviceInformationKind.AssociationEndpoint);
            foreach (var d in devices)
            {
                if (string.IsNullOrWhiteSpace(d.Name)) continue;
                var on = d.Properties.TryGetValue(connected, out var v) && v is true;
                found[d.Name] = found.GetValueOrDefault(d.Name) || on;
            }
        }
        return found.Select(kv => (kv.Key, kv.Value)).OrderByDescending(d => d.Value).ThenBy(d => d.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private async Task RefreshAsync()
    {
        List<(string Name, bool Connected)> devices;
        try { devices = await PairedAsync(); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            if (_disposed) return;
            _list.Children.Clear();
            _list.Children.Add(Ui.Text(Loc.T("No se pudo leer el Bluetooth de este PC."), wrap: true));
            return;
        }
        if (_disposed) return;
        _list.Children.Clear();
        foreach (var (name, on) in devices)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
            var state = Ui.Text(on ? Loc.T("Conectado") : Loc.T("Desconectado"));
            if (on) state.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            SetDock(state, Dock.Right);
            row.Children.Add(state);
            row.Children.Add(new TextBlock { Text = name, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });
            _list.Children.Add(row);
        }
        if (devices.Count == 0) _list.Children.Add(Ui.Text(Loc.T("No hay dispositivos emparejados."), wrap: true));
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
    }
}

/// <summary>Latest headlines from the RSS or Atom feeds in the options. Fetched at most every 30 min (shared between panels).</summary>
public sealed class NewsWidget : DockPanel, IDisposable
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, (IReadOnlyList<FeedItem> Items, DateTime At)> Cache = [];

    private readonly WidgetContext _c;
    private readonly StackPanel _list = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(30) };
    private bool _disposed;

    private static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = FeedReader.MaxBytes };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("SackSpace/0.6 (+https://github.com/DarkSack/sackspace)");
        return h;
    }

    public NewsWidget(WidgetContext c)
    {
        _c = c;
        var refresh = Ui.IconButton(Glyphs.Refresh, Loc.T("Actualizar"), () => _ = LoadAsync(force: true), 28);
        var header = Ui.Header(Glyphs.News, Loc.T("Noticias"), refresh);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _timer.Tick += (_, _) => _ = LoadAsync(force: true);
        _timer.Start();
        _ = LoadAsync(force: false);
    }

    private async Task LoadAsync(bool force)
    {
        var urls = FeedReader.Urls(_c.Settings.GetString("feeds", ""));
        if (urls.Count == 0)
        {
            Show([], Loc.T("Añade las direcciones RSS o Atom de tus fuentes en las opciones del panel."));
            return;
        }
        var key = string.Join(" ", urls);
        if (!force && Cache.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(30))
        {
            Show(cached.Items, null);
            return;
        }
        if (_list.Children.Count == 0) _list.Children.Add(Ui.Text(Loc.T("Cargando…")));
        var feeds = await Task.WhenAll(urls.Select(async u =>
        {
            try { return FeedReader.Parse(await Http.GetStringAsync(u), u.Host); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                Log.Warn($"Noticias: {u.Host} no respondió ({ex.Message})");
                return (IReadOnlyList<FeedItem>)[];
            }
        }));
        var items = FeedReader.Merge(feeds, 30);
        Cache[key] = (items, DateTime.UtcNow);
        if (!_disposed) Show(items, items.Count == 0 ? Loc.T("Ninguna fuente respondió con titulares.") : null);
    }

    private void Show(IReadOnlyList<FeedItem> items, string? message)
    {
        _list.Children.Clear();
        if (message is not null) _list.Children.Add(Ui.Text(message, wrap: true));
        foreach (var item in items.Take((int)_c.Settings.GetDouble("count", 8)))
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = item.Title, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis });
            var age = item.Published is { } p ? Ago(DateTimeOffset.UtcNow - p) : "";
            stack.Children.Add(Ui.Text(string.Join(" · ", new[] { item.Source, age }.Where(s => s.Length > 0)), size: 11.5));
            var link = item.Link;
            var row = Ui.Row(stack, () => Shell.Open(link));
            row.ToolTip = link;
            row.Margin = new Thickness(0, 0, 0, 4);
            _list.Children.Add(row);
        }
    }

    private static string Ago(TimeSpan t) => t.TotalMinutes < 1 ? Loc.T("ahora") : t.TotalHours < 1 ? Loc.T("hace {0} min", (int)t.TotalMinutes)
        : t.TotalDays < 1 ? Loc.T("hace {0} h", (int)t.TotalHours) : Loc.T("hace {0} d", (int)t.TotalDays);

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
    }
}

/// <summary>Days left to the user's dates. Redrawn at midnight.</summary>
public sealed class DatesWidget : DockPanel, IDisposable
{
    private readonly WidgetContext _c;
    private readonly StackPanel _list = new();

    public DatesWidget(WidgetContext c)
    {
        _c = c;
        var header = Ui.Header(Glyphs.History, Loc.T("Fechas"));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        c.Services.Clock.Day += Refresh;
        Refresh(DateTime.Now);
    }

    public static IReadOnlyList<DateMark> Marks(WidgetContext c) =>
        DateMarks.Parse(c.Settings.GetString("dates", "Navidad=25/12; Año nuevo=01/01"), DateOnly.FromDateTime(DateTime.Today), c.Settings.GetBool("yearly", true));

    public static string Left(DateMark m) => m.DaysLeft switch { 0 => Loc.T("¡Hoy!"), 1 => Loc.T("Mañana"), _ => Loc.T("{0} días", m.DaysLeft) };

    private void Refresh(DateTime _)
    {
        _list.Children.Clear();
        foreach (var m in Marks(_c))
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 9) };
            var left = new TextBlock { Text = Left(m), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            left.SetResourceReference(TextBlock.ForegroundProperty, m.DaysLeft == 0 ? "AccentBrush" : "TextBrush");
            SetDock(left, Dock.Right);
            row.Children.Add(left);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = m.Name, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });
            var when = Ui.Capitalize(m.Next.ToString(Loc.T("dddd d 'de' MMMM"), Ui.Culture));
            texts.Children.Add(Ui.Text(m.Years is { } y ? Loc.T("{0} · cumple {1}", when, y) : when, size: 11.5));
            row.Children.Add(texts);
            _list.Children.Add(row);
        }
        if (_list.Children.Count == 0) _list.Children.Add(Ui.Text(Loc.T("Escribe tus fechas en las opciones: Nombre=25/12 o Nombre=03/01/1990."), wrap: true));
    }

    public void Dispose() => _c.Services.Clock.Day -= Refresh;
}
