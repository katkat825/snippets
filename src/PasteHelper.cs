using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Text;

namespace SnippetsApp;

/// <summary>Remembers which window you were in, then pastes text there with a simulated Ctrl+V.</summary>
static class PasteHelper
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public int left, top, right, bottom;
    }

    const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;
    const ushort VK_CONTROL = 0x11, VK_V = 0x56, VK_BACK = 0x08;

    /// <summary>Tags the keys Snippets itself sends, so the abbreviation watcher can tell them from your typing.</summary>
    public static readonly IntPtr OwnInputMarker = new(0x534E4950); // "SNIP"

    /// <summary>The window you were typing in when you pressed the shortcut, or zero if it isn't somewhere we can paste.</summary>
    public static IntPtr CaptureTarget()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return IntPtr.Zero;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == (uint)Environment.ProcessId) return IntPtr.Zero;
        var cls = new StringBuilder(256);
        GetClassName(h, cls, cls.Capacity);
        var c = cls.ToString();
        if (c is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "NotifyIconOverflowWindow") return IntPtr.Zero;
        return h;
    }

    public static string TitleOf(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, sb.Capacity);
        var t = sb.ToString().Trim();
        return t.Length == 0 ? null : t.Length > 60 ? t[..57] + "..." : t;
    }

    /// <param name="backspaces">How many typed characters to erase first (the abbreviation being replaced).</param>
    public static async Task<bool> PasteInto(IntPtr target, string text, string html, bool restoreClipboard, int backspaces = 0)
    {
        if (target == IntPtr.Zero || !IsWindow(target)) return false;
        var saved = restoreClipboard ? ClipboardSnapshot.Take() : null;
        if (!Clip.SetSnippet(text, html)) return false;

        if (IsIconic(target)) ShowWindow(target, 9 /* SW_RESTORE */);
        SetForegroundWindow(target);
        for (int i = 0; i < 10 && GetForegroundWindow() != target; i++) { await Task.Delay(30); SetForegroundWindow(target); }
        if (GetForegroundWindow() != target) return false;   // snippet stays on the clipboard for a manual Ctrl+V

        await Task.Delay(60);
        if (backspaces > 0) { SendBackspaces(backspaces); await Task.Delay(40); }
        SendCtrlV();

        if (saved != null)
        {
            await Task.Delay(600);   // give the app time to read the clipboard before putting yours back
            saved.Restore();
        }
        return true;
    }

    static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = OwnInputMarker } },
    };

    static void SendCtrlV()
    {
        var inputs = new[] { Key(VK_CONTROL, false), Key(VK_V, false), Key(VK_V, true), Key(VK_CONTROL, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    static void SendBackspaces(int count)
    {
        var inputs = new List<INPUT>();
        for (int i = 0; i < count; i++) { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Brings one of our windows to the front while you're typing in another app. Windows normally refuses
    /// that unless the app just got your input, so we briefly share input state with the app you're in.
    /// </summary>
    public static void ForceForeground(IntPtr ours)
    {
        var fg = GetForegroundWindow();
        if (fg == ours) return;
        uint fgThread = GetWindowThreadProcessId(fg, out _), me = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try { SetForegroundWindow(ours); }
        finally { if (attached) AttachThreadInput(me, fgThread, false); }
    }

    /// <summary>True when the focused box in that window is a classic Windows password box.</summary>
    public static bool IsPasswordBox(IntPtr window)
    {
        uint thread = GetWindowThreadProcessId(window, out _);
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(thread, ref info) || info.hwndFocus == IntPtr.Zero) return false;
        const int GWL_STYLE = -16, ES_PASSWORD = 0x20;
        var cls = new StringBuilder(64);
        GetClassName(info.hwndFocus, cls, cls.Capacity);
        return cls.ToString().Contains("Edit", StringComparison.OrdinalIgnoreCase)
            && (GetWindowLong(info.hwndFocus, GWL_STYLE) & ES_PASSWORD) != 0;
    }
}

static class Clip
{
    public static string GetText()
    {
        for (int i = 0; i < 6; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (ExternalException) { Thread.Sleep(40); }
        }
        return null;
    }

    /// <summary>Puts a snippet on the clipboard: plain text always, plus "HTML Format" when it's formatted.</summary>
    public static bool SetSnippet(string text, string html)
    {
        if (string.IsNullOrEmpty(html)) return SetText(text);
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text ?? "");
            data.SetData(DataFormats.Html, new MemoryStream(HtmlSupport.BuildCfHtml(html)));
            Clipboard.SetDataObject(data, true, 8, 50);
            return true;
        }
        catch (ExternalException) { return false; }
    }

    public static bool SetText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), true, 8, 50);
            return true;
        }
        catch (ExternalException) { return false; }
    }
}

/// <summary>Copy of what was on the clipboard (text, formatted text, image or files) so it can be put back.</summary>
class ClipboardSnapshot
{
    string text, html, rtf;
    Image image;
    StringCollection files;

    public static ClipboardSnapshot Take()
    {
        var s = new ClipboardSnapshot();
        try
        {
            if (Clipboard.ContainsText()) s.text = Clipboard.GetText();
            if (Clipboard.ContainsText(TextDataFormat.Html)) s.html = Clipboard.GetText(TextDataFormat.Html);
            if (Clipboard.ContainsText(TextDataFormat.Rtf)) s.rtf = Clipboard.GetText(TextDataFormat.Rtf);
            if (Clipboard.ContainsImage()) s.image = Clipboard.GetImage();
            if (Clipboard.ContainsFileDropList()) s.files = Clipboard.GetFileDropList();
        }
        catch { }
        return s;
    }

    public bool IsEmpty => text == null && html == null && rtf == null && image == null && files == null;

    public void Restore()
    {
        if (IsEmpty) return;
        try
        {
            var data = new DataObject();
            if (text != null) data.SetText(text, TextDataFormat.UnicodeText);
            if (html != null) data.SetText(html, TextDataFormat.Html);
            if (rtf != null) data.SetText(rtf, TextDataFormat.Rtf);
            if (image != null) data.SetImage(image);
            if (files != null) data.SetFileDropList(files);
            Clipboard.SetDataObject(data, true, 8, 50);
        }
        catch { }
    }
}
