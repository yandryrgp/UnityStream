// Ventana de visualización múltiple: administra las transmisiones abiertas en paralelo.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Wpf;

namespace UnityStream.Desktop;

public partial class MultiStreamWindow : Window
{
    private readonly string _serverBaseUrl;
    private readonly IReadOnlyList<MainWindow.DeviceRow> _devices;
    private readonly List<StreamTile> _tiles = [];

    public MultiStreamWindow(string serverBaseUrl, IReadOnlyList<MainWindow.DeviceRow> devices)
    {
        InitializeComponent();
        _serverBaseUrl = serverBaseUrl.TrimEnd('/');
        _devices = devices ?? throw new ArgumentNullException(nameof(devices));

        TilesPanel.Columns = _devices.Count <= 2 ? 2 : _devices.Count <= 4 ? 2 : 3;
        HeaderText.Text = $"Multistream · {_devices.Count} transmisiones";

        foreach (var device in _devices)
        {
            var tile = CreateTile(device);
            _tiles.Add(tile);
            TilesPanel.Children.Add(tile.Container);
        }

        SummaryText.Text = $"{_tiles.Count} reproductor(es) preparados";
        Closed += (_, _) =>
        {
            foreach (var tile in _tiles)
                tile.Browser.Dispose();
        };
    }

    public async Task InitializeViewersAsync()
    {
        await Task.WhenAll(_tiles.Select(InitializeTileAsync));
        SummaryText.Text = $"Vista multistream activa · {_tiles.Count} dispositivo(s)";
    }

    private StreamTile CreateTile(MainWindow.DeviceRow device)
    {
        var container = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(20, 31, 45)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(38, 53, 72)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Margin = new Thickness(7), Padding = new Thickness(10), MinHeight = 300, Height = 390
        };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new Grid { Margin = new Thickness(3, 2, 3, 9) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = new TextBlock
        {
            Text = device.Name, Foreground = Brushes.White, FontSize = 14,
            FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        var status = new TextBlock
        {
            Text = "● INICIANDO", Foreground = new SolidColorBrush(Color.FromRgb(240, 180, 90)),
            FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 10, 0)
        };
        var enlarge = new Button { Content = "⛶  Ampliar", Padding = new Thickness(10, 5, 10, 5), FontSize = 11 };
        enlarge.Click += (_, _) => OpenLargeViewer(device);
        Grid.SetColumn(name, 0); Grid.SetColumn(status, 1); Grid.SetColumn(enlarge, 2);
        heading.Children.Add(name); heading.Children.Add(status); heading.Children.Add(enlarge);
        Grid.SetRow(heading, 0); layout.Children.Add(heading);

        var browser = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(5, 9, 14) };
        Grid.SetRow(browser, 1); layout.Children.Add(browser);

        var info = new TextBlock
        {
            Text = $"{device.IpAddress} · {device.Status}", Foreground = new SolidColorBrush(Color.FromRgb(154, 170, 189)),
            FontSize = 10, Margin = new Thickness(4, 8, 4, 2), TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetRow(info, 2); layout.Children.Add(info);
        container.Child = layout;

        var viewerUrl = $"{_serverBaseUrl}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}";
        return new StreamTile(device, container, browser, status, info, viewerUrl);
    }

    private void OpenLargeViewer(MainWindow.DeviceRow device)
    {
        var window = new StreamWindow(_serverBaseUrl, device) { Owner = this };
        window.Show();
        _ = window.InitializeViewerAsync();
    }

    private async Task InitializeTileAsync(StreamTile tile)
    {
        try
        {
            await tile.Browser.EnsureCoreWebView2Async();
            tile.Browser.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(message)) return;
                Dispatcher.Invoke(() =>
                {
                    tile.Status.Text = "● " + message.ToUpperInvariant();
                    var failed = message.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("desconect", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("failed", StringComparison.OrdinalIgnoreCase);
                    tile.Status.Foreground = failed
                        ? new SolidColorBrush(Color.FromRgb(240, 180, 90))
                        : new SolidColorBrush(Color.FromRgb(54, 194, 161));
                    tile.Info.Text = message;
                });
            };
            tile.Browser.CoreWebView2.Navigate(tile.ViewerUrl);
            tile.Status.Text = "● CONECTANDO";
        }
        catch (Exception ex)
        {
            tile.Status.Text = "● ERROR WEBVIEW2";
            tile.Status.Foreground = new SolidColorBrush(Color.FromRgb(240, 180, 90));
            tile.Info.Text = ex.Message;
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private sealed record StreamTile(
        MainWindow.DeviceRow Device, Border Container, WebView2 Browser,
        TextBlock Status, TextBlock Info, string ViewerUrl);
}