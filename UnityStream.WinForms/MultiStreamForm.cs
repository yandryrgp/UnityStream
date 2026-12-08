using Microsoft.Web.WebView2.WinForms;

namespace UnityStream.WinForms;

public sealed class MultiStreamForm : Form
{
    private readonly string _baseUrl;
    private readonly IReadOnlyList<DeviceInfo> _devices;
    private readonly FlowLayoutPanel _tiles = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true,
        FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(10),
        BackColor = Color.FromArgb(12, 18, 26)
    };
    private readonly Label _summary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White };

    public MultiStreamForm(string baseUrl, IReadOnlyList<DeviceInfo> devices)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _devices = devices;
        Text = $"UnityStream · Multistream ({devices.Count})";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1440, 900);
        MinimumSize = new Size(900, 600);
        BackColor = Color.FromArgb(12, 18, 26);

        var header = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.FromArgb(24, 34, 47), Padding = new Padding(12, 0, 12, 0) };
        _summary.Text = $"MULTISTREAM  /  {devices.Count} transmisiones";
        header.Controls.Add(_summary);
        Controls.Add(_tiles);
        Controls.Add(header);

        Shown += async (_, _) => await InitializeTilesAsync();
        FormClosed += (_, _) =>
        {
            foreach (Control control in _tiles.Controls)
                if (control is Panel panel)
                    foreach (Control child in panel.Controls)
                        if (child is WebView2 browser) browser.Dispose();
        };
    }

    private async Task InitializeTilesAsync()
    {
        var columns = _devices.Count <= 2 ? 1 : _devices.Count <= 4 ? 2 : 3;
        var tileWidth = Math.Max(360, (ClientSize.Width - 50) / columns);
        var tileHeight = Math.Max(260, (ClientSize.Height - 100) / Math.Max(1, (int)Math.Ceiling(_devices.Count / (double)columns)));

        var tasks = new List<Task>();
        foreach (var device in _devices)
        {
            var tile = CreateTile(device, tileWidth, tileHeight);
            _tiles.Controls.Add(tile);
            var browser = tile.Controls.OfType<WebView2>().First();
            tasks.Add(InitializeBrowserAsync(browser, device));
        }

        await Task.WhenAll(tasks);
        _summary.Text = $"MULTISTREAM ACTIVO  /  {_devices.Count} reproductores";
    }

    private Panel CreateTile(DeviceInfo device, int width, int height)
    {
        var tile = new Panel
        {
            Width = width, Height = height, Margin = new Padding(6),
            BackColor = Color.FromArgb(24, 34, 47), BorderStyle = BorderStyle.FixedSingle
        };
        var title = new Label
        {
            Text = $"{device.Name}   ·   {device.Status}",
            Dock = DockStyle.Top, Height = 30, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            Padding = new Padding(8, 6, 4, 0), AutoEllipsis = true
        };
        var browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(5, 9, 14) };
        var footer = new Label
        {
            Text = $"{device.IpAddress}  |  {device.Id}",
            Dock = DockStyle.Bottom, Height = 24, ForeColor = Color.FromArgb(160, 177, 195),
            Padding = new Padding(8, 4, 4, 0), AutoEllipsis = true
        };
        tile.Controls.Add(browser);
        tile.Controls.Add(footer);
        tile.Controls.Add(title);
        return tile;
    }

    private async Task InitializeBrowserAsync(WebView2 browser, DeviceInfo device)
    {
        try
        {
            await browser.EnsureCoreWebView2Async();
            var url = $"{_baseUrl}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}";
            browser.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo abrir {device.Name}: {ex.Message}", "UnityStream", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
