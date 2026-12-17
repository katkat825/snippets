using System.Runtime.InteropServices;
using System.Text;

namespace SnippetsApp;

/// <summary>
/// Watches what you type in other apps so an abbreviation (like ;sig) can turn into its snippet.
/// Only the last few characters are kept, in memory, and they're forgotten whenever the caret might
/// have moved. Nothing you type is ever saved or sent anywhere.
/// </summary>
sealed class TypeWatcher : IDisposable
{
    const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_XBUTTONDOWN = 0x20B;
    const uint LLKHF_INJECTED = 0x10;

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int bufSize, uint flags, IntPtr layout);

    readonly AbbreviationMatcher matcher;
    readonly HookProc keyProc, mouseProc;   // kept in fields so the garbage collector can't remove them
    IntPtr keyHook, mouseHook, lastWindow;
    SynchronizationContext ui;

    /// <summary>Raised on the UI thread when an abbreviation has just been typed in another app's window.</summary>
    public event Action<Snippet, string, IntPtr> Matched;

    /// <summary>While true (e.g. during an expansion), typing is ignored.</summary>
    public bool Paused { get; set; }

    public TypeWatcher(Func<IEnumerable<Snippet>> snippets)
    {
        matcher = new AbbreviationMatcher(snippets);
        keyProc = OnKey;
        mouseProc = OnMouse;
    }

    public bool Running => keyHook != IntPtr.Zero;

    public void Start()
    {
        if (Running) return;
        ui = SynchronizationContext.Current;
        var module = GetModuleHandle(null);
        keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, keyProc, module, 0);
        mouseHook = SetWindowsHookEx(WH_MOUSE_LL, mouseProc, module, 0);
    }

    public void Stop()
    {
        if (keyHook != IntPtr.Zero) UnhookWindowsHookEx(keyHook);
        if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
        keyHook = mouseHook = IntPtr.Zero;
        matcher.Reset();
    }

    public void Dispose() => Stop();

    // Windows drops hooks that take too long, so these only do quick bookkeeping;
    // the expansion itself runs afterwards via BeginInvoke-style posting.
    IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = (int)wParam;
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN) matcher.Reset();
        }
        return CallNextHookEx(mouseHook, code, wParam, lParam);
    }

    IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && ((int)wParam == WM_KEYDOWN || (int)wParam == WM_SYSKEYDOWN))
        {
            try { HandleKey(Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam)); }
            catch { matcher.Reset(); }
        }
        return CallNextHookEx(keyHook, code, wParam, lParam);
    }

    void HandleKey(KBDLLHOOKSTRUCT k)
    {
        // Our own simulated keys (backspaces and Ctrl+V while expanding) are not typing.
        if ((k.flags & LLKHF_INJECTED) != 0 && k.dwExtraInfo == PasteHelper.OwnInputMarker) return;
        if (Paused) { matcher.Reset(); return; }

        var window = GetForegroundWindow();
        if (window != lastWindow) { matcher.Reset(); lastWindow = window; }
        uint thread = GetWindowThreadProcessId(window, out uint pid);
        if (pid == (uint)Environment.ProcessId) { matcher.Reset(); return; }   // typing in Snippets itself

        var vk = (Keys)k.vkCode;
        switch (vk)
        {
            case Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.CapsLock:
            case Keys.ControlKey or Keys.LControlKey or Keys.RControlKey:
            case Keys.Menu or Keys.LMenu or Keys.RMenu:
                return;   // modifiers on their own change nothing
            case Keys.Back:
                matcher.Backspace();
                return;
            case Keys.Enter or Keys.Tab:
                matcher.Boundary();
                return;
        }

        bool ctrl = Down(Keys.ControlKey), alt = Down(Keys.Menu), win = Down(Keys.LWin) || Down(Keys.RWin);
        bool altGr = ctrl && alt;   // Ctrl+Alt types characters on many keyboard layouts
        if (win || (ctrl && !altGr) || (alt && !altGr)) { matcher.Reset(); return; }   // a shortcut, not typing

        var state = new byte[256];
        if (Down(Keys.ShiftKey)) state[(int)Keys.ShiftKey] = 0x80;
        if ((GetKeyState((int)Keys.CapsLock) & 1) != 0) state[(int)Keys.CapsLock] = 0x01;
        if (altGr) { state[(int)Keys.ControlKey] = 0x80; state[(int)Keys.Menu] = 0x80; }

        var buf = new StringBuilder(8);
        // Flag 4: don't disturb accent (dead) keys the user is in the middle of typing.
        int n = ToUnicodeEx(k.vkCode, k.scanCode, state, buf, buf.Capacity, 4, GetKeyboardLayout(thread));
        if (n < 0) return;                       // an accent key waiting for its letter
        if (n == 0) { matcher.Reset(); return; } // arrows, Home, Delete, F-keys...: the caret may have moved

        for (int i = 0; i < n; i++)
        {
            var hit = matcher.Feed(buf[i]);
            if (hit == null) continue;
            matcher.Reset();
            var typed = AbbreviationRules.Clean(hit.Abbreviation);
            var target = window;
            // Let this key reach the app first; then expand.
            ui?.Post(_ => Matched?.Invoke(hit, typed, target), null);
            return;
        }
    }

    static bool Down(Keys vk) => (GetAsyncKeyState((int)vk) & 0x8000) != 0;
}
