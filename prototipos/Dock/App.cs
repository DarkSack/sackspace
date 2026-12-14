using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using SackSpace.Interop;

namespace DockPrototipo;

/// <summary>
/// Dock prototype (Phase 2). Arguments:
///   (none)              show the Dock until closed (Alt+F4 does not reach it: end it from Task Manager or --seconds)
///   --seconds N         close after N seconds
///   --bench FILE        measure idle and magnification CPU and memory, write FILE and exit
///   --mica FILE         open a Mica test window for 8 s and write the DWM results to FILE
///   --log FILE          where activation results go
///   --gpu               hardware rendering instead of software (comparison only)
///   --dwm               non-layered window with DWM transparency instead of AllowsTransparency
///   --simple            only the icon under the pointer grows (1.2), neighbours stay put
///   --lowq              bilinear icon scaling instead of high quality (comparison only)
/// Rendering is software-only, like SackSpace.
/// </summary>
internal static class App
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (!args.Contains("--gpu")) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        DockWindow.LowQualityIcons = args.Contains("--lowq");
        DockWindow.DwmTransparency = args.Contains("--dwm");
        DockWindow.SimpleHover = args.Contains("--simple");
        string? Arg(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        Bench.LogPath = Arg("--log");

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        if (Arg("--mica") is { } micaOut) return app.Run(MicaTest.Create(micaOut));

        var pinned = new List<Pinned>
        {
            new("Explorador", @"C:\Windows\explorer.exe"),
            new("Bloc de notas", @"C:\Windows\System32\notepad.exe"),
            new("Terminal", @"C:\Windows\System32\cmd.exe"),
        };
        var dock = new DockWindow(pinned, Arg("--bench"));
        if (Arg("--seconds") is { } s && int.TryParse(s, out var secs))
            new DispatcherTimer(TimeSpan.FromSeconds(secs), DispatcherPriority.Normal, (_, _) => dock.Close(), app.Dispatcher).Start();
        return app.Run(dock);
    }
}

internal static class Bench
{
    public static string? LogPath;

    public static void Log(string line)
    {
        if (LogPath is not null) File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
    }

    /// <summary>5 s warm-up, 20 s idle, 20 s of magnification sweep at 60 Hz, 20 s at 30 Hz.</summary>
    public static async Task Run(DockWindow dock, WindowTracker tracker, string outPath)
    {
        var p = Process.GetCurrentProcess();
        var lines = new List<string>();
        void Mem(string tag)
        {
            p.Refresh();
            lines.Add($"{tag}.privadaMB={p.PrivateMemorySize64 / 1048576.0:F1}");
            lines.Add($"{tag}.wsMB={p.WorkingSet64 / 1048576.0:F1}");
        }

        await Task.Delay(5000);
        Mem("inicio");
        lines.Add($"ventanas={tracker.Windows.Count}");
        lines.Add($"enumMs={tracker.EnumMs:F2}");

        p.Refresh();
        var t0 = p.TotalProcessorTime;
        var ev0 = tracker.Events;
        await Task.Delay(20000);
        p.Refresh();
        lines.Add($"quieto.cpuMs20s={(p.TotalProcessorTime - t0).TotalMilliseconds:F0}");
        lines.Add($"quieto.eventosShell={tracker.Events - ev0}");
        Mem("quieto");

        foreach (var hz in new[] { 60, 30 })
        {
            var calls0 = dock.MagnifyCalls;
            var sw = Stopwatch.StartNew();
            var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / hz) };
            timer.Tick += (_, _) =>
            {
                // Sweep across the row and back every 2 s, as a pointer gliding over the Dock would.
                var phase = sw.Elapsed.TotalSeconds % 2 / 2;
                var x = (phase < 0.5 ? phase * 2 : 2 - phase * 2) * dock.RowWidth;
                dock.Magnify(x);
            };
            p.Refresh();
            t0 = p.TotalProcessorTime;
            timer.Start();
            await Task.Delay(20000);
            timer.Stop();
            p.Refresh();
            var cpu = (p.TotalProcessorTime - t0).TotalMilliseconds;
            lines.Add($"aumento{hz}.cpuMs20s={cpu:F0}");
            lines.Add($"aumento{hz}.nucleoPct={cpu / 20000 * 100:F1}");
            lines.Add($"aumento{hz}.cuadros={dock.MagnifyCalls - calls0}");
            dock.Magnify(null);
            Mem($"aumento{hz}");
        }

        lines.Add($"eventosShell={tracker.Events}");
        lines.Add($"eventosMsTotal={tracker.EventMs:F2}");
        lines.Add($"render={RenderOptions.ProcessRenderMode} lowq={DockWindow.LowQualityIcons} dwm={DockWindow.DwmTransparency} simple={DockWindow.SimpleHover} tier={RenderCapability.Tier >> 16}");
        lines.Add($"filaAnchoDip={dock.RowWidth:F0}");
        lines.Add($"ventanaDip={dock.ActualWidth:F0}x{dock.ActualHeight:F0}");
        lines.Add("apps=" + string.Join(" | ", tracker.Windows.Select(w => $"{System.IO.Path.GetFileName(w.Path)}[{w.Aumid ?? "-"}]")));
        lines.Add("iconos=" + dock.Describe());
        File.WriteAllLines(outPath, lines);
        dock.Close();
    }
}

/// <summary>Checks that DWMWA_SYSTEMBACKDROP_TYPE gives a WPF window real Mica under software rendering.</summary>
internal static class MicaTest
{
    private const int DWMSBT_MAINWINDOW = 2;

    public static Window Create(string outPath)
    {
        var w = new Window
        {
            Title = "Mica (prueba)", Width = 520, Height = 320, Left = 200, Top = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Background = Brushes.Transparent,
            Content = new TextBlock { Text = "Centro de personalización · prueba de Mica", Foreground = Brushes.White, FontSize = 20, Margin = new Thickness(24, 48, 24, 24) },
        };
        WindowChrome.SetWindowChrome(w, new WindowChrome { GlassFrameThickness = new Thickness(-1), CaptionHeight = 32, UseAeroCaptionButtons = true });
        w.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
            var margins = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            var hrExtend = Native.DwmExtendFrameIntoClientArea(hwnd, ref margins);
            var dark = 1;
            var hrDark = Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            var type = DWMSBT_MAINWINDOW;
            var hrBackdrop = Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));
            File.WriteAllLines(outPath,
            [
                $"hrExtend=0x{hrExtend:X8}", $"hrDark=0x{hrDark:X8}", $"hrBackdrop=0x{hrBackdrop:X8}",
                $"renderMode={RenderOptions.ProcessRenderMode}", $"hwnd=0x{hwnd.ToInt64():X}",
                Native.GetWindowRect(hwnd, out var r) ? $"rect={r.Left},{r.Top},{r.Right},{r.Bottom}" : "rect=?",
            ]);
        };
        new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.Normal, (_, _) => w.Close(), w.Dispatcher).Start();
        return w;
    }
}
