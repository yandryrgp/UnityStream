using Microsoft.Web.WebView2.WinForms;

namespace UnityStream.WinForms;

public sealed class MultiStreamForm : Form
{
    private readonly string _baseUrl;
    private readonly IReadOnlyList<DeviceInfo> _devices;
    private readonly FlowLayoutPanel _tiles = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true,
        FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(12),
        BackColor = Color.FromArgb(10, 16, 26)
    };
    private readonly Label _summary = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Color.FromArgb(154, 170, 189)
    };

    public MultiStreamForm(string baseUrl, IReadOnlyList<DeviceInfo> devices)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _devices = devices;
        Text = $"UnityStream · Multistream ({devices.Count})";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1440, 900);
        MinimumSize = new Size(900, 600);
        BackColor = Color.FromArgb(10, 16, 26);
        Font = new Font("Segoe UI", 9F);

        var header = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = Color.FromArgb(20, 31, 45), Padding = new Padding(18, 10, 18, 8) };
        var title = new Label { Text = "MULTIVISOR  /  TRANSMISIONES EN DIRECTO", Dock = DockStyle.Top, Height = 25, ForeColor = Color.FromArgb(54, 194, 161), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        _summary.Text = $"{devices.Count} transmisiones seleccionadas · Pulsa «Ampliar» para abrir una vista grande sin cerrar esta cuadrícula.";
        header.Controls.Add(_summary);
        header.Controls.Add(title);

        Controls.Add(_tiles);
        Controls.Add(header);
        Shown += async (_, _) => await InitializeTilesAsync();
        FormClosed += (_, _) =>
        {
            foreach (var browser in FindBrowsers(_tiles))
                browser.Dispose();
        };
    }

    private static IEnumerable<WebView2> FindBrowsers(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is WebView2 browser) yield return browser;
            foreach (var nested in FindBrowsers(child)) yield return nested;
        }
    }

    private async Task InitializeTilesAsync()
    {
        var columns = _devices.Count <= 2 ? 1 : _devices.Count <= 4 ? 2 : 3;
        var tileWidth = Math.Max(360, (ClientSize.Width - 55) / columns);
        var rows = Math.Max(1, (int)Math.Ceiling(_devices.Count / (double)columns));
        var tileHeight = Math.Max(260, (ClientSize.Height - 130) / rows);
        var tasks = new List<Task>();

        foreach (var device in _devices)
        {
            var tile = CreateTile(device, tileWidth, tileHeight);
            _tiles.Controls.Add(tile);
            var browser = FindBrowsers(tile).First();
            tasks.Add(InitializeBrowserAsync(browser, device));
        }

        await Task.WhenAll(tasks);
        _summary.Text = $"Multivisor iniciado · {_devices.Count} reproductor(es) · Cada panel puede ampliarse por separado.";
    }

    private Panel CreateTile(DeviceInfo device, int width, int height)
    {
        var tile = new Panel
        {
            Width = width, Height = height, Margin = new Padding(7),
            BackColor = Color.FromArgb(20, 31, 45), BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(8)
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = tile.BackColor };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

        var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = tile.BackColor };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = new Label
        {
            Text = device.Name, Dock = DockStyle.Fill, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
        };
        var status = new Label
        {
            Text = device.Status.ToUpperInvariant(), AutoSize = true, ForeColor = Color.FromArgb(54, 194, 161),
            TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(8, 8, 8, 0)
        };
        var enlarge = new Button
        {
            Text = "⛶ Ampliar", AutoSize = true, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(35, 111, 151), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            FlatAppearance = { BorderSize = 0 }, Cursor = Cursors.Hand
        };
        enlarge.Click += (_, _) => OpenLargeViewer(device);
        heading.Controls.Add(title, 0, 0);
        heading.Controls.Add(status, 1, 0);
        heading.Controls.Add(enlarge, 2, 0);

        var browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(5, 9, 14) };
        var footer = new Label
        {
            Text = $"{device.IpAddress}  ·  {device.Id}", Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(154, 170, 189), TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(browser, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        tile.Controls.Add(layout);
        return tile;
    }

    private void OpenLargeViewer(DeviceInfo device)
    {
        var viewer = new ViewerForm(_baseUrl, device);
        viewer.Show(this);
    }

    private async Task InitializeBrowserAsync(WebView2 browser, DeviceInfo device)
    {
        try
        {
            await browser.EnsureCoreWebView2Async();
            browser.CoreWebView2.Navigate($"{_baseUrl}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo abrir {device.Name}: {ex.Message}", "UnityStream", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}