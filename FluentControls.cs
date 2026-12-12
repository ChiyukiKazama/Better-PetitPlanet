using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace BetterPetitPlanet;

internal static class Style
{
    internal static bool Dark { get; private set; } = ReadDark();
    internal static Color Choose(int day, int night) => Color.FromArgb((Dark ? night : day) | unchecked((int)0xff000000));
    internal static Color Window => Choose(0xf3f5f8, 0x202325);
    internal static Color Card => Choose(0xfdfdfe, 0x2b2e30);
    internal static Color Edge => Choose(0xdedfe2, 0x1b1d1f);
    internal static Color Rule => Choose(0xe9e9ea, 0x3b3e40);
    internal static Color Text => Choose(0x18191a, 0xf6f6f6);
    internal static Color Muted => Choose(0x57595d, 0xc4c6c7);
    internal static Color Disabled => Choose(0x92969b, 0x85898c);
    internal static Color Input => Choose(0xffffff, 0x35393b);
    internal static Color Accent => Choose(0x0067b8, 0x55c2ff);
    internal static Color OnAccent => Choose(0xffffff, 0x092131);

    static bool ReadDark() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "AppsUseLightTheme", 1) is 0;

    public static bool Refresh()
    {
        bool previous = Dark;
        Dark = ReadDark();
        return Dark != previous;
    }

    internal static int Px(this Control control, int value) => (int)Math.Round(value * control.DeviceDpi / 96d);
    internal static void Round(Graphics g, Color color, Rectangle rect, int radius, Color? edge = null)
    {
        int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (d <= 0) return;
        using var path = new GraphicsPath();
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(brush, path);
        if (edge is Color stroke)
        {
            using var pen = new Pen(stroke);
            g.DrawPath(pen, path);
        }
    }

    internal static void Label(Graphics g, string caption, Font font, Color color, Rectangle box, bool center = false)
    {
        TextRenderer.DrawText(g, caption, font, box, color, TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
    }

    internal static void Symbol(Control owner, Graphics g, string icon, Color color, Rectangle box, int size = 17)
    {
        using var glyph = new Font(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", owner.Px(size), GraphicsUnit.Pixel);
        Label(g, icon, glyph, color, box, true);
    }

    internal static void FocusRing(Control control, Graphics g) =>
        ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(control.ClientRectangle, -1, -1), Text, control.BackColor);
}

internal sealed class ActionButton : Button
{
    readonly string _icon;
    readonly bool _primary;
    bool _hover, _down;

    public ActionButton(string icon, bool primary = false)
    {
        _icon = icon;
        _primary = primary;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Color fill = _primary ? Style.Accent : Style.Input;
        if (!Enabled) fill = Style.Choose(0xe7e8ea, 0x373a3d);
        else if (_down) fill = ControlPaint.Dark(fill, .1f);
        else if (_hover) fill = ControlPaint.Light(fill, .12f);
        Color ink = !Enabled ? Style.Disabled : _primary ? Style.OnAccent : Style.Text;
        Style.Round(g, fill, new Rectangle(1, 1, Width - 2, Height - 2), this.Px(5), _primary ? null : Style.Edge);
        int w = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        int x = (Width - w - this.Px(24)) / 2;
        Style.Symbol(this, g, _icon, ink, new(x, 0, this.Px(17), Height), 15);
        Style.Label(g, Text, Font, ink, new(x + this.Px(24), 0, w + 2, Height));
        if (Focused && ShowFocusCues) Style.FocusRing(this, g);
    }
}

internal sealed class Option : CheckBox
{
    readonly bool _switch;
    bool _hover;

    public Option(string caption, bool toggle = false)
    {
        _switch = toggle;
        AccessibleName = caption;
        Text = toggle ? "" : caption;
        AutoSize = false;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int size = this.Px(20), w = _switch ? this.Px(40) : size;
        int x = _switch ? (Width - w) / 2 : 1;
        int y = (Height - size) / 2;
        var ink = Checked ? Style.OnAccent : Style.Muted;
        var fill = Checked ? Style.Accent : Style.Choose(0xf5f5f5, 0x26292b);
        if (_hover) fill = Style.Dark ? ControlPaint.Light(fill, .12f) : ControlPaint.Dark(fill, .04f);
        Style.Round(g, fill, new(x, y, w, size), _switch ? size / 2 : this.Px(4), Checked ? null : Style.Muted);
        if (_switch)
        {
            int d = this.Px(_hover ? 14 : 12), margin = (size - d) / 2;
            using var brush = new SolidBrush(ink);
            g.FillEllipse(brush, x + (Checked ? w - margin - d : margin), y + margin, d, d);
        }
        else
        {
            if (Checked) Style.Symbol(this, g, "\uE73E", ink, new(x, y, size, size), 14);
            Style.Label(g, Text, Font, Style.Text, new(this.Px(29), 0, Width - this.Px(29), Height));
        }
        if (Focused && ShowFocusCues) Style.FocusRing(this, g);
    }
}

internal sealed class ValueSlider : Control
{
    readonly int _min, _max;
    bool _hover;
    int _value;
    public int Value => _value;
    public event Action<int>? Changed;

    public ValueSlider(int min, int max, int value)
    {
        _min = min;
        _max = max;
        _value = value;
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Slider;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    public void Set(int value)
    {
        value = Math.Clamp(value, _min, _max);
        if (_value == value) return;
        _value = value;
        Invalidate();
        Changed?.Invoke(value);
    }

    int MarginX => this.Px(10);
    void Drag(int x) => Set(_min + (int)Math.Round((x - MarginX) * (double)(_max - _min) / Math.Max(1, Width - 2 * MarginX)));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        Drag(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) Drag(e.X);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down
        or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int? value = e.KeyCode switch
        {
            Keys.Left or Keys.Down => Value - 1,
            Keys.Right or Keys.Up => Value + 1,
            Keys.Home => _min, Keys.End => _max,
            Keys.PageUp => Value + 10, Keys.PageDown => Value - 10,
            _ => null
        };
        if (value.HasValue) { Set(value.Value); e.Handled = true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int x = MarginX, length = Width - 2 * x, y = Height / 2;
        int progress = (int)Math.Round(length * (double)(Value - _min) / (_max - _min));
        int thick = this.Px(4), mid = x + progress;
        var active = Enabled ? Style.Accent : Style.Disabled;
        Style.Round(g, Enabled ? Style.Muted : Style.Choose(0xd0d0d0, 0x505356),
            new(x, y - thick / 2, length, thick), thick / 2);
        Style.Round(g, active, new(x, y - thick / 2, progress, thick), thick / 2);
        int radius = this.Px(10), dot = this.Px(Enabled && _hover ? 7 : 5);
        using var rim = new SolidBrush(Style.Choose(0xffffff, 0x47494b));
        using var brush = new SolidBrush(active);
        using var edge = new Pen(Style.Choose(0xd9d9d9, 0x383838));
        g.FillEllipse(rim, mid - radius, y - radius, radius * 2, radius * 2);
        g.DrawEllipse(edge, mid - radius, y - radius, radius * 2, radius * 2);
        g.FillEllipse(brush, mid - dot, y - dot, dot * 2, dot * 2);
        if (Focused && ShowFocusCues) Style.FocusRing(this, g);
    }
}
