using System.Diagnostics;
using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;

namespace PhoneController.Desktop;

internal sealed class MainForm : Form
{
    private static Color BackgroundColor = Color.FromArgb(13, 19, 28);
    private static Color SurfaceColor = Color.FromArgb(22, 31, 43);
    private static Color SurfaceRaised = Color.FromArgb(29, 41, 56);
    private static Color OutlineColor = Color.FromArgb(55, 73, 91);
    private static Color TextColor = Color.FromArgb(240, 246, 250);
    private static Color MutedColor = Color.FromArgb(157, 174, 190);
    private static Color AccentColor = Color.FromArgb(135, 234, 196);

    private readonly ControllerHost _host = new();
    private readonly ScreenMirrorService _mirror = new();
    private readonly string _appearancePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneController", "desktop-appearance.json");
    private string _themeChoice = "dark";
    private string _accentChoice = "mint";
    private string _fontChoice = "Segoe UI";
    private float _fontSizeChoice = 10F;
    private string _spacingChoice = "comfortable";
    private Font? _appearanceFormFont;
    private readonly List<ComboBox> _appearanceChoices = new();
    private readonly Label _hostBadge = new();
    private readonly Label _pinValue = new();
    private readonly Label _activity = new();
    private readonly Label _discovery = new();
    private readonly Label _addresses = new();
    private readonly Label _deviceName = new();
    private readonly Label _deviceDetail = new();
    private readonly Label _gamepad = new();
    private readonly Label _tlsFingerprintLabel = new();
    private readonly Button _disconnectDevice = new();
    private readonly Label _mirrorStatus = new();
    private readonly ComboBox _mirrorDeviceList = new();
    private readonly ListBox _mirrorServiceList = new();
    private readonly TextBox _wirelessEndpoint = new();
    private readonly TextBox _wirelessCode = new();
    private readonly Panel _mirrorView = new();
    private Process? _mirrorProcess;
    private IntPtr _mirrorWindow;
    private bool _mirrorSeparate;
    private bool _mirrorFullscreen;
    private bool _embedAfterFullscreen;
    private bool _mirrorBusy;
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

        LoadAppearance();
        ApplyAppearance(refreshControls: false);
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
        var pages = new TabControl { Dock = DockStyle.Fill, Padding = new Point(18, 6), BackColor = BackgroundColor };
        var homePage = new TabPage("Dashboard") { BackColor = BackgroundColor, Padding = Padding.Empty };
        homePage.Controls.Add(BuildMainGrid());
        var mirrorPage = new TabPage("Phone Screen") { BackColor = BackgroundColor, Padding = Padding.Empty };
        mirrorPage.Controls.Add(BuildMirrorPage());
        var customizationPage = new TabPage("Customization") { BackColor = BackgroundColor, Padding = Padding.Empty };
        customizationPage.Controls.Add(BuildCustomizationPage());
        pages.TabPages.Add(homePage);
        pages.TabPages.Add(mirrorPage);
        pages.TabPages.Add(customizationPage);
        root.Controls.Add(pages, 0, 1);
        root.Controls.Add(BuildFooter(), 0, 2);
    }

    private Control BuildCustomizationPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = BackgroundColor,
            Padding = new Padding(22),
            ColumnCount = 1,
            RowCount = 2
        };
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(NewLabel("CUSTOMIZATION", 9F, FontStyle.Bold, AccentColor, 4, 2), 0, 0);

        var content = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = BackgroundColor,
            Padding = new Padding(4)
        };
        page.Controls.Add(content, 0, 1);

        var theme = AddAppearanceChoice(content, "Theme", new[] { "System default", "Dark", "Light" },
            _themeChoice == "system" ? "System default" : _themeChoice == "light" ? "Light" : "Dark");
        theme.SelectedIndexChanged += (_, _) =>
        {
            _themeChoice = theme.SelectedIndex == 0 ? "system" : theme.SelectedIndex == 1 ? "dark" : "light";
            ApplyAndSaveAppearance();
        };

        var accent = AddAppearanceChoice(content, "Accent color", new[] { "Mint", "Blue", "Violet", "Coral" },
            char.ToUpperInvariant(_accentChoice[0]) + _accentChoice[1..]);
        accent.SelectedIndexChanged += (_, _) =>
        {
            _accentChoice = new[] { "mint", "blue", "violet", "coral" }[Math.Max(0, accent.SelectedIndex)];
            ApplyAndSaveAppearance();
        };

        var font = AddAppearanceChoice(content, "Font family", new[] { "Segoe UI", "Arial", "Consolas" }, _fontChoice);
        font.SelectedIndexChanged += (_, _) =>
        {
            if (font.SelectedItem is string value) _fontChoice = value;
            ApplyAndSaveAppearance();
        };

        var size = AddAppearanceChoice(content, "Text size", new[] { "Small", "Default", "Large" },
            _fontSizeChoice < 9.5F ? "Small" : _fontSizeChoice > 10.5F ? "Large" : "Default");
        size.SelectedIndexChanged += (_, _) =>
        {
            _fontSizeChoice = new[] { 9F, 10F, 11.5F }[Math.Clamp(size.SelectedIndex, 0, 2)];
            ApplyAndSaveAppearance();
        };

        var spacing = AddAppearanceChoice(content, "Interface spacing", new[] { "Compact", "Comfortable", "Spacious" },
            char.ToUpperInvariant(_spacingChoice[0]) + _spacingChoice[1..]);
        spacing.SelectedIndexChanged += (_, _) =>
        {
            _spacingChoice = new[] { "compact", "comfortable", "spacious" }[Math.Clamp(spacing.SelectedIndex, 0, 2)];
            ApplyAndSaveAppearance();
        };

        var preview = Card();
        preview.Width = 510;
        preview.Height = 118;
        preview.Margin = new Padding(6, 14, 6, 12);
        preview.Controls.Add(NewLabel("LIVE PREVIEW", 8F, FontStyle.Bold, AccentColor, 14, 12));
        preview.Controls.Add(NewLabel("Your desktop colors and typography update immediately.", 10F, FontStyle.Regular, TextColor, 14, 39));
        var previewButton = NewButton("Preview button", true);
        previewButton.Location = new Point(14, 67);
        previewButton.Size = new Size(150, 34);
        preview.Controls.Add(previewButton);
        content.Controls.Add(preview);

        var reset = NewButton("Reset to defaults", false);
        reset.Size = new Size(180, 38);
        reset.Margin = new Padding(6, 8, 6, 10);
        reset.Click += (_, _) =>
        {
            _themeChoice = "dark";
            _accentChoice = "mint";
            _fontChoice = "Segoe UI";
            _fontSizeChoice = 10F;
            _spacingChoice = "comfortable";
            if (_appearanceChoices.Count >= 5)
            {
                _appearanceChoices[0].SelectedItem = "Dark";
                _appearanceChoices[1].SelectedItem = "Mint";
                _appearanceChoices[2].SelectedItem = "Segoe UI";
                _appearanceChoices[3].SelectedItem = "Default";
                _appearanceChoices[4].SelectedItem = "Comfortable";
            }
            ApplyAndSaveAppearance();
        };
        content.Controls.Add(reset);
        var copyright = NewLabel("Copyrighted by Blackbulk Co.", 9F, FontStyle.Regular, MutedColor, 6, 5);
        copyright.Margin = new Padding(6, 8, 6, 10);
        content.Controls.Add(copyright);
        return page;
    }

    private ComboBox AddAppearanceChoice(Control parent, string title, string[] options, string selected)
    {
        var row = new TableLayoutPanel
        {
            Width = 510,
            Height = 54,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = BackgroundColor,
            Margin = new Padding(6, 4, 6, 4)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        row.Controls.Add(NewLabel(title, 10F, FontStyle.Regular, TextColor, 2, 15), 0, 0);
        var combo = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = SurfaceRaised,
            ForeColor = TextColor,
            Font = new Font(_fontChoice, 10F),
            FlatStyle = FlatStyle.Flat
        };
        combo.Items.AddRange(options);
        combo.SelectedItem = options.FirstOrDefault(item => string.Equals(item, selected, StringComparison.OrdinalIgnoreCase)) ?? options[0];
        _appearanceChoices.Add(combo);
        row.Controls.Add(combo, 1, 0);
        parent.Controls.Add(row);
        return combo;
    }

    private void LoadAppearance()
    {
        try
        {
            if (!File.Exists(_appearancePath)) return;
            var saved = JsonSerializer.Deserialize<AppearanceSettings>(File.ReadAllText(_appearancePath));
            if (saved is null) return;
            if (saved.Theme is "system" or "dark" or "light") _themeChoice = saved.Theme;
            if (saved.Accent is "mint" or "blue" or "violet" or "coral") _accentChoice = saved.Accent;
            if (saved.Font is "Segoe UI" or "Arial" or "Consolas") _fontChoice = saved.Font;
            if (saved.FontSize is >= 9F and <= 12F) _fontSizeChoice = saved.FontSize;
            if (saved.Spacing is "compact" or "comfortable" or "spacious") _spacingChoice = saved.Spacing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _themeChoice = "dark";
            _accentChoice = "mint";
        }
    }

    private void SaveAppearance()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_appearancePath)!);
            var temporaryPath = _appearancePath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new AppearanceSettings(_themeChoice, _accentChoice, _fontChoice, _fontSizeChoice, _spacingChoice)));
            File.Move(temporaryPath, _appearancePath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Appearance is optional; a read-only profile should not make the app unusable.
        }
    }

    private void ApplyAndSaveAppearance()
    {
        SaveAppearance();
        ApplyAppearance(refreshControls: true);
    }

    private void ApplyAppearance(bool refreshControls)
    {
        var oldAccent = AccentColor;
        var oldMuted = MutedColor;
        var light = _themeChoice == "light" || (_themeChoice == "system" && IsWindowsLightTheme());
        BackgroundColor = light ? Color.FromArgb(242, 246, 249) : Color.FromArgb(13, 19, 28);
        SurfaceColor = light ? Color.White : Color.FromArgb(22, 31, 43);
        SurfaceRaised = light ? Color.FromArgb(232, 238, 243) : Color.FromArgb(29, 41, 56);
        OutlineColor = light ? Color.FromArgb(203, 214, 224) : Color.FromArgb(55, 73, 91);
        TextColor = light ? Color.FromArgb(24, 36, 48) : Color.FromArgb(240, 246, 250);
        MutedColor = light ? Color.FromArgb(82, 101, 118) : Color.FromArgb(157, 174, 190);
        AccentColor = GetAccentColor(_accentChoice, light);
        var nextFormFont = new Font(_fontChoice, _fontSizeChoice, FontStyle.Regular, GraphicsUnit.Point);
        _appearanceFormFont?.Dispose();
        _appearanceFormFont = nextFormFont;
        Font = nextFormFont;

        if (!refreshControls || Controls.Count == 0)
        {
            BackColor = BackgroundColor;
            ForeColor = TextColor;
            return;
        }

        StyleControl(this, oldAccent, oldMuted);
        if (Controls.Count > 0 && Controls[0] is TableLayoutPanel root)
        {
            var padding = _spacingChoice switch { "compact" => 16, "spacious" => 34, _ => 26 };
            root.Padding = new Padding(padding, Math.Max(12, padding - 4), padding, Math.Max(10, padding - 10));
        }
    }

    private void StyleControl(Control control, Color oldAccent, Color oldMuted)
    {
        if (control is Form or TabControl or TabPage or TableLayoutPanel or FlowLayoutPanel)
            control.BackColor = BackgroundColor;
        else if (control is Panel && !ReferenceEquals(control, _mirrorView))
            control.BackColor = SurfaceColor;

        if (control is Label label)
        {
            if (label.Tag is LabelStyle style)
            {
                label.ForeColor = style.Role switch { ColorRole.Accent => AccentColor, ColorRole.Muted => MutedColor, _ => TextColor };
                style.AppliedFont?.Dispose();
                var font = new Font(_fontChoice, style.Size * (_fontSizeChoice / 10F), style.Style, GraphicsUnit.Point);
                label.Font = font;
                label.Tag = style with { AppliedFont = font };
            }
            else if (label.ForeColor == oldAccent) label.ForeColor = AccentColor;
            else if (label.ForeColor == oldMuted) label.ForeColor = MutedColor;
        }
        else if (control is Button button && button.Tag is ButtonStyle buttonStyle)
        {
            button.BackColor = buttonStyle.Primary ? AccentColor : SurfaceRaised;
            button.ForeColor = buttonStyle.Primary ? (AccentColor.GetBrightness() > 0.55F ? Color.FromArgb(12, 22, 30) : Color.White) : TextColor;
            button.FlatAppearance.BorderColor = buttonStyle.Primary ? AccentColor : OutlineColor;
            button.FlatAppearance.MouseOverBackColor = SurfaceColor;
            buttonStyle.AppliedFont?.Dispose();
            var buttonFont = new Font(_fontChoice, 9F * (_fontSizeChoice / 10F), FontStyle.Bold, GraphicsUnit.Point);
            button.Font = buttonFont;
            button.Tag = buttonStyle with { AppliedFont = buttonFont };
        }
        else if (control is ComboBox or TextBoxBase or ListBox)
        {
            control.BackColor = SurfaceRaised;
            control.ForeColor = TextColor;
            control.Font = Font;
        }
        else if (control is LinkLabel link) link.LinkColor = AccentColor;

        foreach (Control child in control.Controls) StyleControl(child, oldAccent, oldMuted);
    }

    private static Color GetAccentColor(string accent, bool light) => (accent, light) switch
    {
        ("blue", true) => Color.FromArgb(36, 102, 196),
        ("blue", false) => Color.FromArgb(101, 168, 255),
        ("violet", true) => Color.FromArgb(105, 65, 165),
        ("violet", false) => Color.FromArgb(188, 160, 255),
        ("coral", true) => Color.FromArgb(183, 67, 56),
        ("coral", false) => Color.FromArgb(255, 145, 136),
        (_, true) => Color.FromArgb(23, 135, 102),
        _ => Color.FromArgb(135, 234, 196)
    };

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Convert.ToInt32(key?.GetValue("AppsUseLightTheme") ?? 0) != 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    private enum ColorRole { Text, Muted, Accent }
    private sealed record LabelStyle(float Size, FontStyle Style, ColorRole Role, Font? AppliedFont = null);
    private sealed record ButtonStyle(bool Primary, Font? AppliedFont = null);
    private sealed record AppearanceSettings(string Theme, string Accent, string Font, float FontSize, string Spacing);

    private Control BuildMirrorPage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = BackgroundColor, Padding = new Padding(4) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        var left = Card();
        left.Padding = new Padding(16);
        left.Controls.Add(NewLabel("PHONE SCREEN MIRRORING", 9F, FontStyle.Bold, AccentColor, 16, 14));
        left.Controls.Add(NewLabel("ADB + scrcpy", 16F, FontStyle.Bold, TextColor, 16, 37));
        _mirrorStatus.Text = "Scan for a connected phone. Click the mirrored screen to type or tap.";
        _mirrorStatus.Location = new Point(16, 68);
        _mirrorStatus.Size = new Size(330, 43);
        _mirrorStatus.ForeColor = MutedColor;
        _mirrorStatus.Font = new Font("Segoe UI", 9F);
        left.Controls.Add(_mirrorStatus);

        var scan = NewButton("Scan devices", true);
        scan.Location = new Point(16, 116); scan.Size = new Size(145, 38);
        scan.Click += async (_, _) => await ScanMirrorDevicesAsync();
        left.Controls.Add(scan);
        var guide = NewButton("Connection guide", false);
        guide.Location = new Point(169, 116); guide.Size = new Size(155, 38);
        guide.Click += (_, _) => ShowAndroidGuide();
        left.Controls.Add(guide);

        var toolsLinks = new FlowLayoutPanel { Location = new Point(16, 156), Size = new Size(310, 21), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent, WrapContents = false };
        var adbLink = new LinkLabel { Text = "Android Platform Tools", AutoSize = true, LinkColor = AccentColor, ActiveLinkColor = TextColor, Font = new Font("Segoe UI", 8.5F) };
        adbLink.LinkClicked += (_, _) => OpenExternalLink("https://developer.android.com/tools/releases/platform-tools");
        var scrcpyLink = new LinkLabel { Text = "scrcpy downloads", AutoSize = true, LinkColor = AccentColor, ActiveLinkColor = TextColor, Font = new Font("Segoe UI", 8.5F), Margin = new Padding(20, 0, 0, 0) };
        scrcpyLink.LinkClicked += (_, _) => OpenExternalLink("https://github.com/Genymobile/scrcpy/releases");
        toolsLinks.Controls.AddRange(new Control[] { adbLink, scrcpyLink });
        left.Controls.Add(toolsLinks);

        left.Controls.Add(NewLabel("ADB DEVICES", 8F, FontStyle.Bold, MutedColor, 16, 181));
        _mirrorDeviceList.DropDownStyle = ComboBoxStyle.DropDownList;
        _mirrorDeviceList.Location = new Point(16, 201); _mirrorDeviceList.Size = new Size(310, 31);
        _mirrorDeviceList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _mirrorDeviceList.BackColor = SurfaceRaised; _mirrorDeviceList.ForeColor = TextColor;
        left.Controls.Add(_mirrorDeviceList);

        left.Controls.Add(NewLabel("WIRELESS DEBUGGING PAIRING ADDRESS + CODE", 8F, FontStyle.Bold, MutedColor, 16, 241));
        _wirelessEndpoint.PlaceholderText = "192.168.1.20:37123";
        _wirelessEndpoint.Location = new Point(16, 262); _wirelessEndpoint.Width = 210;
        _wirelessEndpoint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _wirelessEndpoint.BackColor = SurfaceRaised; _wirelessEndpoint.ForeColor = TextColor; _wirelessEndpoint.BorderStyle = BorderStyle.FixedSingle;
        left.Controls.Add(_wirelessEndpoint);
        _wirelessCode.PlaceholderText = "6-digit code";
        _wirelessCode.Location = new Point(234, 262); _wirelessCode.Width = 92; _wirelessCode.MaxLength = 6;
        _wirelessCode.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _wirelessCode.BackColor = SurfaceRaised; _wirelessCode.ForeColor = TextColor; _wirelessCode.BorderStyle = BorderStyle.FixedSingle;
        left.Controls.Add(_wirelessCode);
        var pair = NewButton("Pair", false); pair.Location = new Point(16, 299); pair.Size = new Size(92, 34);
        pair.Click += async (_, _) => await PairMirrorDeviceAsync(); left.Controls.Add(pair);
        var connect = NewButton("Connect", false); connect.Location = new Point(116, 299); connect.Size = new Size(100, 34);
        connect.Click += async (_, _) => await ConnectMirrorDeviceAsync(); left.Controls.Add(connect);

        left.Controls.Add(NewLabel("DISCOVERED ADB SERVICES", 8F, FontStyle.Bold, MutedColor, 16, 343));
        _mirrorServiceList.Location = new Point(16, 363); _mirrorServiceList.Size = new Size(310, 106);
        _mirrorServiceList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _mirrorServiceList.BackColor = SurfaceRaised; _mirrorServiceList.ForeColor = TextColor; _mirrorServiceList.BorderStyle = BorderStyle.FixedSingle;
        _mirrorServiceList.SelectedIndexChanged += (_, _) => { if (_mirrorServiceList.SelectedItem is AdbService service) _wirelessEndpoint.Text = service.Endpoint; };
        left.Controls.Add(_mirrorServiceList);
        left.Resize += (_, _) =>
        {
            _mirrorStatus.Width = left.ClientSize.Width - 32;
            _mirrorDeviceList.Width = left.ClientSize.Width - 32;
            _wirelessEndpoint.Width = left.ClientSize.Width - 132;
            _wirelessCode.Left = left.ClientSize.Width - 108;
            _mirrorServiceList.Width = left.ClientSize.Width - 32;
            _mirrorServiceList.Height = Math.Max(70, left.ClientSize.Height - 379);
        };

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = BackgroundColor, Padding = new Padding(8, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 104)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = BackgroundColor, WrapContents = true, Padding = new Padding(0, 2, 0, 0) };
        var start = NewButton("Start mirroring", true); start.Width = 132; start.Click += async (_, _) => await StartMirrorAsync();
        var separate = NewButton("Open separate", false); separate.Width = 120; separate.Click += (_, _) => SetMirrorMode(true);
        var integrated = NewButton("Return here", false); integrated.Width = 100; integrated.Click += (_, _) => SetMirrorMode(false);
        var stop = NewButton("Disconnect", false); stop.Width = 90; stop.Click += async (_, _) => await StopMirrorAsync();
        var fullscreen = NewButton("Fullscreen", false); fullscreen.Width = 88; fullscreen.Click += (_, _) => ToggleMirrorFullscreen();
        toolbar.Controls.AddRange(new Control[] { start, separate, integrated, stop, fullscreen });
        _mirrorView.Dock = DockStyle.Fill; _mirrorView.BackColor = Color.Black; _mirrorView.BorderStyle = BorderStyle.FixedSingle;
        _mirrorView.Resize += (_, _) => { if (_mirrorWindow != IntPtr.Zero && !_mirrorSeparate) MirrorWindowHost.Resize(_mirrorWindow, _mirrorView); };
        right.Controls.Add(toolbar, 0, 0); right.Controls.Add(_mirrorView, 0, 1);
        layout.Controls.Add(left, 0, 0); layout.Controls.Add(right, 1, 0);
        return layout;
    }

    private void ShowAndroidGuide()
    {
        MessageBox.Show(this,
            "1. Enable Developer options (tap Build number seven times in Settings > About phone).\n" +
            "2. Enable Wireless debugging, choose Pair device with pairing code, then enter its pairing IP:port and six-digit code on the PC. USB also works if you have a cable.\n" +
            "3. Unlock the phone and accept the USB debugging authorization prompt.\n" +
            "4. Choose the authorized device and press Start mirroring.\n" +
            "5. For wireless ADB, open Developer options > Wireless debugging. Pair with the pairing IP:port and six-digit code, then Connect using the separate IP:port shown by Android.\n\n" +
            "Click inside the mirror to focus it; your PC mouse and keyboard are sent to the phone. If taps or typing are ignored on Redmi/Xiaomi, enable Developer options > USB debugging (Security settings), reboot the phone, and reconnect. Android wording varies by version. Turn debugging off when finished.",
            "Android connection guide", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenExternalLink(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, $"Could not open the official download page: {ex.Message}", "Phone Controller", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, BackColor = BackgroundColor };
        var logo = new PictureBox
        {
            Image = LoadBrandMark(),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent,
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

    private static Image LoadBrandMark()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("PhoneController.Desktop.phone-controller-logo.png")
            ?? throw new InvalidOperationException("The Phone Controller logo resource is missing.");
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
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

        var note = NewLabel("PIN expires after 5 minutes. Every phone requires desktop approval. A successful pairing consumes the PIN.", 9F, FontStyle.Regular, MutedColor);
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

        _tlsFingerprintLabel.Text = "TLS certificate fingerprint appears when the host starts.";
        _tlsFingerprintLabel.ForeColor = MutedColor;
        _tlsFingerprintLabel.Font = new Font("Consolas", 7.5F);
        _tlsFingerprintLabel.Location = new Point(22, 133);
        _tlsFingerprintLabel.Size = new Size(card.ClientSize.Width - 44, 34);
        _tlsFingerprintLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(_tlsFingerprintLabel);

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
        var copyFingerprint = NewButton("Copy TLS pin", false);
        copyFingerprint.Size = new Size(124, 36);
        copyFingerprint.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        copyFingerprint.Location = new Point(156, card.ClientSize.Height - 58);
        card.Resize += (_, _) => { copy.Top = card.ClientSize.Height - 58; copyFingerprint.Top = card.ClientSize.Height - 58; _tlsFingerprintLabel.Width = card.ClientSize.Width - 44; };
        copyFingerprint.Click += (_, _) =>
        {
            var fingerprint = _host.Snapshot.TlsFingerprint;
            if (string.IsNullOrWhiteSpace(fingerprint)) return;
            Clipboard.SetText(fingerprint);
            _activity.Text = "TLS pin copied. Use it only when adding the PC manually in the Android app.";
        };
        card.Controls.Add(copyFingerprint);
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
        _disconnectDevice.Text = "Disconnect phone";
        _disconnectDevice.Enabled = false;
        _disconnectDevice.Location = new Point(22, 220);
        _disconnectDevice.Size = new Size(150, 36);
        _disconnectDevice.FlatStyle = FlatStyle.Flat;
        _disconnectDevice.BackColor = SurfaceRaised;
        _disconnectDevice.ForeColor = TextColor;
        _disconnectDevice.Click += async (_, _) => await _host.DisconnectConnectedDeviceAsync();
        card.Controls.Add(_disconnectDevice);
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
        _gamepad.MaximumSize = new Size(card.ClientSize.Width - 152, 0);
        _gamepad.AutoSize = true;
        card.Controls.Add(_gamepad);

        var retryGamepad = NewButton("Retry", false);
        retryGamepad.Size = new Size(92, 34);
        retryGamepad.Location = new Point(card.ClientSize.Width - 114, 211);
        retryGamepad.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        retryGamepad.Click += (_, _) =>
        {
            _gamepad.Text = InputRouter.RetryGamepad();
            _gamepad.ForeColor = InputRouter.GamepadAvailable ? AccentColor : MutedColor;
            _activity.Text = InputRouter.GamepadAvailable
                ? "Virtual Xbox controller is ready."
                : "Gamepad unavailable; keyboard and mouse are still active.";
        };
        card.Resize += (_, _) => _gamepad.MaximumSize = new Size(card.ClientSize.Width - 152, 0);
        card.Controls.Add(retryGamepad);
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

    private async Task ScanMirrorDevicesAsync()
    {
        if (_mirrorBusy) return;
        _mirrorBusy = true;
        _mirrorStatus.Text = "Scanning ADB devices and wireless services…";
        try
        {
            var result = await _mirror.ScanAsync();
            _mirrorDeviceList.Items.Clear();
            foreach (var device in result.Devices) _mirrorDeviceList.Items.Add(device);
            if (_mirrorDeviceList.Items.Count > 0) _mirrorDeviceList.SelectedIndex = 0;
            _mirrorServiceList.Items.Clear();
            foreach (var service in result.Services) _mirrorServiceList.Items.Add(service);
            _mirrorStatus.Text = result.Message;
        }
        catch (Exception ex) { _mirrorStatus.Text = $"ADB scan failed: {ex.Message}"; }
        finally { _mirrorBusy = false; }
    }

    private async Task PairMirrorDeviceAsync()
    {
        if (_mirrorBusy) return;
        _mirrorBusy = true;
        try
        {
            _mirrorStatus.Text = "Pairing with Android Wireless debugging…";
            _mirrorStatus.Text = await _mirror.PairWirelessAsync(_wirelessEndpoint.Text, _wirelessCode.Text);
            _wirelessCode.Clear();
        }
        catch (Exception ex) { _mirrorStatus.Text = $"Wireless pairing failed: {ex.Message}"; }
        finally { _mirrorBusy = false; }
    }

    private async Task ConnectMirrorDeviceAsync()
    {
        if (_mirrorBusy) return;
        _mirrorBusy = true;
        try
        {
            _mirrorStatus.Text = "Connecting to the Android ADB service…";
            _mirrorStatus.Text = await _mirror.ConnectWirelessAsync(_wirelessEndpoint.Text);
        }
        catch (Exception ex) { _mirrorStatus.Text = $"Wireless connection failed: {ex.Message}"; }
        finally { _mirrorBusy = false; }
        await ScanMirrorDevicesAsync();
    }

    private async Task StartMirrorAsync()
    {
        if (_mirrorBusy) return;
        if (_mirrorDeviceList.SelectedItem is not MirrorDevice device)
        {
            _mirrorStatus.Text = "Select an authorized ADB device first. If it is unauthorized, accept the prompt on the unlocked phone and scan again.";
            return;
        }
        if (!device.State.Equals("device", StringComparison.OrdinalIgnoreCase))
        {
            _mirrorStatus.Text = $"ADB reports {device.State}. Unlock the phone, accept its debugging authorization, then scan again.";
            return;
        }
        _mirrorBusy = true;
        try
        {
            _mirrorStatus.Text = $"Starting scrcpy for {device.Model}…";
            _mirrorProcess = await _mirror.StartMirrorAsync(device.Serial);
            _mirrorWindow = await _mirror.WaitForWindowAsync(_mirrorProcess);
            _mirrorSeparate = false;
            MirrorWindowHost.Embed(_mirrorWindow, _mirrorView);
            _mirrorStatus.Text = $"Mirroring {device.Model} over {device.LinkType}. Click the phone display to focus it, then use this PC's mouse and keyboard.";
        }
        catch (Exception ex) { _mirrorStatus.Text = $"Could not start screen mirroring: {ex.Message}"; }
        finally { _mirrorBusy = false; }
    }

    private void SetMirrorMode(bool separateWindow)
    {
        if (_mirrorWindow == IntPtr.Zero) { _mirrorStatus.Text = "Start mirroring before switching the viewing mode."; return; }
        if (_mirrorFullscreen) MirrorWindowHost.SetFullscreen(_mirrorWindow, false);
        _mirrorFullscreen = false;
        if (_mirrorSeparate == separateWindow) return;
        if (separateWindow) MirrorWindowHost.OpenSeparate(_mirrorWindow);
        else MirrorWindowHost.Embed(_mirrorWindow, _mirrorView);
        _mirrorSeparate = separateWindow;
    }

    private void ToggleMirrorFullscreen()
    {
        if (_mirrorWindow == IntPtr.Zero) { _mirrorStatus.Text = "Start mirroring before opening fullscreen."; return; }
        if (_mirrorFullscreen)
        {
            MirrorWindowHost.SetFullscreen(_mirrorWindow, false);
            _mirrorFullscreen = false;
            if (_embedAfterFullscreen) { MirrorWindowHost.Embed(_mirrorWindow, _mirrorView); _mirrorSeparate = false; }
            return;
        }
        _embedAfterFullscreen = !_mirrorSeparate;
        if (!_mirrorSeparate) { MirrorWindowHost.OpenSeparate(_mirrorWindow); _mirrorSeparate = true; }
        MirrorWindowHost.SetFullscreen(_mirrorWindow, true);
        _mirrorFullscreen = true;
    }

    private async Task StopMirrorAsync()
    {
        try { await _mirror.StopAsync(); }
        catch (Exception ex) { _mirrorStatus.Text = $"Mirror stopped with an error: {ex.Message}"; }
        _mirrorWindow = IntPtr.Zero;
        _mirrorProcess = null;
        _mirrorSeparate = false;
        _mirrorFullscreen = false;
        if (!_closing) _mirrorStatus.Text = "Screen mirroring disconnected. Scan or reconnect to start again.";
    }

    private void ApplySnapshot(HostSnapshot snapshot)
    {
        if (IsDisposed) return;
        _hostBadge.Text = snapshot.IsRunning ? "HOST ACTIVE" : "STARTING";
        _hostBadge.ForeColor = snapshot.IsRunning ? AccentColor : MutedColor;
        _pinValue.Text = snapshot.PairingCode;
        _activity.Text = snapshot.ActivityMessage;
        var verifyCode = snapshot.TlsFingerprint[..Math.Min(8, snapshot.TlsFingerprint.Length)];
        _tlsFingerprintLabel.Text = $"TLS SHA-256 (verify {verifyCode}): " + string.Join(' ', Enumerable.Range(0, snapshot.TlsFingerprint.Length / 2).Select(index => snapshot.TlsFingerprint.Substring(index * 2, 2)));
        _discovery.Text = snapshot.DiscoveryMessage;
        _addresses.Text = snapshot.LocalAddresses.Count == 0
            ? "Connect this PC to Wi-Fi, then reopen the app."
            : string.Join(Environment.NewLine, snapshot.LocalAddresses);
        _deviceName.Text = snapshot.IsConnected ? snapshot.ConnectedDevice ?? "Phone connected" : "No phone connected";
        _disconnectDevice.Enabled = snapshot.IsConnected;
        _deviceDetail.Text = snapshot.IsConnected
            ? "Connected and approved for this session. The pairing PIN was consumed after approval."
            : "Your phone appears here after you approve its PIN request.";
        _gamepad.Text = snapshot.GamepadMessage;
        _gamepad.ForeColor = InputRouter.GamepadAvailable ? AccentColor : MutedColor;
    }

    private Task<bool> AskToApproveAsync(PairingRequest request)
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
                $"Device: {request.DeviceName}\nModel: {request.DeviceModel}\nNetwork address: {request.RemoteAddress}\n\nTLS verification code: {_host.Snapshot.TlsFingerprint[..8]}\n\nAllow this phone to control the keyboard, mouse and gamepad? Approve only if you recognize the device.",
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
        try { await _mirror.StopAsync(); } catch (Exception) { }
        _mirror.Dispose();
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

    private static Label NewLabel(string text, float size, FontStyle style, Color color, int left = 0, int top = 0)
    {
        var role = color == AccentColor ? ColorRole.Accent : color == MutedColor ? ColorRole.Muted : ColorRole.Text;
        var label = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
            ForeColor = color,
            BackColor = Color.Transparent,
            Location = new Point(left, top),
            AutoSize = true
        };
        label.Tag = new LabelStyle(size, style, role);
        return label;
    }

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
        button.Tag = new ButtonStyle(primary);
        button.FlatAppearance.BorderColor = primary ? AccentColor : Color.FromArgb(55, 73, 91);
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 72, 91);
        return button;
    }
}
