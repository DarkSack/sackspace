using Loc = SackSpace.Core.Loc;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using SackSpace.Core.Hotkeys;
using SackSpace.Core.Model;
using SackSpace.Core.Profiles;
using SackSpace.Core.Storage;
using SackSpace.Core.Themes;
using SackSpace.Interop;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Settings;

public sealed partial class SettingsWindow
{
    private void Hotkeys()
    {
        Heading(Loc.T("Atajos de teclado"), Loc.T("Funcionan en todo Windows. Pulsa un atajo para cambiarlo: Supr lo quita y Esc cancela."));
        foreach (var action in HotkeyActions.Defaults.Keys)
        {
            var label = HotkeyActions.Label(action);
            if (action.StartsWith("workspace", StringComparison.Ordinal)
                && int.TryParse(action["workspace".Length..], out var n))
                label = Loc.T("Espacio {0} en la pantalla del puntero", n);
            var failed = _s.FailedHotkeys.Contains(action);
            var current = Config.Hotkeys.GetValueOrDefault(action) ?? "";
            var button = Ui.Pill(current.Length == 0 ? Loc.T("Sin atajo") : current, () => { });
            button.MinWidth = 150;
            button.Click += (_, _) => BeginCapture(action, button);
            var card = Card(label, failed ? Loc.T("Otra app ya usa este atajo; elige otro.") : null, button);
            if (failed && ((Grid)((StackPanel)card.Child).Children[0]).Children[0] is StackPanel texts && texts.Children.Count > 1)
                ((TextBlock)texts.Children[1]).Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A));
        }
        var reset = Ui.Pill(Loc.T("Restablecer los atajos"), () =>
        {
            Config.Hotkeys = new Dictionary<string, string>(HotkeyActions.Defaults);
            Notify(ChangeKind.Hotkeys);
            Refresh();
        }, glyph: Glyphs.Undo);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 10, 0, 0);
        _page.Children.Add(reset);
    }

    private void BeginCapture(string action, Button button)
    {
        EndCapture();
        // Otherwise pressing the current shortcut would run it instead of being recorded.
        _s.Hotkeys?.UnregisterAll();
        button.Content = Loc.T("Pulsa el atajo…");
        button.Style = Ui.Style("AccentPillButton");
        _capture = (_, e) =>
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            if (key == Key.Escape) { EndCapture(); Refresh(); return; }
            if (key is Key.Delete or Key.Back)
            {
                Config.Hotkeys[action] = "";
            }
            else
            {
                var mods = HotkeyModifiers.None;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Ctrl;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
                if (!HotkeyGesture.TryParse(new HotkeyGesture(mods, key.ToString()).ToString(), out var gesture))
                {
                    button.Content = Loc.T("Usa Ctrl, Alt o Win con otra tecla");
                    return;
                }
                // One shortcut, one action: take it from whoever had it.
                foreach (var other in Config.Hotkeys.Where(kv => kv.Value == gesture.ToString() && kv.Key != action).Select(kv => kv.Key).ToList())
                    Config.Hotkeys[other] = "";
                Config.Hotkeys[action] = gesture.ToString();
            }
            EndCapture();
            Refresh();
        };
        PreviewKeyDown += _capture;
    }

    private void EndCapture()
    {
        if (_capture is null) return;
        PreviewKeyDown -= _capture;
        _capture = null;
        Notify(ChangeKind.Hotkeys); // registers the shortcuts again
    }
}
