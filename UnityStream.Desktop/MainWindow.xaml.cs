// Ventana principal de escritorio: administra dispositivos y coordina la navegación de la aplicación.
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace UnityStream.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly ObservableCollection<DeviceRow> _devices = [];
    private readonly DispatcherTimer _refreshTimer;
    private string _serverBaseUrl = "http://localhost:5080";
    private bool _isRefreshing;

    public MainWindow()
    {
        InitializeComponent();
        DevicesGrid.ItemsSource = _devices;

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _refreshTimer.Tick += async (_, _) => await LoadDevicesAsync();
        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            _httpClient.Dispose();
        };
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        var candidate = ServerUrlTextBox.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            SetConnectionState(false, "URL INVÁLIDA");
            MessageBox.Show("Introduce una dirección HTTP o HTTPS válida.",
                "UnityStream", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _serverBaseUrl = candidate;
        await LoadDevicesAsync();

        if (ConnectionStatusText.Text.StartsWith("● CONECTADO", StringComparison.Ordinal))
        {
            _refreshTimer.Start();
            ConnectButton.Content = "Reconectado";
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadDevicesAsync();
    }

    private async void ViewStreamButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DeviceRow device })
            return;

        var streamWindow = new StreamWindow(_serverBaseUrl, device)
        {
            Owner = this
        };

        streamWindow.Show();
        await streamWindow.InitializeViewerAsync();
    }

    private async void ViewSelectedStreamsButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedDevices = DevicesGrid.SelectedItems
            .OfType<DeviceRow>()
            .DistinctBy(device => device.Id)
            .ToList();

        if (selectedDevices.Count == 0)
        {
            MessageBox.Show("Selecciona al menos un dispositivo. Usa Ctrl o Shift para seleccionar varios.",
                "UnityStream", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var multiWindow = new MultiStreamWindow(_serverBaseUrl, selectedDevices)
        {
            Owner = this
        };

        multiWindow.Show();
        await multiWindow.InitializeViewersAsync();
    }

    private async Task LoadDevicesAsync()
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            var response = await _httpClient.GetFromJsonAsync<List<DeviceRow>>(
                $"{_serverBaseUrl}/api/devices/");

            response ??= [];
            _devices.Clear();
            foreach (var device in response)
                _devices.Add(device);

            var online = _devices.Count(device =>
                string.Equals(device.Status, "Online", StringComparison.OrdinalIgnoreCase));

            TotalDevicesText.Text = _devices.Count.ToString();
            OnlineDevicesText.Text = online.ToString();
            OfflineDevicesText.Text = (_devices.Count - online).ToString();
            LastUpdateText.Text = $"Última actualización: {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
            SetConnectionState(true, "CONECTADO");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException or JsonException)
        {
            SetConnectionState(false, "SIN CONEXIÓN");
            LastUpdateText.Text = $"No se pudo consultar el servidor: {ex.Message}";
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void SetConnectionState(bool connected, string message)
    {
        ConnectionStatusText.Text = connected ? $"● {message}" : $"● {message}";
        ConnectionStatusText.Foreground = connected
            ? new SolidColorBrush(Color.FromRgb(54, 194, 161))
            : new SolidColorBrush(Color.FromRgb(240, 180, 90));
    }

    public sealed class DeviceRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ApplicationVersion { get; set; } = string.Empty;
        public string IpAddress { get; set; } = string.Empty;
        public string Status { get; set; } = "Offline";
        public DateTimeOffset RegisteredAt { get; set; }
        public DateTimeOffset LastSeenUtc { get; set; }
    }
}
