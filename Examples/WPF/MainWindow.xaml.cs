using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;

namespace UnityStream.Example.Wpf;

public partial class MainWindow : Window
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private string _serverUrl = "http://localhost:5080";

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => _http.Dispose();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        var candidate = ServerUrlBox.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            StatusText.Text = "Introduce una URL HTTP/HTTPS válida.";
            return;
        }

        _serverUrl = candidate;
        try
        {
            var devices = await _http.GetFromJsonAsync<List<DeviceInfo>>($"{_serverUrl}/api/devices");
            DevicesGrid.ItemsSource = devices ?? [];
            StatusText.Text = $"Conectado · {devices?.Count ?? 0} dispositivo(s)";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"No se pudo conectar: {ex.Message}";
        }
    }

    private async void View_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not DeviceInfo device)
            return;

        var window = new ViewerWindow(_serverUrl, device) { Owner = this };
        window.Show();
        await window.InitializeAsync();
    }

    public sealed class DeviceInfo
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string ApplicationVersion { get; set; } = "";
        public string IpAddress { get; set; } = "";
        public string Status { get; set; } = "Offline";
    }
}
