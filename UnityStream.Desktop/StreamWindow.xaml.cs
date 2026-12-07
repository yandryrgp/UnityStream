using System.Windows;

namespace UnityStream.Desktop;

public partial class StreamWindow : Window
{
    private readonly string _serverBaseUrl;
    private readonly MainWindow.DeviceRow _device;
    private bool _initialized;

    public StreamWindow(string serverBaseUrl, MainWindow.DeviceRow device)
    {
        InitializeComponent();
        _serverBaseUrl = serverBaseUrl.TrimEnd('/');
        _device = device;
        Title = $"UnityStream | {_device.Name}";
    }

    public async Task InitializeViewerAsync()
    {
        if (_initialized)
            return;

        try
        {
            await StreamBrowser.EnsureCoreWebView2Async();
            var deviceId = Uri.EscapeDataString(_device.Id.ToString());
            StreamBrowser.CoreWebView2.Navigate(
                $"{_serverBaseUrl}/viewer/?deviceId={deviceId}");
            _initialized = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo inicializar el reproductor WebView2.\n\n{ex.Message}",
                "UnityStream",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }
}
