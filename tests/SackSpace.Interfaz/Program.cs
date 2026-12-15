using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using Forms = System.Windows.Forms;

namespace SackSpace.Interfaz;

/// <summary>
/// SackSpace.Interfaz.exe SackSpace.exe CARPETA: opens SackSpace with its own data folder, uses the Dock
/// with the pointer and the keyboard, and leaves resultado.md and a picture per check in CARPETA.
/// SackSpace.Interfaz.exe --actualizar SackSpace.exe CARPETA: an installed older version, updated from its own notice.
/// It is also the apps the Dock shows (copies of this exe started with other arguments).
/// </summary>
internal static class Program
{
    private static string _exe = "", _out = "", _data = "";
    private static Process? _app;
    private static int _failed, _shot;
    private static string? _detail;
    private static readonly List<string> Report = [];

    [STAThread]
    private static int Main(string[] args)
    {
        Win.SetProcessDpiAwarenessContext(-4);
        if (args.Length == 0 || args[0] == "--ventana") { Forms.Application.Run(new AppWindow(args)); return 0; }
        if (args.Length == 1 && File.Exists(args[0])) { File.WriteAllText(args[0] + ".abierto", ""); return 0; } // a file dropped on its icon

        // It moves the pointer and changes Windows settings: never on somebody's PC.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return 2;
        var update = args[0] == "--actualizar";
        if (update) args = args[1..];
        _exe = Path.GetFullPath(args[0]);
        _out = Path.GetFullPath(args[1]);
        _data = update ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SackSpace") : Path.Combine(_out, "datos");
        Directory.CreateDirectory(_out);
        Directory.CreateDirectory(_data);
        Win.Resolution(1920, 1080);
        Thread.Sleep(2000);
        Shoot("00-escritorio");
        try
        {
            if (update) Update();
            else
            {
                FirstRun();
                Pointer();
                AutoHide();
                ReserveSpace();
                Taskbar();
                Edges();
                Scaling();
                MissingDisplay();
                Reminder();
                Accessibility();
            }
        }
        catch (Exception ex) { _failed++; Report.Add($"| **Banco interrumpido** | ❌ | {ex.GetType().Name}: {ex.Message} |"); }
        finally
        {
            Stop();
            foreach (var n in new[] { "AppA", "AppB", "AppC" }) foreach (var p in Process.GetProcessesByName(n)) p.Kill();
        }
        var logs = Path.Combine(_data, "logs");
        var errors = Directory.Exists(logs) ? Directory.GetFiles(logs).SelectMany(File.ReadLines).Where(l => l.Contains("[ERROR]")).ToList() : [];
        if (errors.Count > 0) { _failed++; Report.Add($"| Registro sin errores | ❌ | {errors.Count}: {errors[0].Replace('|', '/')} |"); }
        File.WriteAllLines(Path.Combine(_out, "resultado.md"), ["| Prueba | | Detalle |", "|---|---|---|", .. Report]);
        return _failed == 0 ? 0 : 1;
    }

    // ── Checks ────────────────────────────────────────────────

    /// <summary>The whole way a person updates: the notice a minute after start, «Instalar», and the wizard to its last page.</summary>
    private static void Update()
    {
        var old = FileVersionInfo.GetVersionInfo(_exe).ProductVersion!;
        Check($"La {old.Split('+')[0]} avisa de la versión nueva y baja el asistente", () =>
        {
            for (var tries = 0; tries < 4; tries++) // GitHub limits how often the runners' shared address may ask
            {
                Stop();
                _app = Process.Start(_exe);
                if (!Until(() => Button("Instalar") is not null, 90)) continue;
                Thread.Sleep(500);
                Shoot("aviso");
                ClickOn(Button("Instalar")!);
                return Until(() => Wizard() is not null, 120);
            }
            return false;
        });
        if (Wizard() is null) return;
        var config = JsonNode.Parse(File.ReadAllText(ConfigFile))!["workspaces"]!.AsArray().Count;
        Check("El asistente llega al final", () =>
        {
            var steps = new List<string>();
            string[] accept = ["I accept the agreement", "Acepto el acuerdo"], forward = ["Next", "Siguiente", "Install", "Instalar", "Finish", "Finalizar", "OK", "Aceptar"];
            var accepted = false;
            var done = Until(() =>
            {
                if (Wizard() is not { } w) return true;
                Thread.Sleep(700);
                var controls = Win.Controls(w.Handle);
                var next = !accepted ? controls.FirstOrDefault(c => accept.Contains(c.Text)) : default;
                if (next.Text is not null) accepted = true;
                else next = controls.FirstOrDefault(c => forward.Contains(c.Text.TrimEnd(' ', '>')));
                if (next.Text is null) return false; // copying files
                steps.Add(next.Text);
                Shoot($"asistente-{steps.Count:00}");
                Win.Move(next.Box.X, next.Box.Y);
                Win.Click();
                return false;
            }, 180);
            _detail = string.Join(" › ", steps);
            return done;
        });
        Check("Queda abierta la versión nueva, con la configuración", () =>
        {
            var open = Until(() => Process.GetProcessesByName("SackSpace").Length == 1, 20);
            Thread.Sleep(8000);
            _app = Process.GetProcessesByName("SackSpace").FirstOrDefault();
            var now = FileVersionInfo.GetVersionInfo(_exe).ProductVersion!;
            var kept = Config()["workspaces"]!.AsArray().Count == config;
            _detail = $"de {old} a {now}; abierta: {open && _app is not null}; conserva los espacios: {kept}";
            return open && _app is not null && now != old && kept;
        });
    }

    private static void FirstRun()
    {
        _app = Process.Start(_exe, ["--data", _data]);
        Check("Primer arranque con la carpeta vacía", () => Until(() => File.Exists(ConfigFile) && Win.Windows(_app.Id).Count > 0, 40));
        Thread.Sleep(3000);
        Shoot("01-primer-arranque");
    }

    private static void Pointer()
    {
        Start(_ => { });
        Open("AppA", "Uno", 200, 150);
        Open("AppA", "Dos", 320, 230);
        Open("AppC", "Suelta", 900, 150);
        Check("Las apps abiertas salen en el Dock", () => Until(() => Cell("App sin fijar") is not null && Status("App A").StartsWith('2'), 5));

        Check("Nombre al pasar el puntero", () => { Over("App B"); return Until(() => Floating("App B") is not null, 1); });
        Check("Tarjetas de las ventanas", () => { Over("App A"); return Until(() => Floating("Uno") is not null && Floating("Dos") is not null, 3); });
        Check("Clic en una tarjeta trae su ventana", () =>
        {
            Over("App A");
            Until(() => Floating("Uno") is not null, 3);
            ClickOn(Floating("Uno")!);
            return Until(() => Win.FrontTitle() == "Uno", 3);
        });
        Check("Cerrar una ventana desde su tarjeta", () =>
        {
            Rest();
            Over("App A");
            Until(() => Floating("Dos") is not null, 3);
            var card = Floating("Dos")!.Current.BoundingRectangle;
            Win.Move((int)(card.Left + card.Width / 2), (int)(card.Top + card.Height / 2));
            Thread.Sleep(200);
            ClickOn(AllFloating("Cerrar la ventana").OrderBy(b => Math.Abs(b.Current.BoundingRectangle.Right - card.Right)).First());
            return Until(() => Win.Titled("Dos") is null, 3) && Win.Titled("Uno") is not null;
        });
        Check("Clic: minimiza la de delante y la devuelve", () =>
        {
            Rest();
            ClickOn(Win.Titled("Uno")!);
            ClickCell("App A");
            if (!Until(() => Win.IsIconic(Win.Titled("Uno")!.Handle), 3)) return false;
            Rest();
            ClickCell("App A");
            return Until(() => !Win.IsIconic(Win.Titled("Uno")!.Handle) && Win.FrontTitle() == "Uno", 3);
        });
        Check("Clic central abre otra", () => { Over("App B"); Win.Click("middle"); return Until(() => Win.Titled("App B") is not null, 10); });
        Thread.Sleep(600);

        Check("Menú con el clic derecho", () => { Rest(); Over("App A"); Win.Click("right"); return Until(() => Item("Abrir otra ventana") is not null, 3); });
        Check("El menú queda entero por encima del Dock", () => Until(() => AboveDock("Cerrar la ventana"), 2));
        Check("El menú se cierra al hacer clic en otra app", () => { ClickOn(Win.Titled("App B")!); return Until(() => Item("Abrir otra ventana") is null, 2); });
        Check("Fijar desde el menú", () =>
        {
            Rest();
            Over("App sin fijar");
            Win.Click("right");
            Until(() => Item("Fijar en el Dock") is not null, 3);
            ClickOn(Item("Fijar en el Dock")!);
            return Until(() => Ids().Count == 7, 3);
        });
        Check("Esc cierra el menú y devuelve el foco", () =>
        {
            Rest();
            ClickOn(Win.Titled("App B")!);
            Over("App A");
            Win.Click("right");
            if (!Until(() => Item("Abrir otra ventana") is not null, 3)) return false;
            Win.Keys(0x1B);
            var closed = Until(() => Item("Abrir otra ventana") is null, 2);
            var back = Until(() => Win.FrontTitle() == "App B", 2);
            _detail = $"se cierra: {closed}; delante: {Win.FrontTitle()}";
            return closed && back;
        });
        Check("Desplegable del reloj", () => { Rest(); ClickCell("Reloj"); return Until(() => Popover() is not null, 3); });
        Check("El desplegable se cierra al hacer clic en otra app", () => { ClickOn(Win.Titled("App B")!); return Until(() => Popover() is null, 2); });
        Check("Un segundo clic en el reloj lo cierra", () =>
        {
            Rest();
            if (Popover() is null) ClickCell("Reloj");
            if (!Until(() => Popover() is not null, 3)) return false;
            ClickCell("Reloj");
            Rest();
            return Until(() => Popover() is null, 2);
        });
        Check("Arrastrar para reordenar", () =>
        {
            Rest();
            var b = Cell("App B")!.Value;
            Drag("App A", b.X + b.Width / 3, b.Y);
            return Until(() => Ids().IndexOf("a") > Ids().IndexOf("b"), 3);
        });
        Check("Arrastrar fuera lo quita y «Deshacer» lo devuelve", () =>
        {
            Rest();
            var a = Cell("App A")!.Value;
            Drag("App A", a.X, a.Y - 300);
            if (!Until(() => !Ids().Contains("a"), 3) || !Until(() => Floating("Deshacer") is not null, 2)) return false;
            Shoot("deshacer");
            ClickOn(Floating("Deshacer")!);
            return Until(() => Ids().Contains("a"), 3);
        });
        Check("Soltar un archivo en un icono lo abre con esa app", () =>
        {
            Rest();
            var file = Path.Combine(_out, "soltado.txt");
            File.WriteAllText(file, "x");
            Process.Start(App("AppC"), ["--ventana", "Archivo", "500", "300", file]);
            Until(() => Win.Titled("Archivo") is not null, 10);
            Thread.Sleep(800);
            var from = Win.Titled("Archivo")!.Box;
            Win.Move(from.X, from.Y);
            Win.Down();
            Thread.Sleep(150);
            var b = Cell("App B")!.Value;
            Win.Move(b.X, b.Y, 30);
            Thread.Sleep(300);
            Win.Up();
            return Until(() => File.Exists(file + ".abierto"), 10);
        });
        Check("La lupa abre el buscador y Esc lo cierra", () =>
        {
            Rest();
            ClickOn(Win.Titled("App B")!);
            var before = Win.FrontTitle();
            ClickCell("Buscar");
            if (!Until(() => SearchBox() is not null, 3)) return false;
            Thread.Sleep(500);
            Shoot("buscador");
            if (!DockShown || !OnTop(Cell("App A")!.Value)) { _detail = "el Dock quedó tapado"; return false; }
            Win.Keys(0x1B);
            return Until(() => SearchBox() is null && Win.FrontTitle() == before, 3);
        });
        Check("Teclado: Ctrl+Alt+Mayús+D entra y Esc devuelve el foco", () =>
        {
            Rest();
            ClickOn(Win.Titled("App B")!);
            var before = Win.FrontTitle();
            Win.Keys(0x11, 0x12, 0x10, 0x44);
            if (!Until(() => Win.FrontTitle() == "SackSpace Dock", 2)) return false;
            Win.Keys(0x27);
            Shoot("teclado");
            Win.Keys(0x1B);
            return Until(() => Win.FrontTitle() == before, 2);
        });
        Check("Otro escritorio virtual: sus apps no son las de este", () =>
        {
            Win.Keys(0x11, 0x5B, 0x44);
            Thread.Sleep(1500);
            // Windows 11 shows the new desktop's name over the bottom of the screen for a moment.
            var here = Until(() => Cell("App A") is { } a && OnTop(a), 8);
            var gone = Until(() => Status("App A") == "", 5);
            Shoot("escritorio-virtual");
            Win.Keys(0x11, 0x5B, 0x73);
            var back = Until(() => Status("App A") != "", 5);
            _detail = $"el Dock se ve: {here}; sin las apps del otro: {gone}; al volver están: {back}";
            return here && gone && back;
        });
        Check("Pantalla completa: el Dock se quita y vuelve", () =>
        {
            using var full = Process.Start(App("AppC"), ["--ventana", "Completa", "completa"]);
            Until(() => Win.FrontTitle() == "Completa", 5);
            var gone = Until(() => !DockShown, 10);
            _detail = $"delante: {Win.FrontTitle()}; aviso de Windows: {Win.NotificationState()}; se quita: {gone}";
            Shoot("completa");
            full.Kill();
            var back = Until(() => DockShown, 10);
            _detail += $"; vuelve: {back}";
            return gone && back;
        });
    }

    private static void AutoHide()
    {
        Start(d => d["autoHide"] = true, shown: false);
        Check("Auto-ocultar: empieza escondido", () => Until(() => !DockShown, 5));
        Check("Vuelve al llevar el puntero al borde", Reveal);
        Check("Se va al salir el puntero", () => { Over("App A"); Thread.Sleep(1200); return DockShown && Leave(); });
        Check("Se va también al salir por la tarjeta", () =>
        {
            Reveal();
            Over("App A");
            Until(() => Floating("Uno") is not null, 3);
            var c = Floating("Uno")!.Current.BoundingRectangle;
            Win.Move((int)(c.Left + c.Width / 2), (int)(c.Top + c.Height / 2));
            Thread.Sleep(1500);
            return DockShown && Leave();
        });
        Check("Se va tras cerrar el menú con un clic fuera", () =>
        {
            Reveal();
            Over("App A");
            Win.Click("right");
            Until(() => Item("Abrir otra ventana") is not null, 3);
            Thread.Sleep(1500);
            if (!DockShown) return false;
            ClickOn(Win.Titled("App B")!);
            return Until(() => !DockShown, 4);
        });
        Check("Sigue ahí al reordenar, con el puntero encima", () =>
        {
            Reveal();
            var b = Cell("App B")!.Value;
            var order = string.Join(",", Ids());
            Drag("App A", b.X + b.Width / 3, b.Y);
            Thread.Sleep(1500);
            return order != string.Join(",", Ids()) && DockShown && Leave();
        });
        Check("«Deshacer» se puede pulsar al quitar un icono", () =>
        {
            Reveal();
            var a = Cell("App A")!.Value;
            Drag("App A", a.X, a.Y - 300);
            Thread.Sleep(2000);
            if (Floating("Deshacer") is not { } undo) return false;
            ClickOn(undo);
            return Until(() => Ids().Contains("a"), 3);
        });
    }

    private static void ReserveSpace()
    {
        Stop();
        var before = Win.WorkArea();
        Start(d => d["reserveSpace"] = true);
        Check("Reservar espacio: una ventana maximizada no lo tapa", () =>
        {
            if (!Until(() => Win.WorkArea().Bottom < before.Bottom, 5)) return false;
            var w = Win.Titled("App B")!;
            Win.ShowWindow(w.Handle, 3);
            Thread.Sleep(800);
            var ok = Win.Titled("App B")!.Box.Bottom <= Cell("App A")!.Value.Top;
            Shoot("maximizada");
            Win.ShowWindow(w.Handle, 9);
            return ok;
        });
        Stop();
        Check("Y Windows recupera el espacio aunque se cierre a la fuerza", () =>
        {
            if (Until(() => Win.WorkArea() == before, 8)) return true;
            // The older build does not do it by itself: there SackSpace does when it opens again.
            Start(_ => { });
            var again = Until(() => Win.WorkArea() == before, 8);
            _detail = $"no lo recupera solo; al volver a abrir SackSpace: {again}";
            return again && Environment.OSVersion.Version.Build < 22000;
        });
    }

    private static void Taskbar()
    {
        var before = Win.TaskbarState();
        Start(d => d["hideTaskbar"] = true);
        Check("Ocultar la barra de Windows: el Dock baja a su sitio", () =>
            Until(() => (Win.TaskbarState() & 1) == 1 && DockWindow() is { } w && w.Box.Bottom == Win.WorkArea().Bottom, 8));
        Start(_ => { });
        Check("Tras un cierre forzado, la barra vuelve", () => Until(() => Win.TaskbarState() == before, 5));
    }

    private static void Edges()
    {
        foreach (var edge in new[] { "left", "right", "top" })
        {
            Start(d => { d["edge"] = edge; d["hoverEffect"] = edge == "top" ? "magnify" : "grow"; });
            Check($"Borde {edge}: la tarjeta cabe en la pantalla", () =>
            {
                Over("App B");
                return Until(() => Floating("App B") is { } card && card.Current.BoundingRectangle is var r
                    && r.Left >= 0 && r.Top >= 0 && r.Right <= Win.Screen().Right && r.Bottom <= Win.Screen().Bottom, 3);
            });
        }
    }

    /// <summary>Windows' scaling changed with SackSpace open: the Dock grows with it and still answers where it is drawn.</summary>
    private static void Scaling()
    {
        Start(_ => { });
        var normal = Cell("App A")!.Value.Width;
        foreach (var percent in new[] { 125, 150, 100 })
            Check($"Escala {percent} %: el Dock se adapta en vivo", () =>
            {
                if (!Win.Scale(percent, out var why)) { _detail = why; return false; }
                Thread.Sleep(4000);
                var size = Until(() => Cell("App A") is { } c && Math.Abs(c.Width - normal * percent / 100.0) <= 2, 5);
                var b = DockWindow()!.Box;
                var fits = b.Left >= 0 && b.Right <= Win.Screen().Right && b.Bottom <= Win.WorkArea().Bottom && Math.Abs(b.X - Win.Screen().X) <= 2;
                Rest();
                Over("App B");
                var card = Until(() => Floating("App B") is { } f && f.Current.BoundingRectangle is var r && r.Left >= 0 && r.Right <= Win.Screen().Right && r.Bottom <= Cell("App B")!.Value.Top, 3);
                Rest();
                Over("App A");
                Win.Click("right");
                var menu = Until(() => AboveDock("Cerrar la ventana"), 3);
                Shoot($"escala-{percent}");
                Win.Keys(0x1B);
                _detail = $"icono: {Cell("App A")?.Width} px (al 100 %: {normal}); tamaño: {size}; cabe y centrado: {fits}; tarjeta: {card}; menú: {menu}";
                return size && fits && card && menu && Until(() => Item("Abrir otra ventana") is null, 2);
            });
    }

    private static void MissingDisplay()
    {
        Stop();
        var c = Config();
        c["displays"]!["fantasma"] = new JsonObject { ["name"] = "Pantalla fantasma" };
        c["workspaces"]![0]!["panels"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "perdido", ["widget"] = "clock", ["monitor"] = "fantasma", ["x"] = 20, ["y"] = 20, ["width"] = 320, ["height"] = 168,
        });
        File.WriteAllText(ConfigFile, c.ToJsonString());
        Start(_ => { });
        Process.Start(_exe, ["--data", _data]); // opening it again shows the settings
        Check("Trae los paneles de una pantalla desconectada", () =>
        {
            if (!Until(() => Floating("Espacios") is not null, 10)) return false;
            ClickOn(Floating("Espacios")!);
            if (!Until(() => Floating("Traer a la principal") is not null, 5)) return false;
            ClickOn(Floating("Traer a la principal")!);
            return Until(() => Floating("Traer a la principal") is null, 5) && Until(() => Config()["workspaces"]!.AsArray()
                .SelectMany(w => w!["panels"]!.AsArray()).Any(x => (string)x!["id"]! == "perdido" && (string)x["monitor"]! != "fantasma"), 10);
        });
    }

    private static void Reminder()
    {
        Stop();
        var c = Config();
        c["workspaces"]![0]!["panels"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "aviso", ["widget"] = "reminders", ["x"] = 20, ["y"] = 20, ["width"] = 320, ["height"] = 220,
            ["settings"] = new JsonObject { ["items"] = new JsonArray(new JsonObject { ["text"] = "Probar el aviso", ["at"] = DateTime.UtcNow.AddSeconds(15).ToString("o"), ["notified"] = false }) },
        });
        File.WriteAllText(ConfigFile, c.ToJsonString());
        Start(_ => { });
        Check("El recordatorio avisa en Windows", () =>
        {
            var marked = Until(() => Config()["workspaces"]!.AsArray().SelectMany(w => w!["panels"]!.AsArray())
                .Any(p => (string)p!["id"]! == "aviso" && (bool)p["settings"]!["items"]![0]!["notified"]!), 40);
            // The panel has the same text, and hangs from Explorer's desktop: only an element of another process is the notification.
            bool Seen() => AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>()
                .SelectMany(w => w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Probar el aviso")).Cast<AutomationElement>())
                .Any(e => e.Current.ProcessId != _app!.Id);
            var popped = Until(Seen, 5);
            // With «Do not disturb», as Windows Server comes, it goes straight to the notification center.
            if (!popped) Win.Keys(0x5B, 0x4E);
            var shown = popped || Until(Seen, 8);
            if (!popped) { Shoot("centro-de-notificaciones"); Win.Keys(0x1B); }
            _detail = $"emergente: {popped}; en Windows: {shown}; queda marcado: {marked}";
            return shown && marked;
        });
    }

    private static void Accessibility()
    {
        Start(_ => { });
        Check("Contraste alto: sigue en pie y cambia en vivo", () => { Win.HighContrast(true); Thread.Sleep(4000); return Until(() => DockShown, 5) && !_app!.HasExited; });
        Win.HighContrast(false);
        Thread.Sleep(3000);
        Check("Y vuelve al quitar el contraste alto", () => Until(() => DockShown, 5) && !_app!.HasExited);
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) key.SetValue("EnableTransparency", 0);
        Start(_ => { });
        Check("Sin efectos de transparencia", () => DockShown);
    }

    // ── SackSpace under test ──────────────────────────────────

    private static string ConfigFile => Path.Combine(_data, "config.json");
    private static JsonNode Config() => JsonNode.Parse(File.ReadAllText(ConfigFile))!;
    private static List<string> Ids() => [.. Config()["dock"]!["items"]!.AsArray().Select(i => (string)i!["id"]!)];

    private static void Stop()
    {
        if (_app is null) return;
        if (!_app.HasExited) { _app.Kill(); _app.WaitForExit(); }
        _app = null;
        Thread.Sleep(500);
    }

    /// <summary>Starts it again with a fresh Dock: clock, App A, a separator, App B, the system meter and the search.</summary>
    private static void Start(Action<JsonObject> change, bool shown = true)
    {
        Stop();
        var c = Config();
        c["general"]!["language"] = "es";
        c["general"]!["checkUpdates"] = false;
        static JsonObject AppItem(string id, string name, string exe) => new() { ["id"] = id, ["kind"] = "app", ["name"] = name, ["target"] = App(exe) };
        var dock = new JsonObject
        {
            ["enabled"] = true,
            ["items"] = new JsonArray(
                new JsonObject { ["id"] = "w1", ["kind"] = "widget", ["zone"] = "left", ["widget"] = "clock" },
                AppItem("a", "App A", "AppA"), new JsonObject { ["id"] = "s", ["kind"] = "separator" }, AppItem("b", "App B", "AppB"),
                new JsonObject { ["id"] = "w2", ["kind"] = "widget", ["zone"] = "right", ["widget"] = "system" },
                new JsonObject { ["id"] = "f", ["kind"] = "search" }),
        };
        change(dock);
        c["dock"] = dock;
        File.WriteAllText(ConfigFile, c.ToJsonString());
        Win.Move(Win.Screen().X, 60);
        _app = Process.Start(_exe, ["--data", _data]);
        if (!Until(() => DockWindow() is not null || !shown && Win.Windows(_app.Id).Count > 0, 40)) throw new InvalidOperationException("El Dock no apareció.");
        Thread.Sleep(2500);
    }

    /// <summary>This exe under another name: for the Dock, another app.</summary>
    private static string App(string name)
    {
        var copy = Path.Combine(AppContext.BaseDirectory, name + ".exe");
        if (!File.Exists(copy)) File.Copy(Environment.ProcessPath!, copy);
        return copy;
    }

    private static void Open(string app, string title, int x, int y)
    {
        Process.Start(App(app), ["--ventana", title, x.ToString(), y.ToString()]);
        if (!Until(() => Win.Titled(title) is not null, 15)) throw new InvalidOperationException($"No se abrió {title}.");
    }

    private static Win.Window? DockWindow() => _app is null ? null : Win.Windows(_app.Id).FirstOrDefault(w => w.Title == "SackSpace Dock");
    private static bool DockShown => DockWindow() is not null;

    private static AutomationElement? CellElement(string name) => DockWindow() is not { } w ? null
        : AutomationElement.FromHandle(w.Handle).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
    /// <summary>What is seen there is the Dock, not something over it.</summary>
    private static bool OnTop(Win.Box cell) => AutomationElement.FromPoint(new(cell.X, cell.Y)).Current.ProcessId == _app!.Id && Win.At(cell.X, cell.Y) == DockWindow()?.Handle;

    private static Win.Box? Cell(string name) =>
        CellElement(name)?.Current.BoundingRectangle is { IsEmpty: false } r ? new((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom) : null;
    private static string Status(string name) => CellElement(name)?.Current.ItemStatus ?? "";

    /// <summary>SackSpace's small windows: names, cards, menus, popovers and notices (not the Dock nor the desktop).</summary>
    private static IEnumerable<Win.Window> Popups() =>
        Win.Windows(_app!.Id).Where(w => w.Title != "SackSpace Dock" && w.Box.Width < Win.Screen().Width * 0.9 && w.Box.Height > 12);

    private static List<AutomationElement> AllFloating(string name)
    {
        var found = new List<AutomationElement>();
        foreach (var w in Popups())
            try
            {
                found.AddRange(AutomationElement.FromHandle(w.Handle).FindAll(TreeScope.Subtree, new PropertyCondition(AutomationElement.NameProperty, name))
                    .Cast<AutomationElement>().Where(e => !e.Current.BoundingRectangle.IsEmpty));
            }
            catch (ElementNotAvailableException) { } // closed meanwhile
        return found;
    }

    /// <summary>A button anywhere in SackSpace, the desktop's notices included.</summary>
    private static AutomationElement? Button(string name) => Win.Windows(_app!.Id)
        .Select(w => AutomationElement.FromHandle(w.Handle).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.NameProperty, name), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))))
        .FirstOrDefault(e => e is not null && !e.Current.BoundingRectangle.IsEmpty);

    private static Win.Window? Wizard() => Process.GetProcesses().Where(p => p.ProcessName.StartsWith("SackSpace-Setup"))
        .SelectMany(p => Win.Windows(p.Id)).FirstOrDefault(w => w.Box.Width > 200 && w.Box.Height > 100);

    private static AutomationElement? Floating(string name) => AllFloating(name).FirstOrDefault();
    private static AutomationElement? Item(string name) => AllFloating(name).FirstOrDefault(e => e.Current.ControlType == ControlType.MenuItem);

    /// <summary>The foot of that menu item, where the menu overlaps the Dock, shows the menu.</summary>
    private static bool AboveDock(string item) =>
        Item(item)?.Current.BoundingRectangle is { } r && Win.At((int)(r.Left + r.Width / 2), (int)r.Bottom - 2) is var seen && seen != DockWindow()?.Handle && Popups().Any(w => w.Handle == seen);

    /// <summary>The clock's popover: a taller window than the label that also says «Reloj».</summary>
    private static Win.Window? Popover() => Popups().FirstOrDefault(w => w.Box.Height > 120
        && AutomationElement.FromHandle(w.Handle).FindFirst(TreeScope.Subtree, new PropertyCondition(AutomationElement.NameProperty, "Reloj")) is not null);

    private static AutomationElement? SearchBox() =>
        AutomationElement.FocusedElement is { } f && f.Current.ProcessId == _app!.Id && f.Current.ControlType == ControlType.Edit ? f : null;

    // ── Moves ─────────────────────────────────────────────────

    private static void Rest() { Win.Move(Win.Screen().X, 60); Thread.Sleep(500); }
    private static void Over(string cell) { var c = Cell(cell) ?? throw new InvalidOperationException($"«{cell}» no está en el Dock."); Win.Move(c.X, c.Y); }
    private static void ClickCell(string cell) { Over(cell); Thread.Sleep(100); Win.Click(); }
    private static void ClickOn(AutomationElement e) { var r = e.Current.BoundingRectangle; Win.Move((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2)); Thread.Sleep(100); Win.Click(); }
    private static void ClickOn(Win.Window w) { Win.Move(w.Box.X, w.Box.Y); Win.Click(); }

    private static void Drag(string cell, int x, int y)
    {
        Over(cell);
        Win.Down();
        Thread.Sleep(80);
        Win.Move(x, y, 25);
        Thread.Sleep(250);
        Win.Up();
    }

    private static bool Reveal()
    {
        if (!DockShown) Win.Move(Win.Screen().X, Win.WorkArea().Bottom - 3);
        var ok = Until(() => DockShown, 3);
        Thread.Sleep(350); // the slide
        return ok;
    }

    private static bool Leave() { Win.Move(Win.Screen().X, 60); return Until(() => !DockShown, 4); }

    private static bool Until(Func<bool> done, double seconds)
    {
        var time = Stopwatch.StartNew();
        while (true)
        {
            try { if (done()) return true; }
            catch (Exception ex) when (ex is ElementNotAvailableException or IOException or System.Text.Json.JsonException) { }
            if (time.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(60);
        }
    }

    private static void Check(string name, Func<bool> check)
    {
        _detail = null;
        var ok = false;
        try { ok = check(); }
        catch (Exception ex) { _detail = $"{ex.GetType().Name}: {ex.Message}"; }
        Shoot($"{++_shot:00}-{(ok ? "ok" : "FALLA")}-{string.Concat(name.Split(Path.GetInvalidFileNameChars()))}");
        if (!ok) _failed++;
        Report.Add($"| {name} | {(ok ? "✅" : "❌")} | {_detail} |");
    }

    private static void Shoot(string name)
    {
        var s = Win.Screen();
        using var b = new Bitmap(s.Width, s.Height);
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size);
        b.Save(Path.Combine(_out, name + ".png"), ImageFormat.Png);
    }
}
