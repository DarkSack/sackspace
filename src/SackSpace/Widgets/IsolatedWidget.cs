using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SackSpace.Core.Plugins;
using SackSpace.Core.Widgets;
using SackSpace.Services;
using SackSpace.Shell;
using Loc = SackSpace.Core.Loc;

namespace SackSpace.Widgets;

/// <summary>A widget of an isolated plugin, registered like any other.</summary>
internal sealed class IsolatedWidgetFactory(IsolatedPlugin plugin, WidgetDescriptor descriptor) : IWidgetFactory
{
    public WidgetDescriptor Descriptor { get; } = descriptor;
    public FrameworkElement Create(WidgetContext context) => new IsolatedWidgetView(plugin, Descriptor, context);
}

/// <summary>
/// Draws what the plugin process sends (a ViewNode tree) with SackSpace's own controls and
/// sends back clicks, toggles and inputs. At most 10 redraws a second; the last view wins.
/// </summary>
internal sealed class IsolatedWidgetView : DockPanel, IDisposable, ISettingsListener
{
    private readonly IsolatedPlugin _plugin;
    private readonly WidgetDescriptor _descriptor;
    private readonly WidgetContext _context;
    private readonly ContentControl _body = new();
    private readonly DispatcherTimer _throttle;
    private ViewNode? _pending;

    public string Instance { get; } = Guid.NewGuid().ToString("N")[..12];

    public IsolatedWidgetView(IsolatedPlugin plugin, WidgetDescriptor descriptor, WidgetContext context)
    {
        _plugin = plugin;
        _descriptor = descriptor;
        _context = context;
        var header = Ui.Header(descriptor.Glyph, descriptor.Name);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(_body);
        _body.Content = Ui.Text(Loc.T("Cargando…"));
        _throttle = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
        _throttle.Tick += (_, _) =>
        {
            if (_pending is null) _throttle.Stop();
            else Apply();
        };
        context.VisibleChanged += SendVisible;
        plugin.Add(this);
    }

    private void SendVisible(bool visible) =>
        _plugin.Send("visible", new JsonObject { ["instance"] = Instance, ["visible"] = visible });

    /// <summary>New options go to the plugin; the panel is not created again.</summary>
    public void SettingsChanged() =>
        _plugin.Send("settingsChanged", new JsonObject { ["instance"] = Instance, ["settings"] = _context.Settings.DeepClone() });

    /// <summary>Asks the plugin for this panel's widget (again, after a restart).</summary>
    public void Attach() =>
        _plugin.Send("create", new JsonObject
        {
            ["instance"] = Instance,
            ["widget"] = _descriptor.Id,
            ["surface"] = "panel",
            ["settings"] = _context.Settings.DeepClone(),
            ["visible"] = _context.Visible,
            ["theme"] = IsolatedPlugin.ThemeTokens.DeepClone(),
        });

    public void ShowStopped() => _body.Content = Ui.Text(Loc.T("Se detuvo."), wrap: true);

    public void Render(ViewNode view)
    {
        _pending = view;
        if (_throttle.IsEnabled) return;
        Apply();
        _throttle.Start();
    }

    private void Apply()
    {
        var view = _pending!;
        _pending = null;
        _body.Content = Build(view, (target, kind, value) => _plugin.Send("event", new JsonObject
        {
            ["instance"] = Instance, ["target"] = target, ["kind"] = kind, ["value"] = value,
        }));
    }

    public void Save(JsonObject settings)
    {
        _context.Panel.Settings = settings;
        _context.Save();
    }

    public void Toast(string text) => _context.Toast(text);

    public void Dispose()
    {
        _throttle.Stop();
        _context.VisibleChanged -= SendVisible;
        _plugin.Remove(this);
    }

    /// <summary>The same building blocks as the built-in widgets (Ui.cs).</summary>
    internal static FrameworkElement Build(ViewNode n, Action<string, string, string?> raise)
    {
        switch (n.Type)
        {
            case "column" or "list":
                var column = new StackPanel();
                foreach (var c in n.Children ?? [])
                {
                    var e = Build(c, raise);
                    e.Margin = new Thickness(0, 0, 0, n.Type == "list" ? 8 : 4);
                    column.Children.Add(e);
                }
                return column;
            case "row":
                var row = new WrapPanel();
                foreach (var c in n.Children ?? [])
                {
                    var e = Build(c, raise);
                    e.Margin = new Thickness(0, 0, 8, 4);
                    e.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(e);
                }
                return row;
            case "text":
                var text = Ui.Text(n.Text ?? "", n.Style == "title" ? "Title" : "Caption", n.Style == "body" ? 14 : null, wrap: true);
                if (n.Style == "body") text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                return text;
            case "glyph":
                return Ui.Glyph(n.Glyph ?? "", 16, "AccentBrush");
            case "bar":
                return Ui.Bar(Math.Clamp(n.Value ?? 0, 0, 1));
            case "pill":
                return Ui.Pill(n.Text ?? "", () => raise(n.Id ?? "", "click", null), n.Accent == true, string.IsNullOrEmpty(n.Glyph) ? null : n.Glyph);
            case "toggle":
                var line = new DockPanel();
                var toggle = new CheckBox { Style = Ui.Style("ToggleSwitch"), IsChecked = n.Checked == true };
                toggle.Checked += (_, _) => raise(n.Id ?? "", "toggle", "true");
                toggle.Unchecked += (_, _) => raise(n.Id ?? "", "toggle", "false");
                SetDock(toggle, Dock.Right);
                line.Children.Add(toggle);
                line.Children.Add(new TextBlock { Text = n.Text ?? "", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                return line;
            case "input":
                var box = new TextBox { Text = n.Text ?? "", Style = Ui.Style("GlassTextBox"), MaxLength = 2000 };
                box.KeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    raise(n.Id ?? "", "input", box.Text);
                    e.Handled = true;
                };
                return box;
            case "image":
                try
                {
                    var picture = new BitmapImage();
                    picture.BeginInit();
                    picture.StreamSource = new System.IO.MemoryStream(Convert.FromBase64String(n.Image ?? ""));
                    picture.DecodePixelWidth = 512;
                    picture.CacheOption = BitmapCacheOption.OnLoad;
                    picture.EndInit();
                    picture.Freeze();
                    return new Image { Source = picture, Stretch = System.Windows.Media.Stretch.Uniform, MaxHeight = 240, HorizontalAlignment = HorizontalAlignment.Left };
                }
                catch (Exception ex) when (ex is FormatException or NotSupportedException or System.IO.IOException or InvalidOperationException)
                {
                    return Ui.Text(Loc.T("Imagen no válida."));
                }
            default:
                return new Border { Height = 8 };
        }
    }
}
