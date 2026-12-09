using System.Net.Http.Json;

namespace UnityStream.WinForms;

public sealed class MainForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private readonly TextBox _serverUrl = new() { Text = "http://localhost:5080", Dock = DockStyle.Fill };
    private readonly Button _connectButton = new() { Text = "Conectar", AutoSize = true };
    private readonly Button _refreshButton = new() { Text = "↻ Actualizar", AutoSize = true };
    private readonly Button _viewSelectedButton = new() { Text = "Ver seleccionadas  ⛶", AutoSize = true };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = true, BackgroundColor = Color.FromArgb(20, 31, 45),
        BorderStyle = BorderStyle.None, RowHeadersVisible = false,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        GridColor = Color.FromArgb(38, 53, 72), ColumnHeadersHeight = 42,
        EnableHeadersVisualStyles = false
    };
    private readonly Label _connectionStatus = new() { AutoSize = true, Text = "● Desconectado" };
    private readonly Label _summary = new() { AutoSize = true, Text = "Esperando conexión con el servidor" };
    private readonly Label _totalValue = StatValue();
    private readonly Label _onlineValue = StatValue();
    private readonly Label _offlineValue = StatValue();
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 5000 };
    private string _baseUrl = "http://localhost:5080";
    private bool _refreshing;

    public MainForm()
    {
        Text = "UnityStream · Centro de supervisión";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 650);
        Size = new Size(1280, 820);
        BackColor = Color.FromArgb(10, 16, 26);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        DoubleBuffered = true;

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

    private static Label StatValue() => new()
    {
        AutoSize = true, Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold),
        ForeColor = Color.White, Margin = new Padding(0, 7, 0, 0)
    };

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(22), BackColor = BackColor };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        var heading = new Panel { Dock = DockStyle.Fill };
        var brand = new Label { Text = "UNITYSTREAM  /  CONTROL ROOM  ·  v0.12.0", Dock = DockStyle.Top, Height = 22, ForeColor = Color.FromArgb(54, 194, 161), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        var title = new Label { Text = "Centro de supervisión", Dock = DockStyle.Top, Height = 36, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 22F, FontStyle.Bold) };
        var subtitle = new Label { Text = "Gestiona tus emisores Unity y abre una o varias transmisiones en directo.", Dock = DockStyle.Top, Height = 22, ForeColor = Color.FromArgb(154, 170, 189) };
        heading.Controls.Add(subtitle); heading.Controls.Add(title); heading.Controls.Add(brand);

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = Color.FromArgb(20, 31, 45), Padding = new Padding(10, 8, 10, 8) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var serverLabel = new Label { Text = "SERVIDOR", AutoSize = true, ForeColor = Color.FromArgb(154, 170, 189), TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(2, 8, 8, 0), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
        _serverUrl.Margin = new Padding(0, 2, 8, 2);
        _serverUrl.BackColor = Color.FromArgb(10, 16, 26); _serverUrl.ForeColor = Color.White;
        _serverUrl.BorderStyle = BorderStyle.FixedSingle; _serverUrl.Font = new Font("Segoe UI", 10F);
        StyleButton(_connectButton, true); StyleButton(_refreshButton); StyleButton(_viewSelectedButton, true);
        toolbar.Controls.Add(serverLabel, 0, 0);
        toolbar.Controls.Add(_serverUrl, 1, 0);
        toolbar.Controls.Add(_connectButton, 2, 0);
        toolbar.Controls.Add(_refreshButton, 3, 0);

        var stats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 12, 0, 8) };
        for (var i = 0; i < 3; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        stats.Controls.Add(CreateStatCard("EMISORES REGISTRADOS", _totalValue, Color.White), 0, 0);
        stats.Controls.Add(CreateStatCard("EN LÍNEA", _onlineValue, Color.FromArgb(54, 194, 161)), 1, 0);
        stats.Controls.Add(CreateStatCard("DESCONECTADOS", _offlineValue, Color.FromArgb(240, 180, 90)), 2, 0);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 31, 45), Padding = new Padding(15) };
        var contentHeader = new TableLayoutPanel { Dock = DockStyle.Top, Height = 58, ColumnCount = 2, RowCount = 1 };
        contentHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        contentHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var labels = new Panel { Dock = DockStyle.Fill };
        labels.Controls.Add(new Label { Text = "Dispositivos detectados", Dock = DockStyle.Top, Height = 27, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold) });
        labels.Controls.Add(new Label { Text = "Doble clic para abrir un visor · Ctrl/Shift para seleccionar varios", Dock = DockStyle.Top, Height = 22, ForeColor = Color.FromArgb(154, 170, 189) });
        contentHeader.Controls.Add(labels, 0, 0);
        _viewSelectedButton.Margin = new Padding(8, 7, 0, 0);
        contentHeader.Controls.Add(_viewSelectedButton, 1, 0);
        content.Controls.Add(_grid);
        content.Controls.Add(contentHeader);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _connectionStatus.ForeColor = Color.FromArgb(240, 180, 90);
        _connectionStatus.Margin = new Padding(2, 8, 20, 0);
        _summary.ForeColor = Color.FromArgb(154, 170, 189);
        _summary.Margin = new Padding(2, 8, 0, 0);
        footer.Controls.Add(_connectionStatus, 0, 0);
        footer.Controls.Add(_summary, 1, 0);

        root.Controls.Add(heading, 0, 0);
        root.Controls.Add(toolbar, 0, 1);
        root.Controls.Add(stats, 0, 2);
        root.Controls.Add(content, 0, 3);
        root.Controls.Add(footer, 0, 4);
        Controls.Add(root);
    }

    private static Control CreateStatCard(string caption, Label value, Color valueColor)
    {
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 31, 45), Margin = new Padding(0, 0, 12, 0), Padding = new Padding(15, 10, 10, 8) };
        var label = new Label { Text = caption, Dock = DockStyle.Top, Height = 20, ForeColor = Color.FromArgb(154, 170, 189), Font = new Font("Segoe UI", 8F, FontStyle.Bold) };
        value.ForeColor = valueColor;
        card.Controls.Add(value);
        card.Controls.Add(label);
        return card;
    }

    private void BuildGrid()
    {
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(31, 45, 62);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        _grid.DefaultCellStyle.BackColor = Color.FromArgb(20, 31, 45);
        _grid.DefaultCellStyle.ForeColor = Color.FromArgb(243, 246, 250);
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(39, 83, 111);
        _grid.DefaultCellStyle.SelectionForeColor = Color.White;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(24, 36, 51);
        _grid.RowTemplate.Height = 42;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PROYECTO / DISPOSITIVO", DataPropertyName = nameof(DeviceInfo.Name), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 220 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ESTADO", DataPropertyName = nameof(DeviceInfo.Status), Width = 115 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DIRECCIÓN IP", DataPropertyName = nameof(DeviceInfo.IpAddress), Width = 155 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "VERSIÓN", DataPropertyName = nameof(DeviceInfo.ApplicationVersion), Width = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "IDENTIFICADOR", DataPropertyName = nameof(DeviceInfo.Id), Width = 245 });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is DeviceInfo device)
                OpenViewer(device);
        };
    }

    private static void StyleButton(Button button, bool accent = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = accent ? Color.FromArgb(54, 194, 161) : Color.FromArgb(35, 111, 151);
        button.ForeColor = accent ? Color.FromArgb(10, 25, 32) : Color.White;
        button.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        button.Padding = new Padding(13, 7, 13, 7);
        button.Margin = new Padding(6, 0, 0, 0);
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
            _totalValue.Text = devices.Count.ToString();
            _onlineValue.Text = online.ToString();
            _offlineValue.Text = (devices.Count - online).ToString();
            _summary.Text = $"Actualizado: {DateTime.Now:HH:mm:ss}  ·  {online} de {devices.Count} emisores disponibles";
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
            .Where(device => device is not null).Cast<DeviceInfo>()
            .DistinctBy(device => device.Id).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Selecciona uno o varios dispositivos. Usa Ctrl o Shift para seleccionar varios.", "UnityStream", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        new MultiStreamForm(_baseUrl, selected).Show(this);
    }

    private void OpenViewer(DeviceInfo device) => new ViewerForm(_baseUrl, device).Show(this);

    private void SetConnection(bool connected, string message)
    {
        _connectionStatus.Text = $"● {message}";
        _connectionStatus.ForeColor = connected ? Color.FromArgb(54, 194, 161) : Color.FromArgb(240, 180, 90);
    }
}
