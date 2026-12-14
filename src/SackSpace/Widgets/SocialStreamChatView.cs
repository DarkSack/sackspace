using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using SackSpace.Core;
using SackSpace.Core.Model;
using SackSpace.Core.Widgets;
using SackSpace.Services;
using SackSpace.Shell;

namespace SackSpace.Widgets;

/// <summary>Text-only captured chat; shared connection and history survive workspace changes.</summary>
public sealed class SocialStreamChatView : DockPanel, IDisposable
{
    private readonly SocialStreamClient _client;
    private readonly TextBlock _status = Ui.Text("", wrap: true);
    private readonly StackPanel _messages = new();
    private readonly ScrollViewer _scroll;
    private readonly Button _open;
    private readonly Queue<string> _keys = new();
    private bool _disposed;
    private double? _readingOffset;

    public SocialStreamChatView(SocialStreamClient client)
    {
        _client = client;
        var header = new StackPanel { Margin = new Thickness(0, 10, 0, 6) };
        header.Children.Add(Ui.Header(Glyphs.Note, Loc.T("Chat multistream")));
        header.Children.Add(_status);
        _open = Ui.Pill(Loc.T("Abrir Social Stream Ninja"), Open);
        _open.HorizontalAlignment = HorizontalAlignment.Left;
        _open.Margin = new Thickness(0, 6, 0, 0);
        header.Children.Add(_open);
        SetDock(header, Dock.Top);
        Children.Add(header);
        _scroll = new ScrollViewer { Content = _messages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        AutomationProperties.SetName(_scroll, Loc.T("Chat multistream de solo lectura"));
        Children.Add(_scroll);
        _client.MessageReceived += OnMessage;
        _client.ConnectionChanged += OnConnection;
        foreach (var message in _client.Recent) Add(message);
        Status();
    }

    private void OnMessage(SocialChatMessage message) => Post(() => Add(message));
    private void OnConnection() => Post(Status);
    private void Post(Action action)
    {
        if (_disposed || Dispatcher.HasShutdownStarted) return;
        Dispatcher.InvokeAsync(() => { if (!_disposed) action(); });
    }

    private void Status()
    {
        _status.Text = Loc.T(_client.Connected
            ? (_keys.Count == 0 ? "Conectado · esperando mensajes…" : "Solo lectura · últimos 100 mensajes")
            : "Abre Social Stream Ninja y activa File › Local AI / Automation › Enable Local Control API.");
        _open.Visibility = _client.Connected ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Add(SocialChatMessage message)
    {
        if (_keys.Contains(message.Key)) return;
        var follow = _readingOffset is null && _scroll.ScrollableHeight - _scroll.VerticalOffset < 24;
        var row = new StackPanel { Margin = new Thickness(0, 0, 6, 10) };
        var name = Ui.Text(string.Join(" · ", new[] { message.Platform, message.Author, message.At.ToLocalTime().ToString("HH:mm", Ui.Culture) }.Where(s => s.Length > 0)), wrap: true);
        name.FontWeight = FontWeights.SemiBold;
        name.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        row.Children.Add(name);
        var text = Ui.Text(message.Text, size: 14, wrap: true);
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        row.Children.Add(text);
        _messages.Children.Add(row);
        _keys.Enqueue(message.Key);
        while (_keys.Count > SocialChat.HistoryLimit)
        {
            if (!follow)
                _readingOffset = Math.Max(0, (_readingOffset ?? _scroll.VerticalOffset) - ((FrameworkElement)_messages.Children[0]).DesiredSize.Height);
            _keys.Dequeue();
            _messages.Children.RemoveAt(0);
        }
        Status();
        if (follow) Dispatcher.InvokeAsync(() => { if (!_disposed) _scroll.ScrollToEnd(); }, System.Windows.Threading.DispatcherPriority.Loaded);
        else if (_readingOffset is not null) Dispatcher.InvokeAsync(() =>
        {
            if (!_disposed && _readingOffset is { } offset) _scroll.ScrollToVerticalOffset(offset);
            _readingOffset = null;
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Open()
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SocialStream", "socialstream.exe");
        if (!File.Exists(exe)) { _status.Text = Loc.T("Instala Social Stream Ninja para ver el chat."); return; }
        try
        {
            Process.Start(new ProcessStartInfo(exe, "--ssapp-control-api --ssapp-control-port=17777")
                { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
        }
        catch (Exception e) { Log.Warn("Social Stream Ninja", e); _status.Text = Loc.T("No se pudo abrir Social Stream Ninja."); }
    }

    public void Dispose()
    {
        _disposed = true;
        _client.MessageReceived -= OnMessage;
        _client.ConnectionChanged -= OnConnection;
    }
}
