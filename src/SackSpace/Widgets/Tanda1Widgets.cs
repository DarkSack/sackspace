using Loc = SackSpace.Core.Loc;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Shell;

namespace SackSpace.Widgets;

/// <summary>Charge, plugged in or not and time left. Read once a minute and when the power source changes.</summary>
public sealed class BatteryWidget : DockPanel, IDisposable
{
    private readonly WidgetContext _c;
    private readonly TextBlock _percent = new() { FontSize = 30, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = Ui.Text("", wrap: true);
    private readonly ContentControl _bar = new() { Margin = new Thickness(0, 8, 0, 6) };
    private readonly TextBlock _icon;

    public BatteryWidget(WidgetContext c)
    {
        _c = c;
        var header = Ui.Header(Glyphs.Battery, Loc.T("Batería"));
        _icon = (TextBlock)header.Children[0];
        SetDock(header, Dock.Top);
        Children.Add(header);
        _percent.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        _percent.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        var body = new StackPanel();
        body.Children.Add(_percent);
        body.Children.Add(_bar);
        body.Children.Add(_status);
        Children.Add(body);
        c.Services.Clock.Minute += Refresh;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
        Refresh(DateTime.Now);
    }

    private void OnPower(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(() => Refresh(DateTime.Now));

    private void Refresh(DateTime _)
    {
        var s = Power.Read();
        if (!s.HasBattery)
        {
            _percent.Text = "—";
            _bar.Content = null;
            _status.Text = Loc.T("Este PC no tiene batería: va enchufado.");
            return;
        }
        _icon.Text = s.Charging ? Glyphs.BatteryCharging : Glyphs.Battery;
        _percent.Text = s.Percent is { } p ? $"{p} %" : "?";
        _bar.Content = Ui.Bar((s.Percent ?? 0) / 100.0);
        _status.Text = BatteryText.Status(s.Percent, s.Charging, s.PluggedIn, s.SecondsLeft);
    }

    public void Dispose()
    {
        _c.Services.Clock.Minute -= Refresh;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
    }
}

/// <summary>Volume and mute of the default output, and the outputs to switch to. Looks again every second while shown.</summary>
public sealed class VolumeWidget : DockPanel, IDisposable
{
    private readonly WidgetContext _c;
    private readonly Slider _slider;
    private readonly TextBlock _value = Ui.Text("");
    private readonly Button _mute;
    private readonly WrapPanel _outputs = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly DispatcherTimer _poll;
    private string _outputsShown = "";
    private bool _setting;

    public VolumeWidget(WidgetContext c)
    {
        _c = c;
        _mute = Ui.IconButton(Glyphs.Volume, Loc.T("Silenciar"), ToggleMute, 30);
        var header = Ui.Header(Glyphs.Speaker, Loc.T("Volumen"), _value, _mute);
        SetDock(header, Dock.Top);
        Children.Add(header);
        _slider = new Slider { Style = Ui.Style("AccentSlider"), Minimum = 0, Maximum = 100, SmallChange = 2, LargeChange = 10 };
        System.Windows.Automation.AutomationProperties.SetName(_slider, Loc.T("Volumen"));
        _slider.ValueChanged += (_, e) =>
        {
            if (_setting) return;
            CoreAudio.SetVolume((float)(e.NewValue / 100));
            _value.Text = $"{e.NewValue:0} %";
        };
        var body = new StackPanel();
        body.Children.Add(_slider);
        if (c.Settings.GetBool("outputs", true)) body.Children.Add(_outputs);
        Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _poll.Tick += (_, _) => Refresh();
        _poll.Start();
        Refresh();
    }

    private void ToggleMute()
    {
        if (CoreAudio.Read() is { } now) CoreAudio.SetMute(!now.Muted);
        Refresh();
    }

    private void Refresh()
    {
        var now = CoreAudio.Read();
        if (now is not { } v)
        {
            _value.Text = "";
            _slider.IsEnabled = false;
            _outputs.Children.Clear();
            _outputs.Children.Add(Ui.Text(Loc.T("No hay ninguna salida de sonido."), wrap: true));
            return;
        }
        _slider.IsEnabled = true;
        // Not while the user drags: their value wins.
        if (!_slider.IsMouseCaptureWithin)
        {
            _setting = true;
            _slider.Value = Math.Round(v.Volume * 100);
            _setting = false;
            _value.Text = $"{_slider.Value:0} %";
        }
        _mute.Content = v.Muted ? Glyphs.Mute : Glyphs.Volume;
        _mute.ToolTip = v.Muted ? Loc.T("Quitar el silencio") : Loc.T("Silenciar");
        System.Windows.Automation.AutomationProperties.SetName(_mute, (string)_mute.ToolTip);
        _slider.Opacity = v.Muted ? 0.5 : 1;

        if (_outputs.Parent is null) return; // «outputs» turned off
        var outputs = CoreAudio.Outputs();
        var shape = string.Join("|", outputs.Select(o => o.Id + o.IsDefault));
        if (shape == _outputsShown) return;
        _outputsShown = shape;
        _outputs.Children.Clear();
        foreach (var o in outputs)
        {
            var pill = Ui.Pill(o.Name, () =>
            {
                if (!CoreAudio.SetDefault(o.Id)) _c.Toast(Loc.T("Windows no dejó cambiar la salida."));
                _outputsShown = "";
                Refresh();
            }, accent: o.IsDefault, glyph: Glyphs.Speaker);
            pill.Margin = new Thickness(0, 0, 8, 8);
            pill.MaxWidth = 260;
            pill.ToolTip = o.IsDefault ? Loc.T("{0} (la que suena ahora)", o.Name) : o.Name;
            _outputs.Children.Add(pill);
        }
    }

    public void Dispose() => _poll.Stop();
}

/// <summary>Local IP, Wi-Fi network and signal (or cable), and optionally the public IP.</summary>
public sealed class ConnectionWidget : DockPanel, IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static (string Ip, DateTime At)? _public;

    private readonly WidgetContext _c;
    private readonly StackPanel _rows = new();
    private readonly bool _showPublic;

    public ConnectionWidget(WidgetContext c)
    {
        _c = c;
        _showPublic = c.Settings.GetBool("publicIp", false);
        var header = Ui.Header(Glyphs.Globe, Loc.T("IP y Wi-Fi"));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(_rows);
        NetworkChange.NetworkAddressChanged += OnChanged;
        c.Services.Clock.Minute += Refresh;
        Refresh(DateTime.Now);
    }

    private void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { _public = null; Refresh(DateTime.Now); });

    /// <summary>What the internet connection is: Wi-Fi name and bars (0–5), or cable, or none.</summary>
    public static (string Kind, string? Ssid, byte? Bars) Link()
    {
        try
        {
            var profile = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            if (profile is null) return (Loc.T("Sin conexión"), null, null);
            if (profile.IsWlanConnectionProfile)
            {
                // Windows hides the name unless location is allowed for desktop apps.
                var ssid = profile.WlanConnectionProfileDetails?.GetConnectedSsid();
                return ("Wi-Fi", string.IsNullOrEmpty(ssid) ? null : ssid, profile.GetSignalBars());
            }
            return (profile.IsWwanConnectionProfile ? Loc.T("Datos móviles") : Loc.T("Cable"), null, null);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            return (Loc.T("Desconocida"), null, null);
        }
    }

    /// <summary>The IPv4 of the adapter that has a gateway (the one that goes out), else the first one up.</summary>
    public static string? LocalIp()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => n.GetIPProperties())
            .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any)));
        return candidates.SelectMany(p => p.UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a.Address))
            .Select(a => a.Address.ToString())
            .FirstOrDefault();
    }

    private void Refresh(DateTime now)
    {
        var (kind, ssid, bars) = Link();
        _rows.Children.Clear();
        Row(kind == "Wi-Fi" ? Glyphs.Network : Glyphs.Globe, kind == "Wi-Fi" ? ssid ?? Loc.T("Wi-Fi (Windows oculta el nombre)") : kind,
            bars is { } b ? Loc.T("Señal {0} de 5", b) : null);
        Row(Glyphs.Monitor, LocalIp() ?? "—", Loc.T("IP local"));
        if (_showPublic)
        {
            Row(Glyphs.Globe, _public?.Ip ?? "…", Loc.T("IP pública"));
            if (_public is null || DateTime.UtcNow - _public.Value.At > TimeSpan.FromMinutes(30)) _ = FetchPublicAsync();
        }
    }

    private async Task FetchPublicAsync()
    {
        try
        {
            var ip = (await Http.GetStringAsync("https://api.ipify.org")).Trim();
            if (System.Net.IPAddress.TryParse(ip, out _)) _public = (ip, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { _public = (Loc.T("sin respuesta"), DateTime.UtcNow); }
        await Dispatcher.InvokeAsync(() => Refresh(DateTime.Now));
    }

    private void Row(string glyph, string main, string? caption)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
        var icon = Ui.Glyph(glyph, 15);
        icon.Margin = new Thickness(0, 0, 12, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var texts = new StackPanel();
        var big = new TextBox { Text = main, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 15, Padding = new Thickness(0) };
        big.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        texts.Children.Add(big); // selectable, to copy the IP
        if (caption is not null) texts.Children.Add(Ui.Text(caption));
        row.Children.Add(texts);
        _rows.Children.Add(row);
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnChanged;
        _c.Services.Clock.Minute -= Refresh;
    }
}

/// <summary>Type a sum, see the result as you type, Enter keeps it in the list. A click on a past one copies its result.</summary>
public sealed class CalculatorWidget : DockPanel
{
    private readonly WidgetContext _c;
    private readonly TextBox _input;
    private readonly TextBlock _result = new() { FontSize = 26, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _history = new();

    public CalculatorWidget(WidgetContext c)
    {
        _c = c;
        var clear = Ui.IconButton(Glyphs.Delete, Loc.T("Borrar el historial"), () => { _c.Settings.Remove("history"); _c.Save(); ShowHistory(); }, 28);
        var header = Ui.Header(Glyphs.Calculator, Loc.T("Calculadora"), clear);
        SetDock(header, Dock.Top);
        Children.Add(header);

        _input = new TextBox { Style = Ui.Style("GlassTextBox"), FontSize = 15, MaxLength = 200 };
        System.Windows.Automation.AutomationProperties.SetName(_input, Loc.T("Cuenta"));
        _input.TextChanged += (_, _) => Preview();
        _input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (Calculator.Evaluate(_input.Text) is not { } v) return;
            var line = $"{_input.Text.Trim()} = {Calculator.Format(v, Ui.Culture)}";
            var keep = (int)_c.Settings.GetDouble("keep", 8);
            var list = History().Prepend(line).Take(keep).ToList();
            _c.Settings["history"] = new System.Text.Json.Nodes.JsonArray(list.Select(s => (System.Text.Json.Nodes.JsonNode)s).ToArray());
            _c.Save();
            _input.Text = Calculator.Format(v, Ui.Culture);
            _input.CaretIndex = _input.Text.Length;
            ShowHistory();
        };
        var top = new StackPanel();
        top.Children.Add(Ui.WithPlaceholder(_input, "12,5 × 3 + 10%"));
        _result.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        _result.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        _result.Margin = new Thickness(0, 6, 2, 6);
        top.Children.Add(_result);
        SetDock(top, Dock.Top);
        Children.Add(top);
        Children.Add(new ScrollViewer { Content = _history, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        ShowHistory();
    }

    private List<string> History() =>
        _c.Settings["history"] is System.Text.Json.Nodes.JsonArray a ? a.Select(n => (string?)n).OfType<string>().ToList() : [];

    private void Preview()
    {
        var v = Calculator.Evaluate(_input.Text);
        _result.Text = v is { } x ? "= " + Calculator.Format(x, Ui.Culture) : "";
    }

    private void ShowHistory()
    {
        _history.Children.Clear();
        foreach (var line in History())
        {
            var text = Ui.Text(line, size: 13);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            var answer = line[(line.LastIndexOf('=') + 1)..].Trim();
            _history.Children.Add(Ui.Row(text, () => { _input.Text = answer; _input.Focus(); _input.CaretIndex = answer.Length; }));
        }
    }
}

/// <summary>Reminders at a time. TimerService notifies them, even when this panel is not shown.</summary>
public sealed class RemindersWidget : DockPanel, IDisposable
{
    private readonly WidgetContext _c;
    private readonly StackPanel _list = new();
    private readonly TextBox _what, _when;

    public RemindersWidget(WidgetContext c)
    {
        _c = c;
        var header = Ui.Header(Glyphs.Bell, c.Settings.GetString("title", "Recordatorios"));
        SetDock(header, Dock.Top);
        Children.Add(header);

        _what = new TextBox { Style = Ui.Style("GlassTextBox"), FontSize = 13, MaxLength = 200 };
        _when = new TextBox { Style = Ui.Style("GlassTextBox"), FontSize = 13, MaxLength = 30, Width = 110 };
        System.Windows.Automation.AutomationProperties.SetName(_what, Loc.T("Qué"));
        System.Windows.Automation.AutomationProperties.SetName(_when, Loc.T("Cuándo"));
        _what.KeyDown += OnEnter;
        _when.KeyDown += OnEnter;
        var whenBox = Ui.WithPlaceholder(_when, "en 20 min");
        whenBox.Margin = new Thickness(8, 0, 0, 0);
        var inputRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        SetDock(whenBox, Dock.Right);
        inputRow.Children.Add(whenBox);
        inputRow.Children.Add(Ui.WithPlaceholder(_what, "Llamar a…"));
        SetDock(inputRow, Dock.Bottom);
        Children.Add(inputRow);
        Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        c.Services.Timers.Finished += OnFired;
        c.Services.Clock.Minute += Redraw;
        Render();
    }

    private void OnFired(PanelState p) { if (p == _c.Panel) Render(); }
    private void Redraw(DateTime _) => Render();

    private void OnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(_what.Text)) return;
        if (ReminderLogic.ParseWhen(_when.Text, DateTime.Now) is not { } at)
        {
            _c.Toast(Loc.T("No entiendo la hora: prueba «15:30», «en 20 min» o «mañana 9:00»."));
            _when.Focus();
            return;
        }
        var items = ReminderLogic.ReadAll(_c.Settings);
        items.Add(new Reminder(_what.Text.Trim(), at.ToUniversalTime()));
        Save(items);
        _what.Clear();
        _when.Clear();
        _what.Focus();
    }

    private void Save(IEnumerable<Reminder> items)
    {
        ReminderLogic.WriteAll(_c.Settings, items);
        _c.Save();
        _c.Services.Timers.Reschedule();
        Render();
    }

    private void Render()
    {
        _list.Children.Clear();
        var items = ReminderLogic.ReadAll(_c.Settings);
        foreach (var r in items)
        {
            var local = r.At.ToLocalTime();
            var when = local.Date == DateTime.Today ? local.ToString("HH:mm", Ui.Culture)
                : local.Date == DateTime.Today.AddDays(1) ? Loc.T("mañana {0}", local.ToString("HH:mm", Ui.Culture))
                : local.ToString("d MMM HH:mm", Ui.Culture);
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5), Background = Brushes.Transparent };
            var time = Ui.Text(when, size: 12.5);
            time.Width = 86;
            time.VerticalAlignment = VerticalAlignment.Center;
            var delete = Ui.IconButton(Glyphs.Close, Loc.T("Borrar"), () => Save(items.Where(x => x != r)), 24);
            delete.FontSize = 10;
            SetDock(time, Dock.Left);
            SetDock(delete, Dock.Right);
            var text = new TextBlock { Text = r.Text, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.ForegroundProperty, r.Notified ? "TextTertiaryBrush" : "TextBrush");
            if (r.Notified) text.TextDecorations = TextDecorations.Strikethrough;
            row.Children.Add(time);
            row.Children.Add(delete);
            row.Children.Add(text);
            _list.Children.Add(row);
        }
        if (items.Count == 0) _list.Children.Add(Ui.Text(Loc.T("Sin recordatorios. Escribe qué y cuándo abajo, y pulsa Intro."), wrap: true));
    }

    public void Dispose()
    {
        _c.Services.Timers.Finished -= OnFired;
        _c.Services.Clock.Minute -= Redraw;
    }
}
