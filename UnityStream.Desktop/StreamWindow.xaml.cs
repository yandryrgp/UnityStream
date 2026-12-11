// Ventana individual de transmisión: conecta el visor de escritorio con un dispositivo remoto.
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace UnityStream.Desktop;

public partial class StreamWindow : Window
{
    private readonly string _serverBaseUrl;
    private readonly MainWindow.DeviceRow _device;
    private string _viewerUrl = string.Empty;
    private bool _initialized;
    private bool _isFullscreen;
    private WindowStyle _previousStyle;
    private WindowState _previousState;
    private ResizeMode _previousResizeMode;

    public StreamWindow(string serverBaseUrl, MainWindow.DeviceRow device)
    {
        InitializeComponent();
        _serverBaseUrl = serverBaseUrl.TrimEnd('/');
        _device = device;
        Title = $"UnityStream | {_device.Name}";
        DeviceNameText.Text = _device.Name;
        DeviceInfoText.Text = $"ID: {_device.Id} · {_device.IpAddress}";
        _viewerUrl = $"{_serverBaseUrl}/viewer/?deviceId={Uri.EscapeDataString(_device.Id.ToString())}";
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F11) { FullscreenButton_Click(this, new RoutedEventArgs()); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.Escape && _isFullscreen) { FullscreenButton_Click(this, new RoutedEventArgs()); e.Handled = true; }
        };
    }

    public async Task InitializeViewerAsync()
    {
        if (_initialized) return;
        try
        {
            await StreamBrowser.EnsureCoreWebView2Async();
            StreamBrowser.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(message)) return;
                Dispatcher.Invoke(() =>
                {
                    DeviceInfoText.Text = message;
                    var error = message.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("desconect", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("failed", StringComparison.OrdinalIgnoreCase);
                    SetStatus(message.ToUpperInvariant(), error);
                });
            };
            StreamBrowser.CoreWebView2.Navigate(_viewerUrl);
            _initialized = true;
            SetStatus("CARGANDO VISOR", false);
        }
        catch (Exception ex)
        {
            SetStatus($"ERROR AL INICIAR WEBVIEW2: {ex.Message}", true);
            DeviceInfoText.Text = "No se pudo inicializar el reproductor integrado.";
        }
    }

    private async void ReconnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_initialized) { await InitializeViewerAsync(); return; }
        SetStatus("REINICIANDO CONEXIÓN…", false);
        StreamBrowser.CoreWebView2.Navigate(_viewerUrl);
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isFullscreen)
        {
            _previousStyle = WindowStyle; _previousState = WindowState; _previousResizeMode = ResizeMode;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized;
            FullscreenButton.Content = "⛶  Salir de pantalla completa"; _isFullscreen = true;
        }
        else
        {
            WindowState = WindowState.Normal; WindowStyle = _previousStyle; ResizeMode = _previousResizeMode;
            WindowState = _previousState; FullscreenButton.Content = "⛶  Pantalla completa"; _isFullscreen = false;
        }
    }

    private void SetStatus(string message, bool error)
    {
        ViewerStatusText.Text = $"● {message}";
        ViewerStatusText.Foreground = error
            ? new SolidColorBrush(Color.FromRgb(240, 180, 90))
            : new SolidColorBrush(Color.FromRgb(54, 194, 161));
    }
}