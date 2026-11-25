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

    const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;
    const ushort VK_CONTROL = 0x11, VK_V = 0x56;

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

    public static async Task<bool> PasteInto(IntPtr target, string text, string html, bool restoreClipboard)
    {
        if (target == IntPtr.Zero || !IsWindow(target)) return false;
        var saved = restoreClipboard ? ClipboardSnapshot.Take() : null;
        if (!Clip.SetSnippet(text, html)) return false;

        if (IsIconic(target)) ShowWindow(target, 9 /* SW_RESTORE */);
        SetForegroundWindow(target);
        for (int i = 0; i < 10 && GetForegroundWindow() != target; i++) { await Task.Delay(30); SetForegroundWindow(target); }
        if (GetForegroundWindow() != target) return false;   // snippet stays on the clipboard for a manual Ctrl+V

        await Task.Delay(60);
        SendCtrlV();

        if (saved != null)
        {
            await Task.Delay(600);   // give the app time to read the clipboard before putting yours back
            saved.Restore();
        }
        return true;
    }

    static void SendCtrlV()
    {
        INPUT Key(ushort vk, bool up) => new() { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } } };
        var inputs = new[] { Key(VK_CONTROL, false), Key(VK_V, false), Key(VK_V, true), Key(VK_CONTROL, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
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
