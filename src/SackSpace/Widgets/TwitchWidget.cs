using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SackSpace.Core;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Widgets;

/// <summary>
/// The Twitch channel: live or not, viewers, followers (and the new ones), and the title
/// and category, which can be changed from here. Signs in with a code at twitch.tv/activate;
/// looks again once a minute while on screen.
/// </summary>
public sealed class TwitchWidget : DockPanel, IDisposable
{
    private static readonly SolidColorBrush LiveBrush = new(Color.FromRgb(0xE6, 0x67, 0x67));
    private readonly WidgetContext _c;
    private readonly StackPanel _body = new();
    private readonly CancellationTokenSource _cts = new();
    private TwitchChannel? _last;
    private bool _busy, _signingIn;

    // Built once and kept while the numbers above change, so a refresh never takes what is being typed.
    private readonly StackPanel _numbers = new();
    private StackPanel? _form;
    private TextBox _title = null!, _category = null!;
    // What Twitch had when each box was filled: a different text is the user's.
    private string _titleShown = "", _categoryShown = "";

    public TwitchWidget(WidgetContext c)
    {
        _c = c;
        var header = Ui.Header(Glyphs.Broadcast, "Twitch", Ui.IconButton(Glyphs.Refresh, Loc.T("Actualizar"), () => _ = RefreshAsync(), 28));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        c.Services.Clock.Minute += OnMinute;
        _ = RefreshAsync();
    }

    private TwitchApi Api => _c.Services.Twitch;

    private string ClientId
    {
        get
        {
            var own = _c.Settings.GetString("clientId", "").Trim();
            return own.Length > 0 ? own : Twitch.DefaultClientId;
        }
    }

    private void OnMinute(DateTime now)
    {
        if (!_signingIn) _ = RefreshAsync(); // the code must stay on screen until it is used
    }

    private async Task RefreshAsync()
    {
        if (_busy) return;
        if (!Api.SignedIn) { ShowSignIn(); return; }
        _busy = true;
        try
        {
            _last = await Api.ChannelAsync(_cts.Token);
            ShowChannel(_last);
        }
        catch (UnauthorizedAccessException) { ShowSignIn(); }
        catch (Exception ex) when (!_cts.IsCancellationRequested)
        {
            Log.Warn("Twitch no respondió", ex);
            if (_last is null) ShowMessage(Loc.T("Twitch no responde ahora. Se intenta de nuevo en un minuto."));
        }
        finally { _busy = false; }
    }

    private void ShowMessage(string text)
    {
        _body.Children.Clear();
        _body.Children.Add(Ui.Text(text, wrap: true));
    }

    private void ShowSignIn()
    {
        _body.Children.Clear();
        _body.Children.Add(Ui.Text(Loc.T("Conecta tu canal para ver si estás en directo, tus espectadores y seguidores, y cambiar el título y la categoría desde aquí."), wrap: true));
        if (ClientId.Length == 0)
        {
            var hint = Ui.Text(Loc.T("Falta el Client ID de una app de Twitch: créala en dev.twitch.tv/console (tipo «Público», URL http://localhost) y pégalo en las opciones de este panel."), wrap: true);
            hint.Margin = new Thickness(0, 8, 0, 0);
            _body.Children.Add(hint);
            return;
        }
        var connect = Ui.Pill(Loc.T("Conectar con Twitch"), () => _ = SignInAsync(), accent: true);
        connect.Margin = new Thickness(0, 12, 0, 0);
        connect.HorizontalAlignment = HorizontalAlignment.Left;
        _body.Children.Add(connect);
    }

    private async Task SignInAsync()
    {
        _signingIn = true;
        try
        {
            var code = await Api.StartSignInAsync(ClientId, _cts.Token);
            _body.Children.Clear();
            _body.Children.Add(Ui.Text(Loc.T("En twitch.tv/activate escribe este código:"), wrap: true));
            var big = new TextBlock { Text = code.UserCode, FontSize = 30, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 6) };
            big.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
            _body.Children.Add(big);
            var open = Ui.Pill(Loc.T("Abrir twitch.tv/activate"), () => Open(code.VerificationUri), accent: true);
            open.HorizontalAlignment = HorizontalAlignment.Left;
            _body.Children.Add(open);
            Open(code.VerificationUri);
            await Api.FinishSignInAsync(ClientId, code, _cts.Token);
            _c.Toast(Loc.T("Twitch conectado"));
            await RefreshAsync();
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Warn("No se pudo conectar con Twitch", ex);
            ShowSignIn();
            _c.Toast(Loc.T("No se pudo conectar con Twitch: {0}", ex.Message));
        }
        finally { _signingIn = false; }
    }

    private void ShowChannel(TwitchChannel ch)
    {
        if (_form is null || !_body.Children.Contains(_form))
        {
            _body.Children.Clear();
            _body.Children.Add(_numbers);
            _body.Children.Add(_form = BuildForm());
        }
        Fill(_title, ref _titleShown, ch.Title);
        Fill(_category, ref _categoryShown, ch.Category);

        _numbers.Children.Clear();
        var status = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (ch.Live) dot.Fill = LiveBrush; else dot.SetResourceReference(Shape.FillProperty, "TextTertiaryBrush");
        status.Children.Add(dot);
        var line = ch.Live
            ? Loc.T("En directo · {0}", ch.LiveSince is { } since ? (DateTimeOffset.UtcNow - since).ToString(@"h\:mm\:ss") : "")
            : Loc.T("Sin conexión");
        status.Children.Add(new TextBlock { Text = line, FontSize = 15, FontWeight = FontWeights.SemiBold });
        _numbers.Children.Add(status);

        var news = ch.NewFollowers(DateTimeOffset.UtcNow);
        var numbers = new List<string>();
        if (ch.Live) numbers.Add(Loc.T("{0} espectadores", ch.Viewers.ToString("N0", Loc.Culture)));
        numbers.Add(Loc.T("{0} seguidores", ch.Followers.ToString("N0", Loc.Culture)));
        if (news > 0) numbers.Add(ch.Live ? Loc.T("+{0} en este directo", news) : Loc.T("+{0} en 24 h", news));
        _numbers.Children.Add(Ui.Text(string.Join(" · ", numbers), wrap: true));
        if (ch.RecentFollowers.Count > 0)
            _numbers.Children.Add(Ui.Text(Loc.T("Últimos: {0}", string.Join(", ", ch.RecentFollowers.Take(4).Select(f => f.Name))), wrap: true));
    }

    private StackPanel BuildForm()
    {
        var form = new StackPanel();
        _titleShown = _categoryShown = "";
        _title = new TextBox { Style = Ui.Style("FieldTextBox"), MaxLength = 140, Margin = new Thickness(0, 12, 0, 6) };
        _category = new TextBox { Style = Ui.Style("FieldTextBox"), MaxLength = 80, Margin = new Thickness(0, 0, 0, 8) };
        form.Children.Add(Ui.WithPlaceholder(_title, Loc.T("Título del directo")));
        form.Children.Add(Ui.WithPlaceholder(_category, Loc.T("Categoría (p. ej. Fortnite)")));
        var save = Ui.Pill(Loc.T("Guardar en Twitch"), () => _ = SaveAsync(), accent: true);
        save.HorizontalAlignment = HorizontalAlignment.Left;
        var bottom = new DockPanel();
        var signOut = Ui.Pill(Loc.T("Desconectar"), () => { Api.SignOut(); ShowSignIn(); });
        DockPanel.SetDock(signOut, Dock.Right);
        bottom.Children.Add(signOut);
        bottom.Children.Add(save);
        form.Children.Add(bottom);
        return form;
    }

    /// <summary>Puts what Twitch has in the box, unless the user changed it.</summary>
    private static void Fill(TextBox box, ref string shown, string fresh)
    {
        if (box.Text != shown) return;
        shown = fresh;
        if (box.Text != fresh) box.Text = fresh;
    }

    private async Task SaveAsync()
    {
        string title = _title.Text, category = _category.Text;
        try
        {
            var picked = await Api.UpdateAsync(
                title.Trim() == _titleShown ? null : title.Trim(),
                category.Trim() == _categoryShown ? null : category.Trim(), _cts.Token);
            // Saved: no longer the user's draft, unless they kept typing meanwhile.
            if (_title.Text == title) _titleShown = title;
            if (_category.Text == category) _category.Text = _categoryShown = picked ?? category;
            _c.Toast(picked is null ? Loc.T("Guardado en Twitch") : Loc.T("Guardado en Twitch · categoría: {0}", picked));
            await RefreshAsync();
        }
        catch (Exception ex) when (!_cts.IsCancellationRequested)
        {
            Log.Warn("No se pudo cambiar el canal de Twitch", ex);
            _c.Toast(ex.Message);
        }
    }

    private static void Open(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    public void Dispose()
    {
        _c.Services.Clock.Minute -= OnMinute;
        _cts.Cancel();
    }
}
