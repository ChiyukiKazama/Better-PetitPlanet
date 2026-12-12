namespace BetterPetitPlanet;

// Native text editing keeps selection, IME and clipboard behavior.
internal sealed class Field : Panel
{
    public readonly TextBox Editor = new() { BorderStyle = BorderStyle.None, AutoSize = true };
    readonly bool _path;
    readonly ValueSlider? _slider;

    public Field(string name, ValueSlider? slider = null)
    {
        DoubleBuffered = true;
        _slider = slider;
        _path = slider == null;
        Editor.Name = name;
        Editor.ReadOnly = _path;
        Editor.TabStop = !_path;
        Controls.Add(Editor);
        if (slider != null)
        {
            Editor.MaxLength = 6;
            Editor.Text = slider.Value.ToString();
            slider.Changed += n => Editor.Text = n.ToString();
            Editor.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar);
            Editor.KeyDown += (_, e) =>
            {
                if (e.KeyCode is not (Keys.Enter or Keys.Escape or Keys.Up or Keys.Down)) return;
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Escape) Editor.Text = slider.Value.ToString();
                if (e.KeyCode is Keys.Up or Keys.Down)
                {
                    Commit();
                    slider.Set(slider.Value + (e.KeyCode == Keys.Up ? 1 : -1));
                    Editor.SelectAll();
                }
                else slider.Focus();
            };
            Editor.Leave += (_, _) => Commit();
        }
        Editor.GotFocus += (_, _) => Theme();
        Editor.LostFocus += (_, _) => Theme();
        EnabledChanged += (_, _) => Theme();
        Resize += (_, _) => PlaceText();
    }

    public void Commit()
    {
        if (_slider == null) return;
        if (int.TryParse(Editor.Text, out var value)) _slider.Set(value);
        Editor.Text = _slider.Value.ToString();
    }

    void PlaceText()
    {
        int inset = this.Px(10);
        int right = !_path && Editor.Focused ? this.Px(31) : inset;
        Editor.SetBounds(inset, (Height - Editor.PreferredHeight) / 2, Math.Max(1, Width - inset - right), Editor.PreferredHeight);
    }

    public void Theme()
    {
        Editor.ForeColor = Enabled ? Style.Text : Style.Disabled;
        Editor.BackColor = Editor.Focused && !_path ? Style.Choose(0xffffff, 0x202122) :
            Enabled ? Style.Input : Style.Choose(0xf2f3f4, 0x333638);
        PlaceText();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_path && Editor.Focused && e.X >= Width - this.Px(30)) Editor.Clear();
        else Editor.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool editing = Editor.Focused && !_path;
        Style.Round(g, Editor.BackColor, new(1, 1, Width - 2, Height - 2), this.Px(5), Style.Rule);
        int height = editing ? this.Px(2) : 1;
        using var line = new SolidBrush(editing ? Style.Accent : Enabled ? Style.Disabled : Style.Rule);
        g.FillRectangle(line, this.Px(4), Height - height - 1, Width - this.Px(8), height);
        if (editing) Style.Symbol(this, g, "\uE711", Style.Muted, new(Width - this.Px(31), 0, this.Px(29), Height), 11);
    }
}

internal sealed class PanelView : Panel
{
    // Paint the native edit controls and the owner-drawn cards as one frame.
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
            return p;
        }
    }

    public readonly Field GamePath = new("GamePath");
    public readonly ActionButton Browse = new("\uE8B7") { Name = "Browse", Text = "浏览", AccessibleName = "选择游戏路径" };
    public readonly ActionButton Launch = new("\uE768", true) { Name = "Launch" };
    public readonly Option AutoStart = new("自动启动游戏") { Name = "AutoStart" };
    public readonly Option StartMinimized = new("自动最小化至托盘") { Name = "StartMinimized" };
    public readonly Option[] Toggles;
    public readonly ValueSlider[] Sliders;
    public readonly Field[] Numbers;

    static readonly string[] Names = ["Fps", "Fov", "Distance", "Uid", "Hints", "TopLabels"];
    static readonly string[] Titles = ["解除帧率限制", "自定义视野（FOV）", "自定义镜头距离", "隐藏 UID", "隐藏键位提示", "隐藏右上角图标文字"];
    static readonly string[] Icons = ["\uE9D9", "\uE890", "\uE8A3", "\uED1A", "\uE765", "\uE8D2"];
    static readonly string[] Units = ["FPS", "°", "%"];
    static readonly int[] Rows = [58, 160, 252, 354, 410, 466];
    public const int DesignWidth = 464, DesignHeight = 632;

    public PanelView(Settings s)
    {
        SuspendLayout();
        DoubleBuffered = true;
        GamePath.Editor.AccessibleName = "游戏路径";
        Controls.AddRange([GamePath, Browse]);
        bool[] flags = [s.Unlock, s.ChangeFov, s.ChangeDistance, s.HideUid, s.HideHints, s.HideTopLabels];
        Toggles = new Option[flags.Length];
        Sliders = [new(61, 360, s.Fps), new(Settings.MinFov, Settings.MaxFov, s.Fov),
            new(Settings.MinDistance, Settings.MaxDistance, s.Distance)];
        Numbers = new Field[Sliders.Length];
        for (int i = 0; i < flags.Length; i++)
        {
            var toggle = Toggles[i] = new Option(Titles[i], true) { Name = Names[i], Checked = flags[i] };
            Controls.Add(toggle);
            if (i >= Sliders.Length) continue;
            var slider = Sliders[i];
            slider.Name = Names[i] + "Slide";
            slider.AccessibleName = Titles[i];
            var field = Numbers[i] = new Field(Names[i] + "Value", slider);
            field.Editor.AccessibleName = Titles[i] + "数值";
            Controls.AddRange([slider, field]);
            slider.Enabled = field.Enabled = toggle.Checked;
            toggle.CheckedChanged += (_, _) => slider.Enabled = field.Enabled = toggle.Checked;
        }
        AutoStart.Checked = s.AutoStart;
        StartMinimized.Checked = s.StartMinimized;
        Controls.AddRange([AutoStart, StartMinimized, Launch]);
        ResumeLayout(false);
        Theme();
    }

    public void Theme()
    {
        BackColor = Style.Window;
        ForeColor = Style.Text;
        foreach (var control in Toggles.Cast<Control>().Concat(Sliders).Concat(Numbers)) control.BackColor = Style.Card;
        foreach (var field in Numbers.Append(GamePath)) field.Theme();
        Invalidate(true);
    }

    public Settings Read(Settings s) => s with
    {
        Unlock = Toggles[0].Checked, Fps = Sliders[0].Value,
        ChangeFov = Toggles[1].Checked, Fov = Sliders[1].Value,
        ChangeDistance = Toggles[2].Checked, Distance = Sliders[2].Value,
        HideUid = Toggles[3].Checked, HideHints = Toggles[4].Checked, HideTopLabels = Toggles[5].Checked,
        AutoStart = AutoStart.Checked, StartMinimized = StartMinimized.Checked
    };

    // All coordinates use a 96-DPI design grid. The right checkbox starts at the button midpoint.
    public void Arrange()
    {
        SuspendLayout();
        int inset = this.Px(20), right = Width - inset;
        int field = right - this.Px(158);
        GamePath.SetBounds(inset, this.Px(14), right - inset - this.Px(86), this.Px(34));
        Browse.SetBounds(right - this.Px(78), this.Px(14), this.Px(78), this.Px(34));
        for (int i = 0; i < Rows.Length; ++i)
        {
            int y = this.Px(Rows[i]);
            Toggles[i].SetBounds(right - this.Px(65), y + this.Px(i < 3 ? 6 : 10), this.Px(52), this.Px(36));
            if (i >= Sliders.Length) continue;
            Sliders[i].SetBounds(inset + this.Px(39), y + this.Px(48), field - inset - this.Px(47), this.Px(34));
            Numbers[i].SetBounds(field, y + this.Px(48), this.Px(108), this.Px(34));
        }
        AutoStart.SetBounds(inset, this.Px(530), Width / 2 - inset, this.Px(36));
        StartMinimized.SetBounds(Width / 2, this.Px(530), right - Width / 2, this.Px(36));
        Launch.SetBounds(inset, this.Px(574), Width - 2 * inset, this.Px(40));
        ResumeLayout();
        Theme();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int left = this.Px(20), right = Width - left;
        foreach (var (top, height) in new[] { (58, 92), (160, 184), (354, 168) })
            Style.Round(g, Style.Card, new(left, this.Px(top), right - left, this.Px(height)), this.Px(8), Style.Edge);
        using var line = new Pen(Style.Rule);
        foreach (int y in new[] { 252, 410, 466 }) g.DrawLine(line, left + 1, this.Px(y), right - 1, this.Px(y));
        for (int i = 0; i < Rows.Length; i++)
        {
            int y = this.Px(Rows[i]), h = this.Px(i < 3 ? 48 : 56);
            Style.Symbol(this, g, Icons[i], Style.Text, new(left + this.Px(15), y, this.Px(22), h));
            Style.Label(g, Titles[i], Font, Style.Text,
                new(left + this.Px(48), y, right - left - this.Px(120), h));
            if (i < Units.Length)
                Style.Label(g, Units[i], Font, Style.Muted, new(right - this.Px(43), y + this.Px(48), this.Px(40), this.Px(34)));
        }
    }
}
