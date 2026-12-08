using System.Net.Http.Json;
using Microsoft.Web.WebView2.WinForms;

namespace UnityStream.Example.WinForms;

public sealed class MainForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly TextBox _serverUrl = new() { Text = "http://localhost:5080", Dock = DockStyle.Fill };
    private readonly Button _connect = new() { Text = "Conectar", AutoSize = true };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false };
    private readonly Label _status = new() { Text = "Desconectado", AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private string _baseUrl = "http://localhost:5080";

    public MainForm()
    {
        Text = "UnityStream · Ejemplo Windows Forms";
        Width = 1000;
        Height = 620;
        MinimumSize = new Size(760, 450);
        BackColor = Color.FromArgb(16, 21, 29);
        ForeColor = Color.White;

        var header = new Label { Text = "UNITYSTREAM  |  Ejemplo de integración Windows Forms", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.White, Padding = new Padding(12) };
        var connectPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
        connectPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        connectPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        connectPanel.Controls.Add(_serverUrl, 0, 0);
        connectPanel.Controls.Add(_connect, 1, 0);

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nombre", DataPropertyName = nameof(DeviceInfo.Name), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Estado", DataPropertyName = nameof(DeviceInfo.Status), Width = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "IP", DataPropertyName = nameof(DeviceInfo.IpAddress), Width = 140 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Versión", DataPropertyName = nameof(DeviceInfo.ApplicationVersion), Width = 100 });
        var viewColumn = new DataGridViewButtonColumn { HeaderText = "Acción", Text = "Ver vídeo", UseColumnTextForButtonValue = true, Width = 100 };
        _grid.Columns.Add(viewColumn);
        _grid.CellContentClick += Grid_CellContentClick;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(connectPanel, 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(_status, 0, 3);
        Controls.Add(layout);

        _connect.Click += async (_, _) => await ConnectAsync();
        FormClosed += (_, _) => _http.Dispose();
    }

    private async Task ConnectAsync()
    {
        var candidate = _serverUrl.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _status.Text = "Introduce una URL HTTP/HTTPS válida.";
            return;
        }

        _baseUrl = candidate;
        _connect.Enabled = false;
        try
        {
            var devices = await _http.GetFromJsonAsync<List<DeviceInfo>>($"{_baseUrl}/api/devices");
            _grid.DataSource = devices ?? [];
            _status.Text = $"Conectado · {devices?.Count ?? 0} dispositivo(s)";
        }
        catch (Exception ex)
        {
            _status.Text = $"No se pudo conectar: {ex.Message}";
        }
        finally
        {
            _connect.Enabled = true;
        }
    }

    private async void Grid_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 4 || _grid.Rows[e.RowIndex].DataBoundItem is not DeviceInfo device)
            return;

        using var viewer = new ViewerForm($"{_baseUrl}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}", device.Name);
        viewer.ShowDialog(this);
        await Task.CompletedTask;
    }

    private sealed class DeviceInfo
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string ApplicationVersion { get; set; } = "";
        public string IpAddress { get; set; } = "";
        public string Status { get; set; } = "Offline";
    }

    private sealed class ViewerForm : Form
    {
        private readonly string _url;
        private readonly WebView2 _browser = new() { Dock = DockStyle.Fill };

        public ViewerForm(string url, string deviceName)
        {
            _url = url;
            Text = $"UnityStream · {deviceName}";
            Width = 1120;
            Height = 720;
            var reconnect = new Button { Text = "Reconectar", Dock = DockStyle.Top, Height = 38 };
            reconnect.Click += (_, _) => _browser.CoreWebView2?.Navigate(_url);
            Controls.Add(_browser);
            Controls.Add(reconnect);
            Shown += async (_, _) =>
            {
                try
                {
                    await _browser.EnsureCoreWebView2Async();
                    _browser.CoreWebView2.Navigate(_url);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "No se pudo iniciar WebView2", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
        }
    }
}
