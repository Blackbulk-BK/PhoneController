using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace PhoneController.Desktop;

internal sealed class MainForm : Form
{
    private static readonly Color BackgroundColor = Color.FromArgb(13, 19, 28);
    private static readonly Color SurfaceColor = Color.FromArgb(22, 31, 43);
    private static readonly Color SurfaceRaised = Color.FromArgb(29, 41, 56);
    private static readonly Color TextColor = Color.FromArgb(240, 246, 250);
    private static readonly Color MutedColor = Color.FromArgb(157, 174, 190);
    private static readonly Color AccentColor = Color.FromArgb(135, 234, 196);

    private readonly ControllerHost _host = new();
    private readonly Label _hostBadge = new();
    private readonly Label _pinValue = new();
    private readonly Label _activity = new();
    private readonly Label _discovery = new();
    private readonly Label _addresses = new();
    private readonly Label _deviceName = new();
    private readonly Label _deviceDetail = new();
    private readonly Label _gamepad = new();
    private bool _closing;

    internal MainForm()
    {
        Text = "Phone Controller";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(890, 670);
        Size = new Size(1080, 760);
        BackColor = BackgroundColor;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        _host.StateChanged += snapshot => RunOnUiThread(() => ApplySnapshot(snapshot));
        _host.ApprovalRequested = AskToApproveAsync;
        Shown += StartHost;
        FormClosing += CloseHost;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(26, 22, 26, 16),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BackgroundColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        Controls.Add(root);

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildMainGrid(), 0, 1);
        root.Controls.Add(BuildFooter(), 0, 2);
    }

    private Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, BackColor = BackgroundColor };
        var logo = new Label
        {
            Text = "PC",
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold),
            ForeColor = BackgroundColor,
            BackColor = AccentColor,
            Size = new Size(46, 46),
            Location = new Point(0, 7)
        };
        var title = NewLabel("Phone Controller", 21F, FontStyle.Bold, TextColor);
        title.Location = new Point(60, 0);
        title.AutoSize = true;
        var subtitle = NewLabel("A private, local control link for your PC", 9.5F, FontStyle.Regular, MutedColor);
        subtitle.Location = new Point(62, 38);
        subtitle.AutoSize = true;
        _hostBadge.Text = "STARTING";
        _hostBadge.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        _hostBadge.ForeColor = MutedColor;
        _hostBadge.BackColor = SurfaceRaised;
        _hostBadge.TextAlign = ContentAlignment.MiddleCenter;
        _hostBadge.Size = new Size(108, 34);
        _hostBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _hostBadge.Location = new Point(header.Width - 112, 12);
        header.Resize += (_, _) => _hostBadge.Left = header.ClientSize.Width - _hostBadge.Width;
        header.Controls.AddRange(new Control[] { logo, title, subtitle, _hostBadge });
        return header;
    }

    private Control BuildMainGrid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = BackgroundColor,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = BackgroundColor, Margin = Padding.Empty };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        left.Controls.Add(BuildPairCard(), 0, 0);
        left.Controls.Add(BuildNetworkCard(), 0, 1);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = BackgroundColor, Margin = Padding.Empty };
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 53));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
        right.Controls.Add(BuildDevicesCard(), 0, 0);
        right.Controls.Add(BuildControlsCard(), 0, 1);

        grid.Controls.Add(left, 0, 0);
        grid.Controls.Add(right, 1, 0);
        return grid;
    }

    private Control BuildPairCard()
    {
        var card = Card();
        card.Padding = new Padding(23);
        card.Controls.Add(NewLabel("PAIR YOUR PHONE", 9F, FontStyle.Bold, AccentColor, 22, 18));
        card.Controls.Add(NewLabel("Scan for this PC in the phone app, then enter this PIN.", 10F, FontStyle.Regular, MutedColor, 22, 44));

        var pinContainer = new Panel
        {
            Location = new Point(22, 78),
            Size = new Size(card.ClientSize.Width - 44, 137),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = SurfaceRaised
        };
        var pinLabel = NewLabel("PAIRING PIN", 9F, FontStyle.Bold, MutedColor);
        pinLabel.TextAlign = ContentAlignment.MiddleCenter;
        pinLabel.Dock = DockStyle.Top;
        pinLabel.Height = 37;
        _pinValue.Text = _host.Snapshot.PairingCode;
        _pinValue.Dock = DockStyle.Fill;
        _pinValue.TextAlign = ContentAlignment.MiddleCenter;
        _pinValue.Font = new Font("Segoe UI Semibold", 38F, FontStyle.Bold);
        _pinValue.ForeColor = TextColor;
        pinContainer.Controls.Add(_pinValue);
        pinContainer.Controls.Add(pinLabel);

        var refresh = NewButton("Generate new PIN", false);
        refresh.Location = new Point(22, 228);
        refresh.Size = new Size(card.ClientSize.Width - 44, 40);
        refresh.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        refresh.Click += (_, _) => _host.RefreshPairingCode();

        var note = NewLabel("The PIN stays active until you replace it or close the app. You approve every phone before it can send input.", 9F, FontStyle.Regular, MutedColor);
        note.Location = new Point(23, 282);
        note.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        note.MaximumSize = new Size(card.ClientSize.Width - 46, 0);
        note.AutoSize = true;
        card.Resize += (_, _) =>
        {
            pinContainer.Width = card.ClientSize.Width - 44;
            refresh.Width = card.ClientSize.Width - 44;
            note.MaximumSize = new Size(card.ClientSize.Width - 46, 0);
        };
        card.Controls.Add(pinContainer);
        card.Controls.Add(refresh);
        card.Controls.Add(note);
        return card;
    }

    private Control BuildNetworkCard()
    {
        var card = Card();
        card.Padding = new Padding(22);
        card.Controls.Add(NewLabel("NETWORK", 9F, FontStyle.Bold, AccentColor, 22, 18));
        var heading = NewLabel("Same Wi-Fi network", 15F, FontStyle.Bold, TextColor, 22, 43);
        card.Controls.Add(heading);

        _discovery.Text = "Starting local discovery…";
        _discovery.ForeColor = MutedColor;
        _discovery.Font = new Font("Segoe UI", 9F);
        _discovery.Location = new Point(22, 75);
        _discovery.AutoSize = true;
        card.Controls.Add(_discovery);

        _addresses.Text = "Looking for active network addresses…";
        _addresses.ForeColor = TextColor;
        _addresses.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        _addresses.Location = new Point(22, 103);
        _addresses.AutoSize = true;
        _addresses.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(_addresses);

        var copy = NewButton("Copy PC IP", false);
        copy.Size = new Size(124, 36);
        copy.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        copy.Location = new Point(22, card.ClientSize.Height - 58);
        card.Resize += (_, _) => copy.Top = card.ClientSize.Height - 58;
        copy.Click += (_, _) =>
        {
            var first = _host.Snapshot.LocalAddresses.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(first)) return;
            Clipboard.SetText(first);
            _activity.Text = "PC address copied. Enter it in the phone app if scan cannot find this PC.";
        };
        card.Controls.Add(copy);
        return card;
    }

    private Control BuildDevicesCard()
    {
        var card = Card();
        card.Padding = new Padding(22);
        card.Controls.Add(NewLabel("DEVICES", 9F, FontStyle.Bold, AccentColor, 22, 18));
        var heading = NewLabel("Connected phone", 15F, FontStyle.Bold, TextColor, 22, 43);
        card.Controls.Add(heading);

        _deviceName.Text = "No phone connected";
        _deviceName.ForeColor = TextColor;
        _deviceName.Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold);
        _deviceName.Location = new Point(22, 93);
        _deviceName.AutoSize = true;
        card.Controls.Add(_deviceName);

        _deviceDetail.Text = "Your phone appears here after you approve its PIN request.";
        _deviceDetail.ForeColor = MutedColor;
        _deviceDetail.Font = new Font("Segoe UI", 9.5F);
        _deviceDetail.Location = new Point(22, 124);
        _deviceDetail.MaximumSize = new Size(340, 0);
        _deviceDetail.AutoSize = true;
        card.Controls.Add(_deviceDetail);

        var approval = NewLabel("PHONE CONTROL IS OFF UNTIL YOU APPROVE", 8F, FontStyle.Bold, MutedColor, 22, 185);
        card.Controls.Add(approval);
        return card;
    }

    private Control BuildControlsCard()
    {
        var card = Card();
        card.Padding = new Padding(22);
        card.Controls.Add(NewLabel("CONTROL SURFACE", 9F, FontStyle.Bold, AccentColor, 22, 18));
        card.Controls.Add(NewLabel("Three tools, one connection", 15F, FontStyle.Bold, TextColor, 22, 43));

        var list = new TableLayoutPanel
        {
            Location = new Point(22, 82),
            Width = card.ClientSize.Width - 44,
            Height = 119,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = SurfaceColor,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        list.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));
        list.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));
        list.RowStyles.Add(new RowStyle(SizeType.Percent, 33.34F));
        list.Controls.Add(FeatureRow("⌨", "Keyboard", "Full key row, modifiers and navigation"), 0, 0);
        list.Controls.Add(FeatureRow("◉", "Mouse", "Touchpad, clicks and scrolling"), 0, 1);
        list.Controls.Add(FeatureRow("✣", "Gamepad", "Sticks, triggers, face buttons and D-pad"), 0, 2);
        card.Controls.Add(list);
        card.Resize += (_, _) => list.Width = card.ClientSize.Width - 44;

        _gamepad.Text = _host.Snapshot.GamepadMessage;
        _gamepad.ForeColor = MutedColor;
        _gamepad.Font = new Font("Segoe UI", 8.5F);
        _gamepad.Location = new Point(22, 215);
        _gamepad.MaximumSize = new Size(350, 0);
        _gamepad.AutoSize = true;
        card.Controls.Add(_gamepad);
        return card;
    }

    private Control FeatureRow(string icon, string title, string detail)
    {
        var row = new Panel { Dock = DockStyle.Fill, BackColor = SurfaceColor };
        var symbol = NewLabel(icon, 12F, FontStyle.Bold, AccentColor, 0, 3);
        symbol.Width = 28;
        var name = NewLabel(title, 9.5F, FontStyle.Bold, TextColor, 34, 0);
        name.AutoSize = true;
        var description = NewLabel(detail, 8F, FontStyle.Regular, MutedColor, 34, 18);
        description.AutoSize = true;
        row.Controls.AddRange(new Control[] { symbol, name, description });
        return row;
    }

    private Control BuildFooter()
    {
        var footer = new Panel { Dock = DockStyle.Fill, BackColor = BackgroundColor };
        _activity.Text = "Starting the secure pairing host…";
        _activity.ForeColor = MutedColor;
        _activity.Font = new Font("Segoe UI", 8.5F);
        _activity.AutoEllipsis = true;
        _activity.Dock = DockStyle.Fill;
        _activity.TextAlign = ContentAlignment.MiddleLeft;
        var security = NewLabel("PRIVATE WI-FI  ·  DESKTOP APPROVAL REQUIRED", 8F, FontStyle.Bold, MutedColor);
        security.AutoSize = true;
        security.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        security.Location = new Point(footer.Width - 285, 12);
        footer.Resize += (_, _) => security.Left = footer.ClientSize.Width - security.Width;
        footer.Controls.AddRange(new Control[] { _activity, security });
        return footer;
    }

    private void ApplySnapshot(HostSnapshot snapshot)
    {
        if (IsDisposed) return;
        _hostBadge.Text = snapshot.IsRunning ? "HOST ACTIVE" : "STARTING";
        _hostBadge.ForeColor = snapshot.IsRunning ? AccentColor : MutedColor;
        _pinValue.Text = snapshot.PairingCode;
        _activity.Text = snapshot.ActivityMessage;
        _discovery.Text = snapshot.DiscoveryMessage;
        _addresses.Text = snapshot.LocalAddresses.Count == 0
            ? "Connect this PC to Wi-Fi, then reopen the app."
            : string.Join(Environment.NewLine, snapshot.LocalAddresses);
        _deviceName.Text = snapshot.IsConnected ? snapshot.ConnectedDevice ?? "Phone connected" : "No phone connected";
        _deviceDetail.Text = snapshot.IsConnected
            ? "Connected and approved. Close the phone app or press Disconnect to stop control."
            : "Your phone appears here after you approve its PIN request.";
        _gamepad.Text = snapshot.GamepadMessage;
        _gamepad.ForeColor = InputRouter.GamepadAvailable ? AccentColor : MutedColor;
    }

    private Task<bool> AskToApproveAsync(string address)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void ShowPrompt()
        {
            if (IsDisposed || _closing)
            {
                completion.TrySetResult(false);
                return;
            }

            var result = MessageBox.Show(
                this,
                $"Allow the phone at {address} to control the keyboard, mouse and gamepad?\n\nOnly approve a device you recognize.",
                "Approve phone connection",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            completion.TrySetResult(result == DialogResult.Yes);
        }

        if (IsHandleCreated && InvokeRequired) BeginInvoke((Action)ShowPrompt);
        else ShowPrompt();
        return completion.Task;
    }

    private async void StartHost(object? sender, EventArgs e)
    {
        try
        {
            await _host.StartAsync();
            ApplySnapshot(_host.Snapshot);
        }
        catch (Exception ex)
        {
            _hostBadge.Text = "HOST ERROR";
            _hostBadge.ForeColor = Color.FromArgb(255, 139, 128);
            _activity.Text = ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
                ? "Another app is using the Phone Controller network service. Close it and reopen this app."
                : $"Could not start the host: {ex.Message}";
            MessageBox.Show(this, _activity.Text, "Phone Controller could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void CloseHost(object? sender, FormClosingEventArgs e)
    {
        if (_closing) return;
        e.Cancel = true;
        _closing = true;
        Enabled = false;
        try { await _host.DisposeAsync(); }
        catch (Exception) { }
        BeginInvoke((Action)Close);
    }

    private void RunOnUiThread(Action action)
    {
        if (IsDisposed || _closing) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }
        else action();
    }

    private static Panel Card() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = SurfaceColor,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(7),
        Padding = new Padding(18)
    };

    private static Label NewLabel(string text, float size, FontStyle style, Color color, int left = 0, int top = 0) => new()
    {
        Text = text,
        Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
        ForeColor = color,
        BackColor = Color.Transparent,
        Location = new Point(left, top),
        AutoSize = true
    };

    private static Button NewButton(string text, bool primary)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? AccentColor : SurfaceRaised,
            ForeColor = primary ? BackgroundColor : TextColor,
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Height = 40
        };
        button.FlatAppearance.BorderColor = primary ? AccentColor : Color.FromArgb(55, 73, 91);
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 72, 91);
        return button;
    }
}
