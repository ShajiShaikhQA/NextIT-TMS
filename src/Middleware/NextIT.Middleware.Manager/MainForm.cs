using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using NextIT.Middleware.Core.Configuration;

namespace NextIT.Middleware.Manager;

/// <summary>
/// One window: Gateway status (checked every 5 seconds), listen address and port (saved to gateway.json),
/// the address to enter on devices, and service / firewall helpers.
/// </summary>
internal sealed class MainForm : Form
{
    private static readonly Color Good = Color.FromArgb(25, 135, 84);
    private static readonly Color Bad = Color.FromArgb(220, 53, 69);
    private static readonly Color Warn = Color.FromArgb(204, 122, 0);

    private readonly string _home = BridgeHome.Path;
    private GatewaySettings _settings;

    private readonly Label _gatewayLabel = StatusLabel();
    private readonly Label _portLabel = StatusLabel();
    private readonly Label _serviceLabel = StatusLabel();
    private readonly Label _checkedLabel = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly ComboBox _address = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Width = 90 };
    private readonly Label _saveNote = new() { AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = SystemColors.GrayText };
    private readonly TextBox _deviceUrls = new() { ReadOnly = true, Multiline = true, Width = 520, Height = 64, ScrollBars = ScrollBars.Vertical };
    private readonly Button _start = new() { Text = "Start", AutoSize = true };
    private readonly Button _stop = new() { Text = "Stop", AutoSize = true };
    private readonly Button _restart = new() { Text = "Restart", AutoSize = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    private bool _checking;

    public MainForm()
    {
        _settings = GatewaySettings.Load(_home) ?? new GatewaySettings();

        Text = "NextIT Bridge Manager";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var page = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        page.Controls.Add(new Label { Text = "NextIT Bridge – Gateway", AutoSize = true, Font = new Font(Font.FontFamily, 14f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 8) });
        page.Controls.Add(StatusGroup());
        page.Controls.Add(SettingsGroup());
        page.Controls.Add(DevicesGroup());
        page.Controls.Add(FooterRow());
        Controls.Add(page);

        FillAddresses();
        _port.Value = _settings.Port;
        _address.SelectedIndexChanged += (_, _) => UpdateDeviceUrls();
        _port.ValueChanged += (_, _) => UpdateDeviceUrls();
        UpdateDeviceUrls();

        _timer.Tick += async (_, _) => await RefreshAsync();
        Shown += async (_, _) => { await RefreshAsync(); _timer.Start(); };
    }

    // ---------- layout ----------

    private static Label StatusLabel() => new() { AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(3, 4, 3, 4) };

    private static GroupBox Group(string title, Control content)
    {
        var g = new GroupBox { Text = title, AutoSize = true, Padding = new Padding(10), Margin = new Padding(3, 3, 3, 10), MinimumSize = new Size(560, 0) };
        content.Dock = DockStyle.Fill;
        g.Controls.Add(content);
        return g;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        row.Controls.AddRange(controls);
        return row;
    }

    private static FlowLayoutPanel Column(params Control[] controls)
    {
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        col.Controls.AddRange(controls);
        return col;
    }

    private Control StatusGroup()
    {
        var check = new Button { Text = "Check now", AutoSize = true };
        check.Click += async (_, _) => await RefreshAsync();
        var browser = new Button { Text = "Open in browser", AutoSize = true };
        browser.Click += (_, _) => Open(_settings.CheckUrl);
        _start.Click += (_, _) => ServiceAction("start");
        _stop.Click += (_, _) => ServiceAction("stop");
        _restart.Click += (_, _) => ServiceAction("restart");
        return Group("Status (checked every 5 seconds)", Column(
            _gatewayLabel, _portLabel, _serviceLabel,
            Row(check, browser, _start, _stop, _restart),
            _checkedLabel));
    }

    private Control SettingsGroup()
    {
        var save = new Button { Text = "Save", AutoSize = true };
        save.Click += async (_, _) => await SaveAsync();
        var test = new Button { Text = "Is this port free?", AutoSize = true };
        test.Click += (_, _) => CheckPortFree();
        _saveNote.Text = $"Saved in {GatewaySettings.FilePath(_home)}. The Gateway reads it when it starts, so restart the Gateway after saving.";
        return Group("Listen address and port", Column(
            Row(new Label { Text = "Listen on", AutoSize = true, Width = 80, Padding = new Padding(0, 6, 0, 0) }, _address),
            Row(new Label { Text = "Port", AutoSize = true, Width = 80, Padding = new Padding(0, 6, 0, 0) }, _port, test, save),
            _saveNote));
    }

    private Control DevicesGroup()
    {
        var copy = new Button { Text = "Copy", AutoSize = true };
        copy.Click += (_, _) => { if (_deviceUrls.Text.Length > 0) Clipboard.SetText(_deviceUrls.Text.Split(Environment.NewLine)[0]); };
        var firewall = new Button { Text = "Allow port through Windows Firewall", AutoSize = true };
        firewall.Click += (_, _) => AllowFirewall();
        return Group("Server address for devices and the simulator", Column(
            new Label { Text = "Enter one of these as the device's server (ADMS / cloud server) or in the simulator's Protocol page:", AutoSize = true, MaximumSize = new Size(520, 0) },
            _deviceUrls,
            Row(copy, firewall)));
    }

    private Control FooterRow()
    {
        var logs = new LinkLabel { Text = "Open logs folder", AutoSize = true };
        logs.LinkClicked += (_, _) => Open(Path.Combine(_home, "logs"));
        var folder = new LinkLabel { Text = "Open settings folder", AutoSize = true };
        folder.LinkClicked += (_, _) => Open(_home);
        var admin = new LinkLabel { Text = "Open NextIT Bridge (admin)", AutoSize = true };
        admin.LinkClicked += (_, _) => Open("https://localhost:7080");
        return Row(logs, folder, admin);
    }

    // ---------- data ----------

    private void FillAddresses()
    {
        _address.Items.Clear();
        _address.Items.Add(new AddressItem(GatewaySettings.AllAddresses, "All network adapters (0.0.0.0) – recommended"));
        foreach (var (ip, adapter) in GatewayProbe.LocalAddresses()) _address.Items.Add(new AddressItem(ip, $"{ip}  ({adapter})"));
        _address.Items.Add(new AddressItem("127.0.0.1", "127.0.0.1 – this PC only (simulator, no real devices)"));

        var current = _address.Items.Cast<AddressItem>().FirstOrDefault(i => i.Address == _settings.ListenAddress);
        if (current is null)
        {
            current = new AddressItem(_settings.ListenAddress, $"{_settings.ListenAddress}  (not on this PC now)");
            _address.Items.Add(current);
        }
        _address.SelectedItem = current;
    }

    private GatewaySettings FormSettings() => new()
    {
        ListenAddress = (_address.SelectedItem as AddressItem)?.Address ?? GatewaySettings.AllAddresses,
        Port = (int)_port.Value
    };

    private void UpdateDeviceUrls()
    {
        var s = FormSettings();
        IEnumerable<string> ips = s.ListenAddress == GatewaySettings.AllAddresses
            ? GatewayProbe.LocalAddresses().Select(a => a.Address).Append("localhost (simulator on this PC)")
            : [s.ListenAddress];
        _deviceUrls.Text = string.Join(Environment.NewLine, ips.Select(ip => ip.StartsWith("localhost") ? $"http://localhost:{s.Port}   ← simulator on this PC" : $"http://{ip}:{s.Port}"));
    }

    private async Task RefreshAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var status = await GatewayProbe.CheckAsync(_settings.CheckUrl, _settings.Port);
            if (status.Running)
            {
                var db = status.DatabaseReady == true ? "database ready" : "database NOT ready – finish the Setup wizard";
                Set(_gatewayLabel, $"● Gateway is running at {_settings.CheckUrl} ({db})", status.DatabaseReady == true ? Good : Warn);
                Set(_portLabel, $"Port {_settings.Port} is used by the Gateway.", SystemColors.ControlText);
            }
            else
            {
                Set(_gatewayLabel, $"● Gateway is NOT running at {_settings.CheckUrl}", Bad);
                if (status.OtherProgram)
                    Set(_portLabel, $"Port {_settings.Port} is used by another program. Choose another port and save, then restart the Gateway.", Bad);
                else
                    Set(_portLabel, $"Port {_settings.Port} is free. Start the Gateway (Visual Studio: Bridge profile, or the Windows service).", Warn);
            }

            using var service = GatewayProbe.Service();
            if (service is null)
            {
                Set(_serviceLabel, "Windows service: not installed (the Gateway runs from Visual Studio or a console).", SystemColors.GrayText);
                _start.Enabled = _stop.Enabled = _restart.Enabled = false;
            }
            else
            {
                service.Refresh();
                Set(_serviceLabel, $"Windows service {GatewayProbe.ServiceName}: {service.Status}", service.Status == ServiceControllerStatus.Running ? Good : Warn);
                _start.Enabled = service.Status == ServiceControllerStatus.Stopped;
                _stop.Enabled = _restart.Enabled = service.Status == ServiceControllerStatus.Running;
            }
            _checkedLabel.Text = $"Last checked {DateTime.Now:HH:mm:ss}";
        }
        finally
        {
            _checking = false;
        }
    }

    private static void Set(Label label, string text, Color color)
    {
        label.Text = text;
        label.ForeColor = color;
    }

    // ---------- actions ----------

    private async Task SaveAsync()
    {
        var s = FormSettings();
        if (s.Validate() is { } error)
        {
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var changed = s.Port != _settings.Port || s.ListenAddress != _settings.ListenAddress;
        if (changed && GatewayProbe.IsPortInUse(s.Port) &&
            MessageBox.Show(this, $"Port {s.Port} is in use on this PC right now. Save it anyway?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            s.Save(_home);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            MessageBox.Show(this, $"Could not save: {ex.Message}\n\nRun NextIT Bridge Manager as administrator.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _settings = s;
        using var service = GatewayProbe.Service();
        if (changed && service?.Status == ServiceControllerStatus.Running &&
            MessageBox.Show(this, "Saved. Restart the Gateway service now to use the new address?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            ServiceAction("restart");
        }
        else
        {
            MessageBox.Show(this,
                changed
                    ? "Saved. Restart the Gateway to use it (in Visual Studio: stop and start the Bridge profile).\n\nThen enter the new address in the simulator's Protocol page and on the devices."
                    : "Saved. Nothing changed.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        await RefreshAsync();
    }

    private void CheckPortFree()
    {
        var port = (int)_port.Value;
        var free = !GatewayProbe.IsPortInUse(port);
        var byGateway = !free && port == _settings.Port && _gatewayLabel.ForeColor != Bad;
        MessageBox.Show(this,
            free ? $"Port {port} is free." : byGateway ? $"Port {port} is used by the Gateway." : $"Port {port} is used by another program. Choose another port.",
            Text, MessageBoxButtons.OK, free || byGateway ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void ServiceAction(string action)
    {
        using var service = GatewayProbe.Service();
        if (service is null) return;
        try
        {
            Cursor = Cursors.WaitCursor;
            var wait = TimeSpan.FromSeconds(30);
            if (action is "stop" or "restart")
            {
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, wait);
            }
            if (action is "start" or "restart")
            {
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, wait);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ServiceProcess.TimeoutException or Win32Exception)
        {
            MessageBox.Show(this, $"Could not {action} the service: {ex.Message}\n\nStarting and stopping services needs administrator rights: right-click NextIT Bridge Manager and choose Run as administrator.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
        _ = RefreshAsync();
    }

    private void AllowFirewall()
    {
        var port = _settings.Port;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("netsh",
                $"advfirewall firewall add rule name=\"NextIT Bridge Gateway (TCP {port})\" dir=in action=allow protocol=TCP localport={port}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit(15000);
            MessageBox.Show(this, p?.ExitCode == 0
                    ? $"Windows Firewall now allows devices to reach port {port}."
                    : "The firewall rule could not be added.",
                Text, MessageBoxButtons.OK, p?.ExitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Win32Exception)
        {
            // The administrator prompt was cancelled.
        }
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Win32Exception) { /* nothing to open */ }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    private sealed record AddressItem(string Address, string Caption)
    {
        public override string ToString() => Caption;
    }
}
