using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace BetterPetitPlanet;

internal sealed class MainForm : Form, IMessageFilter
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    readonly PanelView _view;
    readonly bool _preview;
    readonly ToolTip _tips = new();
    readonly System.Windows.Forms.Timer _save = new() { Interval = 240 };
    readonly CancellationTokenSource _closing = new();
    readonly NotifyIcon _tray;
    readonly ContextMenuStrip _menu = new();
    readonly string? _loadError;
    Settings _settings;
    Task? _session;
    bool _closed, _busy, _reporting, _startupPending = true;
    Font? _textFont;

    internal static bool IsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public MainForm(bool preview)
    {
        _preview = preview;
        try { _settings = Settings.Load(); }
        catch (Exception ex) { _settings = new(); _loadError = "配置读取失败，使用默认值 · " + ex.Message; }

        Text = $"Better Petit Planet   v{Settings.Version}{Program.TitleSuffix}";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Style.Window;

        _view = new PanelView(_settings);
        Controls.Add(_view);
        _menu.Items.Add("显示面板", null, (_, _) => RestorePanel());
        _menu.Items.Add("退出启动器", null, (_, _) => Close());
        _tray = new NotifyIcon { Icon = Icon, Text = Text, ContextMenuStrip = _menu };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) RestorePanel(); };

        _save.Tick += (_, _) => Save();
        foreach (var toggle in _view.Toggles.Append(_view.AutoStart).Append(_view.StartMinimized))
            toggle.CheckedChanged += (_, _) => Changed(immediate: true);
        for (int i = 0; i < _view.Sliders.Length; ++i)
        {
            var field = _view.Numbers[i];
            _view.Sliders[i].Changed += _ => Changed(immediate: field.Editor.Focused);
            field.Editor.Leave += (_, _) => { if (_save.Enabled) Save(); };
        }
        _view.Browse.Click += (_, _) => BrowseGame();
        _view.Launch.Click += (_, _) => LaunchGame(false);
        _tips.SetToolTip(_view.Browse, "选择 PetitPlanet.exe");
        _tips.SetToolTip(_view.Sliders[0], "61–360 FPS");
        _tips.SetToolTip(_view.Sliders[1], "垂直视野 1–179°");
        _tips.SetToolTip(_view.Sliders[2], "距离 1–1000%，100% 为原始距离");
        _tips.SetToolTip(_view.AutoStart, "下次打开启动器时启动或连接游戏");
        _tips.SetToolTip(_view.StartMinimized, "下次打开启动器时收至系统托盘，点击托盘图标恢复");
        RefreshLaunch();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        SizePanel();
        ApplyTheme();
        CenterToScreen();
        Application.AddMessageFilter(this);
    }

    void SizePanel()
    {
        SuspendLayout();
        AutoScrollPosition = Point.Empty;
        var area = Screen.FromControl(this).WorkingArea;
        int height = this.Px(PanelView.DesignHeight);
        int width = this.Px(PanelView.DesignWidth);
        int available = area.Height - (Height - ClientSize.Height);
        int extra = available < height ? SystemInformation.VerticalScrollBarWidth : 0;
        var previous = _textFont;
        _textFont = new Font("Microsoft YaHei UI", 14 * DeviceDpi / 96f, GraphicsUnit.Pixel);
        _view.Font = _textFont;
        previous?.Dispose();
        ClientSize = new Size(Math.Min(width + extra, area.Width - (Width - ClientSize.Width)), Math.Min(height, available));
        _view.Bounds = new Rectangle(0, 0, width, height);
        _view.Arrange();
        ResumeLayout();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        SizePanel();
    }

    void ApplyTheme()
    {
        BackColor = Style.Window;
        _view.Theme();
        int dark = Style.Dark ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        _menu.BackColor = Style.Card;
        _menu.ForeColor = Style.Text;
        _menu.ShowImageMargin = false;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is 0x001A or 0x031A && IsHandleCreated && _view != null && Style.Refresh()) ApplyTheme();
    }

    public bool PreFilterMessage(ref Message m)
    {
        // Blank parts of a WinForms panel don't normally take keyboard focus.
        if (m.Msg is 0x0201 or 0x0204 or 0x00A1)
        {
            foreach (var field in _view.Numbers)
                if (field.Editor.Focused && m.HWnd != field.Editor.Handle && m.HWnd != field.Handle)
                    ActiveControl = null;
        }
        return false;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        if (_view != null)
            foreach (var field in _view.Numbers)
                if (field.Editor.Focused) field.Commit();
        base.OnDeactivate(e);
    }

    protected override void SetVisibleCore(bool value)
    {
        // Application.Run requests a visible form. Keep the first HWND hidden
        // while handing off to the elevated process or starting in the tray.
        if (value && _startupPending && !_preview && _loadError == null)
        {
            _startupPending = false;
            var args = Environment.GetCommandLineArgs();
            bool continuation = args.Contains("--play") && IsAdmin();
            bool tray = continuation ? args.Contains("--tray") : _settings.StartMinimized;
            bool play = continuation || _settings.AutoStart;
            if (tray || play)
            {
                _ = Handle;
                BeginInvoke(() =>
                {
                    if (_closed) return;
                    if (!play) HideToTray();
                    else if (!File.Exists(_settings.Game)) Report("请先选择 PetitPlanet.exe");
                    else LaunchGame(tray);
                });
                return;
            }
        }
        base.SetVisibleCore(value);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_loadError != null) Report(_loadError);
    }

    void HideToTray()
    {
        if (_closed) return;
        if (_tray.Icon == null) { RestorePanel(); return; }
        _tray.Visible = true;
        if (Visible) Hide();
    }

    void RestorePanel()
    {
        if (_closed || Visible) return;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        _tray.Visible = false;
    }

    void RefreshLaunch()
    {
        bool found = File.Exists(_settings.Game);
        _view.GamePath.Editor.Text = found ? _settings.Game : "";
        _view.GamePath.Editor.PlaceholderText = "请选择 PetitPlanet.exe";
        _tips.SetToolTip(_view.GamePath.Editor, _settings.Game);
        _view.Launch.Enabled = found && !_busy;
        _view.Launch.Text = _preview ? "界面预览" : GameSession.Running(_settings.Game) ? "连接游戏" : "启动游戏";
    }

    void Changed(bool immediate)
    {
        if (_closed) return;
        Volatile.Write(ref _settings, _view.Read(_settings));
        _save.Stop();
        if (immediate) Save();
        else _save.Start();
    }

    bool Save()
    {
        _save.Stop();
        if (_preview) return true;
        try { _settings.Save(); return true; }
        catch (Exception ex) { Report("无法保存设置 · " + ex.Message); return false; }
    }

    void BrowseGame()
    {
        using var picker = new OpenFileDialog
        {
            Title = "选择 PetitPlanet.exe",
            Filter = "PetitPlanet.exe|PetitPlanet.exe|应用程序 (*.exe)|*.exe",
            InitialDirectory = Path.GetDirectoryName(_settings.Game),
            RestoreDirectory = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        if (!Path.GetFileName(picker.FileName).Equals("PetitPlanet.exe", StringComparison.OrdinalIgnoreCase))
        {
            Report("请选择 PetitPlanet.exe");
            return;
        }
        _settings = _settings with { Game = picker.FileName };
        RefreshLaunch();
        Save();
    }

    void Report(string message)
    {
        if (_closed || _reporting) return;
        _reporting = true;
        try
        {
            RestorePanel();
            MessageBox.Show(this, message, "Better Petit Planet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _reporting = false; }
    }

    async void LaunchGame(bool tray)
    {
        if (_preview || _busy || !Save()) return;
        _view.Launch.Enabled = _view.Browse.Enabled = false;
        _busy = true;
        _view.Launch.Text = "正在准备";
        string? error = null;
        try
        {
            string path = _settings.Game;
            await Task.Run(() => GameBuild.Verify(path), _closing.Token);
            if (_closed) return;
            if (!IsAdmin())
            {
                if (!Save()) return;
                using var elevated = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, tray ? "--play --tray" : "--play")
                    { UseShellExecute = true, Verb = "runas" });
                if (elevated != null) Close();
                return;
            }
            var ui = SynchronizationContext.Current!;
            _session = Task.Run(() => GameSession.Run(path, () => Volatile.Read(ref _settings),
                () => ui.Post(_ =>
                {
                    if (!_busy || _closed) return;
                    _view.Launch.Text = "游戏运行中";
                    if (tray) HideToTray();
                    else RestorePanel();
                }, null), _closing.Token));
            await _session;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Exception ex) { error = ex.Message; }
        finally
        {
            if (!_closed)
            {
                _busy = false;
                _view.Browse.Enabled = true;
                RefreshLaunch();
                if (!Visible && !_tray.Visible) RestorePanel();
                if (error != null) Report(error);
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Application.RemoveMessageFilter(this);
        foreach (var field in _view.Numbers)
            if (field.Editor.Focused) field.Commit();
        if (_save.Enabled) Save();
        _closed = true;
        _tray.Visible = false;
        _closing.Cancel();
        if (_session != null)
            try { _session.Wait(2000); } catch (AggregateException) { }
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _save.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _tips.Dispose();
            _textFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
