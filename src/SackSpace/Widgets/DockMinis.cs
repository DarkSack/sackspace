using Loc = SackSpace.Core.Loc;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Widgets;

/// <summary>
/// The Dock's mini views: one icon cell each, the full widget opens as a popover on click.
/// They listen to the shared services only while the Dock is visible (WidgetContext.WhileVisible).
/// </summary>
public static class DockMinis
{
    /// <summary>Two lines scaled to fit the cell: a big one and a small one under it.</summary>
    private static (Viewbox Box, TextBlock Big, TextBlock Small) TwoLines()
    {
        var big = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        big.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        big.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        var small = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        small.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        var stack = new StackPanel { MinWidth = 46 };
        stack.Children.Add(big);
        stack.Children.Add(small);
        return (new Viewbox { Child = stack, Margin = new Thickness(1), Stretch = Stretch.Uniform }, big, small);
    }

    /// <summary>Two lines read every interval while the Dock is visible: (big, small, tooltip).</summary>
    public sealed class Poll : Grid, IDisposable
    {
        private readonly System.Windows.Threading.DispatcherTimer _timer;

        public Poll(WidgetContext c, TimeSpan every, Func<(string Big, string Small, string Tip)> read)
        {
            var (box, big, small) = TwoLines();
            Children.Add(box);
            _timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = every };
            void Show() { var (b, s, t) = read(); big.Text = b; small.Text = s; ToolTip = t; }
            _timer.Tick += (_, _) => Show();
            c.WhileVisible(() => { Show(); _timer.Start(); }, _timer.Stop);
        }

        public void Dispose() => _timer.Stop();
    }

    public static (string, string, string) BatteryLine()
    {
        var s = Interop.Power.Read();
        if (!s.HasBattery) return ("—", Loc.T("Batería"), Loc.T("Este PC no tiene batería: va enchufado."));
        return ($"{s.Percent}%", s.Charging ? Loc.T("Cargando") : Loc.T("Batería"), BatteryText.Status(s.Percent, s.Charging, s.PluggedIn, s.SecondsLeft));
    }

    public static (string, string, string) VolumeLine()
    {
        if (Interop.CoreAudio.Read() is not { } v) return ("—", Loc.T("Volumen"), Loc.T("No hay ninguna salida de sonido."));
        return (v.Muted ? Glyphs.Mute : $"{v.Volume * 100:0}", v.Muted ? Loc.T("Silencio") : Loc.T("Volumen"), v.Name);
    }

    private static GpuCounter? _gpu;

    public static (string, string, string) GpuLine()
    {
        _gpu ??= new GpuCounter(); // one for every Dock cell; lives as long as the app
        var use = _gpu.Read();
        return (use is { } u ? $"{u * 100:0}%" : "—", "GPU", GpuWidget.Card().Name);
    }

    public static (string, string, string) DatesLine(WidgetContext c)
    {
        var first = DatesWidget.Marks(c).FirstOrDefault();
        return first is null ? ("—", Loc.T("Fechas"), "") : (first.DaysLeft == 0 ? "!" : $"{first.DaysLeft}", first.Name, $"{first.Name}: {DatesWidget.Left(first)}");
    }

    public static (string, string, string) ConnectionLine()
    {
        var (kind, ssid, bars) = ConnectionWidget.Link();
        var ip = ConnectionWidget.LocalIp() ?? "—";
        return (kind == "Wi-Fi" && bars is { } b ? $"{b}/5" : kind == "Wi-Fi" ? "Wi-Fi" : ip.Split('.').LastOrDefault() ?? "—",
            kind == "Wi-Fi" ? "Wi-Fi" : kind, $"{ssid ?? kind} · {ip}");
    }

    public sealed class Clock : Grid, IDisposable
    {
        private readonly WidgetContext _c;
        private readonly TextBlock _time, _date;

        public Clock(WidgetContext c)
        {
            _c = c;
            var (box, big, small) = TwoLines();
            (_time, _date) = (big, small);
            Children.Add(box);
            c.WhileVisible(() => { c.Services.Clock.Minute += Tick; Tick(DateTime.Now); }, () => c.Services.Clock.Minute -= Tick);
        }

        private void Tick(DateTime now)
        {
            _time.Text = now.ToString(_c.Settings.GetBool("format24", true) ? "HH:mm" : "h:mm", Ui.Culture);
            _date.Text = now.ToString("ddd d", Ui.Culture);
            ToolTip = Ui.Capitalize(now.ToString(Loc.T("dddd, d 'de' MMMM"), Ui.Culture));
        }

        public void Dispose() => _c.Services.Clock.Minute -= Tick;
    }

    public sealed class Cpu : Grid, IDisposable
    {
        private readonly WidgetContext _c;
        private readonly TextBlock _value, _label;
        private readonly Border _bar = new() { Height = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left };

        public Cpu(WidgetContext c)
        {
            _c = c;
            var (box, big, small) = TwoLines();
            (_value, _label) = (big, small);
            _label.Text = Loc.T("CPU");
            _bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var track = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, -1), Height = 3 };
            var bg = new Border { CornerRadius = new CornerRadius(1.5) };
            bg.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
            track.Children.Add(bg);
            track.Children.Add(_bar);
            Children.Add(box);
            Children.Add(track);
            var sampler = c.Services.System;
            c.WhileVisible(() =>
            {
                sampler.Sampled += Show;
                sampler.Subscribe(this, TimeSpan.FromSeconds(2), SampleKinds.Basic);
                if (sampler.Last is { } last) Show(last);
            }, Stop);
        }

        private void Show(SystemSample s)
        {
            _value.Text = $"{s.Cpu * 100:0}%";
            _bar.Width = Math.Max(0, ActualWidth - 16) * Math.Clamp(s.Cpu, 0, 1);
            ToolTip = string.Format(Ui.Culture, Loc.T("Procesador {0:0} % · Memoria {1:0} %"), s.Cpu * 100, s.Ram * 100);
        }

        private void Stop()
        {
            _c.Services.System.Sampled -= Show;
            _c.Services.System.Unsubscribe(this);
        }

        public void Dispose() => Stop();
    }

    public sealed class Media : Grid, IDisposable
    {
        private readonly WidgetContext _c;
        private readonly Border _art = new() { CornerRadius = new CornerRadius(10), Margin = new Thickness(3) };
        private readonly TextBlock _glyph = Ui.Glyph(Glyphs.Music, 20, "AccentBrush");
        private readonly TextBlock _state = Ui.Glyph(Glyphs.Play, 11, "TextBrush");

        public Media(WidgetContext c)
        {
            _c = c;
            _art.Child = _glyph;
            _glyph.HorizontalAlignment = HorizontalAlignment.Center;
            _glyph.VerticalAlignment = VerticalAlignment.Center;
            var badge = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = _state };
            badge.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            _state.HorizontalAlignment = HorizontalAlignment.Center;
            _state.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_art);
            Children.Add(badge);
            c.Services.Media.EnsureStarted();
            c.WhileVisible(() => { c.Services.Media.Changed += Update; Update(); }, () => c.Services.Media.Changed -= Update);
        }

        private void Update()
        {
            var s = _c.Services.Media.State;
            if (s?.Artwork is { } art)
            {
                _art.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
                _glyph.Visibility = Visibility.Collapsed;
            }
            else
            {
                _art.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                _glyph.Visibility = Visibility.Visible;
            }
            _state.Text = s is { IsPlaying: true } ? Glyphs.Pause : Glyphs.Play;
            ToolTip = s is null ? Loc.T("No suena nada") : $"{s.Title} · {s.Artist}";
        }

        public void Dispose() => _c.Services.Media.Changed -= Update;
    }

    public sealed class Weather : Grid, IDisposable
    {
        private readonly WidgetContext _c;
        private readonly TextBlock _temp, _sky;
        private DateTime _last;

        public Weather(WidgetContext c)
        {
            _c = c;
            var (box, big, small) = TwoLines();
            (_temp, _sky) = (big, small);
            _sky.FontFamily = new FontFamily("Segoe UI Symbol");
            _sky.FontSize = 13;
            Children.Add(box);
            _temp.Text = "—";
            c.WhileVisible(() => { c.Services.Clock.Minute += OnMinute; _ = Load(); }, () => c.Services.Clock.Minute -= OnMinute);
        }

        private void OnMinute(DateTime now)
        {
            if (now - _last >= WeatherService.MaxAge) _ = Load();
        }

        private async Task Load()
        {
            var city = _c.Settings.GetString("city", "").Trim();
            if (city.Length == 0) { _temp.Text = "?"; ToolTip = Loc.T("Escribe tu ciudad en las opciones del widget."); return; }
            try
            {
                var r = await WeatherService.Get(city);
                _last = DateTime.Now;
                var (sky, symbol) = WeatherCodes.Describe(r.Code);
                _temp.Text = $"{r.Temperature:0}°";
                _sky.Text = symbol;
                ToolTip = $"{r.Place}: {sky}";
            }
            catch (Exception ex) when (ex is global::System.Net.Http.HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                _temp.Text = "—";
                ToolTip = Loc.T("Sin conexión. Lo intento de nuevo en un rato.");
            }
        }

        public void Dispose() => _c.Services.Clock.Minute -= OnMinute;
    }

    public sealed class Timer : Grid, IDisposable
    {
        private readonly WidgetContext _c;
        private readonly TextBlock _time, _caption;

        public Timer(WidgetContext c)
        {
            _c = c;
            var (box, big, small) = TwoLines();
            (_time, _caption) = (big, small);
            Children.Add(box);
            c.Services.Timers.Finished += OnFinished;
            c.WhileVisible(() => { c.Services.Clock.Second += Tick; Tick(DateTime.Now); }, () => c.Services.Clock.Second -= Tick);
        }

        private void OnFinished(PanelState p) { if (p == _c.Panel) Tick(DateTime.Now); }

        private void Tick(DateTime _)
        {
            var s = _c.Settings;
            _time.Text = TimerLogic.Format(TimerLogic.Shown(s, DateTime.UtcNow));
            _caption.Text = TimerLogic.IsRunning(s) ? "▶" : "‖";
        }

        public void Dispose()
        {
            _c.Services.Timers.Finished -= OnFinished;
            _c.Services.Clock.Second -= Tick;
        }
    }
}
