using Microsoft.Web.WebView2.WinForms;

namespace UnityStream.WinForms;

public sealed class ViewerForm : Form
{
    private readonly string _viewerUrl;
    private readonly WebView2 _browser = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(5, 9, 14) };
    private readonly Label _status = new() { Text = "Preparando reproductor…", AutoSize = true, ForeColor = Color.FromArgb(240, 180, 90), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 8, 4, 0) };
    private readonly Button _reconnect = new() { Text = "↻ Reconectar", AutoSize = true };
    private readonly Button _fullscreen = new() { Text = "⛶ Pantalla completa", AutoSize = true };
    private FormWindowState _previousState;
    private FormBorderStyle _previousBorder;
    private bool _isFullscreen;

    public ViewerForm(string baseUrl, DeviceInfo device)
    {
        _viewerUrl = $"{baseUrl.TrimEnd('/')}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}";
        Text = $"UnityStream · {device.Name}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1280, 820);
        MinimumSize = new Size(760, 480);
        BackColor = Color.FromArgb(10, 16, 26);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        KeyPreview = true;

        var header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Color.FromArgb(20, 31, 45), Padding = new Padding(18, 8, 18, 8) };
        var brand = new Label { Text = "UNITYSTREAM  /  LIVE VIEW", Dock = DockStyle.Top, Height = 20, ForeColor = Color.FromArgb(54, 194, 161), Font = new Font("Segoe UI", 8.5F, FontStyle.Bold) };
        var deviceName = new Label { Text = device.Name, Dock = DockStyle.Top, Height = 27, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold), AutoEllipsis = true };
        var detail = new Label { Text = $"{device.IpAddress}  ·  {device.Id}", Dock = DockStyle.Top, Height = 18, ForeColor = Color.FromArgb(154, 170, 189), AutoEllipsis = true };
        header.Controls.Add(detail); header.Controls.Add(deviceName); header.Controls.Add(brand);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(10, 7, 10, 4), BackColor = Color.FromArgb(15, 24, 36), WrapContents = false };
        StyleButton(_reconnect);
        StyleButton(_fullscreen, true);
        _reconnect.Click += (_, _) => NavigateViewer();
        _fullscreen.Click += (_, _) => ToggleFullscreen();
        toolbar.Controls.Add(_reconnect);
        toolbar.Controls.Add(_fullscreen);
        toolbar.Controls.Add(_status);

        Controls.Add(_browser);
        Controls.Add(toolbar);
        Controls.Add(header);

        Shown += async (_, _) => await InitializeViewerAsync();
        FormClosed += (_, _) => _browser.Dispose();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F11) { ToggleFullscreen(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && _isFullscreen) { ToggleFullscreen(); e.Handled = true; }
        };
    }

    private static void StyleButton(Button button, bool accent = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = accent ? Color.FromArgb(54, 194, 161) : Color.FromArgb(35, 111, 151);
        button.ForeColor = accent ? Color.FromArgb(10, 25, 32) : Color.White;
        button.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
        button.Padding = new Padding(12, 5, 12, 5);
        button.Margin = new Padding(0, 0, 8, 0);
        button.Cursor = Cursors.Hand;
    }

    private async Task InitializeViewerAsync()
    {
        try
        {
            await _browser.EnsureCoreWebView2Async();
            _browser.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                var message = e.TryGetWebMessageAsString();
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(() =>
                {
                    _status.Text = message;
                    var failed = message.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("failed", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("desconect", StringComparison.OrdinalIgnoreCase);
                    _status.ForeColor = failed ? Color.FromArgb(240, 180, 90) : Color.FromArgb(54, 194, 161);
                });
            };
            NavigateViewer();
        }
        catch (Exception ex)
        {
            _status.Text = $"No se pudo iniciar WebView2: {ex.Message}";
            MessageBox.Show(this, ex.Message, "UnityStream · WebView2", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void NavigateViewer()
    {
        if (_browser.CoreWebView2 is null) return;
        _status.Text = "Conectando con la transmisión…";
        _status.ForeColor = Color.FromArgb(240, 180, 90);
        _browser.CoreWebView2.Navigate(_viewerUrl);
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _previousState = WindowState;
            _previousBorder = FormBorderStyle;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            _fullscreen.Text = "Salir de pantalla completa";
            _isFullscreen = true;
        }
        else
        {
            FormBorderStyle = _previousBorder;
            WindowState = _previousState;
            _fullscreen.Text = "⛶ Pantalla completa";
            _isFullscreen = false;
        }
    }
}
