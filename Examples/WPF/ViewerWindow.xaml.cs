using System.Windows;

namespace UnityStream.Example.Wpf;

public partial class ViewerWindow : Window
{
    private readonly string _url;
    private readonly MainWindow.DeviceInfo _device;

    public ViewerWindow(string serverUrl, MainWindow.DeviceInfo device)
    {
        InitializeComponent();
        _device = device;
        _url = $"{serverUrl.TrimEnd('/')}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}";
        DeviceNameText.Text = $"●  {device.Name}";
    }

    public async Task InitializeAsync()
    {
        try
        {
            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.Navigate(_url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "No se pudo iniciar WebView2",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e) => Browser.CoreWebView2?.Navigate(_url);
}
