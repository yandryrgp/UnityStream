using Microsoft.Web.WebView2.WinForms;

namespace UnityStream.WinForms;

public sealed class ViewerForm : Form
{
    private readonly string _viewerUrl;
    private readonly WebView2 _browser = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { Text = "Preparando reproductor…", Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _reconnect = new() { Text = "Reconectar", AutoSize = true };
    private readonly Button _fullscreen = new() { Text = "Pantalla completa", AutoSize = true };
    private FormWindowState _previousState;
    private FormBorderStyle _previousBorder;
    private bool _isFullscreen;

    public ViewerForm(string baseUrl, DeviceInfo device)
    {
        _viewerUrl = $"{baseUrl.TrimEnd('/')}/viewer/?deviceId={Uri.EscapeDataString(device.Id.ToString())}";
        Text = $"UnityStream · {device.Name}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1180, 760);
        MinimumSize = new Size(700, 450);
        BackColor = Color.FromArgb(12, 18, 26);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8), BackColor = Color.FromArgb(24, 34, 47) };
        _reconnect.Click += (_, _) => NavigateViewer();
        _fullscreen.Click += (_, _) => ToggleFullscreen();
        toolbar.Controls.Add(_reconnect);
        toolbar.Controls.Add(_fullscreen);
        toolbar.Controls.Add(_status);
        Controls.Add(_browser);
        Controls.Add(toolbar);

        Shown += async (_, _) => await InitializeViewerAsync();
        FormClosed += (_, _) => _browser.Dispose();
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.F11) ToggleFullscreen(); };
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
                    _status.ForeColor = message.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("failed", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("desconect", StringComparison.OrdinalIgnoreCase)
                        ? Color.FromArgb(240, 180, 90) : Color.FromArgb(54, 194, 161);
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
            _fullscreen.Text = "Pantalla completa";
            _isFullscreen = false;
        }
    }
}
