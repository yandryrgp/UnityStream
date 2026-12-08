using System.Net.Http.Json;

namespace UnityStream.WinForms;

public sealed class MainForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private readonly TextBox _serverUrl = new() { Text = "http://localhost:5080", Dock = DockStyle.Fill };
    private readonly Button _connectButton = new() { Text = "Conectar", AutoSize = true };
    private readonly Button _refreshButton = new() { Text = "Actualizar", AutoSize = true };
    private readonly Button _viewSelectedButton = new() { Text = "Ver seleccionadas", AutoSize = true };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = true, BackgroundColor = Color.FromArgb(21, 29, 40),
        BorderStyle = BorderStyle.None, RowHeadersVisible = false,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
    };
    private readonly Label _connectionStatus = new() { AutoSize = true, Text = "● Desconectado" };
    private readonly Label _summary = new() { AutoSize = true, Text = "0 dispositivos" };
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 5000 };
    private string _baseUrl = "http://localhost:5080";
    private bool _refreshing;

    public MainForm()
    {
        Text = "UnityStream · WinForms";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 560);
        Size = new Size(1180, 720);
        BackColor = Color.FromArgb(15, 21, 30);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9F);

        BuildGrid();
        BuildLayout();

        _connectButton.Click += async (_, _) => await ConnectAsync();
        _refreshButton.Click += async (_, _) => await LoadDevicesAsync();
        _viewSelectedButton.Click += (_, _) => OpenSelectedStreams();
        _refreshTimer.Tick += async (_, _) => await LoadDevicesAsync();
        FormClosed += (_, _) =>
        {
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            _http.Dispose();
        };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
            Padding = new Padding(18), BackColor = BackColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

        var title = new Label
        {
            Text = "UNITYSTREAM  /  MONITOR DE TRANSMISIONES",
            Dock = DockStyle.Fill, Font = new Font("Segoe UI Semibold", 17F, FontStyle.Bold),
            ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft
        };

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1,
            BackColor = Color.FromArgb(24, 34, 47), Padding = new Padding(8)
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        StyleButton(_connectButton);
        StyleButton(_refreshButton);
        StyleButton(_viewSelectedButton);
        toolbar.Controls.Add(_serverUrl, 0, 0);
        toolbar.Controls.Add(_connectButton, 1, 0);
        toolbar.Controls.Add(_refreshButton, 2, 0);
        toolbar.Controls.Add(_viewSelectedButton, 3, 0);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
        _connectionStatus.ForeColor = Color.FromArgb(240, 180, 90);
        _connectionStatus.Margin = new Padding(2, 8, 24, 0);
        _summary.ForeColor = Color.FromArgb(170, 187, 205);
        _summary.Margin = new Padding(2, 8, 0, 0);
        footer.Controls.Add(_connectionStatus);
        footer.Controls.Add(_summary);

        root.Controls.Add(title, 0, 0);
        root.Controls.Add(toolbar, 0, 1);
        root.Controls.Add(_grid, 0, 2);
        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);
    }

    private void BuildGrid()
    {
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(31, 45, 62);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        _grid.DefaultCellStyle.BackColor = Color.FromArgb(21, 29, 40);
        _grid.DefaultCellStyle.ForeColor = Color.White;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(39, 83, 111);
        _grid.DefaultCellStyle.SelectionForeColor = Color.White;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(25, 35, 48);
        _grid.ColumnHeadersHeight = 38;
        _grid.RowTemplate.Height = 34;

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Proyecto / dispositivo", DataPropertyName = nameof(DeviceInfo.Name), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 220 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Estado", DataPropertyName = nameof(DeviceInfo.Status), Width = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dirección IP", DataPropertyName = nameof(DeviceInfo.IpAddress), Width = 150 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Versión", DataPropertyName = nameof(DeviceInfo.ApplicationVersion), Width = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Identificador", DataPropertyName = nameof(DeviceInfo.Id), Width = 245 });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is DeviceInfo device)
                OpenViewer(device);
        };
    }

    private static void StyleButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = Color.FromArgb(35, 111, 151);
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        button.Padding = new Padding(12, 5, 12, 5);
        button.Margin = new Padding(5, 0, 0, 0);
        button.Cursor = Cursors.Hand;
    }

    private async Task ConnectAsync()
    {
        var candidate = _serverUrl.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            SetConnection(false, "URL HTTP/HTTPS no válida");
            return;
        }

        _baseUrl = candidate;
        await LoadDevicesAsync();
        if (_connectionStatus.Text.Contains("Conectado", StringComparison.OrdinalIgnoreCase))
            _refreshTimer.Start();
    }

    private async Task LoadDevicesAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        _connectButton.Enabled = false;
        try
        {
            var devices = await _http.GetFromJsonAsync<List<DeviceInfo>>($"{_baseUrl}/api/devices/");
            devices ??= [];
            _grid.DataSource = null;
            _grid.DataSource = devices;
            var online = devices.Count(d => string.Equals(d.Status, "Online", StringComparison.OrdinalIgnoreCase));
            _summary.Text = $"{devices.Count} dispositivo(s)  ·  {online} online  ·  {devices.Count - online} offline";
            SetConnection(true, "Conectado");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException or System.Text.Json.JsonException)
        {
            SetConnection(false, $"Sin conexión: {ex.Message}");
        }
        finally
        {
            _connectButton.Enabled = true;
            _refreshing = false;
        }
    }

    private void OpenSelectedStreams()
    {
        var selected = _grid.SelectedRows.Cast<DataGridViewRow>()
            .Select(row => row.DataBoundItem as DeviceInfo)
            .Where(device => device is not null)
            .Cast<DeviceInfo>()
            .DistinctBy(device => device.Id)
            .ToList();

        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Selecciona uno o varios dispositivos. Usa Ctrl o Shift para seleccionar varios.", "UnityStream", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        new MultiStreamForm(_baseUrl, selected).Show(this);
    }

    private void OpenViewer(DeviceInfo device) =>
        new ViewerForm(_baseUrl, device).Show(this);

    private void SetConnection(bool connected, string message)
    {
        _connectionStatus.Text = connected ? $"● {message}" : $"● {message}";
        _connectionStatus.ForeColor = connected ? Color.FromArgb(54, 194, 161) : Color.FromArgb(240, 180, 90);
    }
}
