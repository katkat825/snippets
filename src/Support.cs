using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SnippetsApp;

static class Theme
{
    public static readonly Color Teal900 = ColorTranslator.FromHtml("#134E4A");
    public static readonly Color Teal700 = ColorTranslator.FromHtml("#0F766E");
    public static readonly Color Teal600 = ColorTranslator.FromHtml("#0D9488");
    public static readonly Color Teal500 = ColorTranslator.FromHtml("#14B8A6");
    public static readonly Color Teal200 = ColorTranslator.FromHtml("#99F6E4");
    public static readonly Color Teal100 = ColorTranslator.FromHtml("#CCFBF1");
    public static readonly Color Teal50 = ColorTranslator.FromHtml("#F0FDFA");
    public static readonly Color Ink = ColorTranslator.FromHtml("#0F172A");
    public static readonly Color Muted = ColorTranslator.FromHtml("#5B6B7A");
    public static readonly Color Line = ColorTranslator.FromHtml("#B7E4DD");
    public static readonly Color Amber = ColorTranslator.FromHtml("#B45309");
    public static readonly Color Danger = ColorTranslator.FromHtml("#B91C1C");

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);
    public static Font UiSemibold(float size) => new("Segoe UI Semibold", size);

    public static Icon AppIcon(Size size)
    {
        using var s = typeof(Theme).Assembly.GetManifestResourceStream("Snippets.ico");
        return s != null ? new Icon(s, size) : (Icon)SystemIcons.Application.Clone();
    }

    public static Button Button(string text, bool primary = false, bool danger = false)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 32),
            FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(0, 0, 6, 0),
            Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
            BackColor = primary ? Teal600 : Color.White,
            ForeColor = primary ? Color.White : danger ? Danger : Teal900,
            Font = primary ? UiSemibold(10f) : Ui(10f),
        };
        b.FlatAppearance.BorderColor = primary ? Teal600 : danger ? ColorTranslator.FromHtml("#FECACA") : Line;
        b.FlatAppearance.MouseOverBackColor = primary ? Teal700 : danger ? ColorTranslator.FromHtml("#FEF2F2") : Teal100;
        b.FlatAppearance.MouseDownBackColor = primary ? Teal900 : danger ? ColorTranslator.FromHtml("#FEE2E2") : Teal200;
        return b;
    }

    /// <summary>A button styled for the teal header bar.</summary>
    public static Button HeaderButton(string text)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 32),
            FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(6, 0, 0, 0),
            Cursor = Cursors.Hand, UseVisualStyleBackColor = false, BackColor = Color.Transparent,
            ForeColor = Color.White, Font = UiSemibold(10f),
        };
        b.FlatAppearance.BorderColor = Teal200;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(40, 255, 255, 255);
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(70, 255, 255, 255);
        return b;
    }
}

class GradientPanel : Panel
{
    public GradientPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientRectangle.Width <= 0 || ClientRectangle.Height <= 0) return;
        using var brush = new LinearGradientBrush(ClientRectangle, Theme.Teal700, Theme.Teal500, 0f);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }
}

class Settings
{
    public bool RestoreClipboard { get; set; } = true;
    public bool RememberValues { get; set; } = true;
    public bool ExpandAbbreviations { get; set; } = true;
    public bool FirstRunDone { get; set; }

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Snippets");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Opt-in only. Off unless ticked in the tray menu.</summary>
    public static bool StartWithWindows
    {
        get
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Snippets") != null; }
            catch { return false; }
        }
        set
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) k.SetValue("Snippets", $"\"{Environment.ProcessPath}\"");
                else k.DeleteValue("Snippets", false);
            }
            catch { }
        }
    }
}

/// <summary>Invisible window that owns the global shortcut.</summary>
sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;
    const uint VK_S = 0x53;
    const int Id = 1;

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public event Action Pressed;
    public string HotkeyText { get; }

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams());
        if (RegisterHotKey(Handle, Id, MOD_WIN | MOD_ALT | MOD_NOREPEAT, VK_S)) HotkeyText = "Win+Alt+S";
        else if (RegisterHotKey(Handle, Id, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_S)) HotkeyText = "Ctrl+Alt+Shift+S";
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        UnregisterHotKey(Handle, Id);
        DestroyHandle();
    }
}

/// <summary>
/// Scratch window for trying snippets out (Snippets.exe --testpad). It accepts formatted pastes like Outlook
/// does, and shows the HTML that arrived underneath so you can see exactly what was pasted.
/// </summary>
class TestPad : Form
{
    public TestPad()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Snippets test pad";
        Icon = Theme.AppIcon(new Size(32, 32));
        ClientSize = new Size(600, 540);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(60, 60);
        BackColor = Theme.Teal50;
        Font = Theme.Ui(9.5f);

        var editor = new HtmlEditor(editable: true) { Dock = DockStyle.Fill };
        var caption = new Label { Text = "WHAT ARRIVED (HTML)", Dock = DockStyle.Bottom, Height = 22, ForeColor = Theme.Teal700, Font = Theme.Ui(8.5f, FontStyle.Bold), Padding = new Padding(4, 6, 0, 0) };
        var source = new TextBox
        {
            Dock = DockStyle.Bottom, Height = 110, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9f), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, TabStop = false,
        };
        // Shows the raw "HTML Format" currently on the clipboard (use Copy in Snippets, then click Read).
        var clipCaption = new Panel { Dock = DockStyle.Bottom, Height = 30 };
        var clipLabel = new Label { Text = "ON THE CLIPBOARD (HTML Format)", AutoSize = true, Location = new Point(4, 8), ForeColor = Theme.Teal700, Font = Theme.Ui(8.5f, FontStyle.Bold) };
        var readButton = Theme.Button("Read clipboard");
        readButton.MinimumSize = new Size(0, 24);
        readButton.Location = new Point(250, 3);
        clipCaption.Controls.Add(clipLabel);
        clipCaption.Controls.Add(readButton);
        var clipSource = new TextBox
        {
            Dock = DockStyle.Bottom, Height = 90, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9f), BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, TabStop = false,
        };
        readButton.Click += (_, _) => clipSource.Text = HtmlSupport.GetClipboardHtml() ?? "(no HTML Format on the clipboard)";

        Controls.Add(editor);
        Controls.Add(caption);
        Controls.Add(source);
        Controls.Add(clipCaption);
        Controls.Add(clipSource);

        var timer = new System.Windows.Forms.Timer { Interval = 700 };
        timer.Tick += (_, _) => { var h = editor.Html; if (source.Text != h) source.Text = h; };
        timer.Start();
        FormClosed += (_, _) => timer.Dispose();
        Shown += (_, _) => editor.FocusEditor(placeCaret: true);
    }
}
