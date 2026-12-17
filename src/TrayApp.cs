namespace SnippetsApp;

class TrayApp : ApplicationContext
{
    readonly Settings settings = Settings.Load();
    readonly SnippetStore store = new(SnippetStore.DefaultPath);
    readonly RecentValues recent = new(RecentValues.DefaultPath);
    readonly HotkeyWindow hotkeys = new();
    readonly NotifyIcon tray;
    readonly PickerForm picker;
    readonly ToolStripMenuItem restoreItem, startupItem, rememberItem, forgetItem, expandItem;
    readonly TypeWatcher watcher;
    bool expanding;
    readonly EventWaitHandle showSignal;
    readonly Control invoker = new();

    public TrayApp()
    {
        try { store.Load(); } catch { }
        invoker.CreateControl();
        _ = invoker.Handle;

        picker = new PickerForm(store, settings, recent, hotkeys.HotkeyText);
        hotkeys.Pressed += () => picker.Open(PasteHelper.CaptureTarget());

        watcher = new TypeWatcher(() => store.Items);
        watcher.Matched += Expand;

        var menu = new ContextMenuStrip { Font = Theme.Ui(9.5f), ShowImageMargin = false, ShowCheckMargin = true };
        var open = new ToolStripMenuItem("Open Snippets" + (hotkeys.HotkeyText != null ? $"    {hotkeys.HotkeyText}" : ""), null, (_, _) => picker.Open(IntPtr.Zero))
        { Font = Theme.Ui(9.5f, FontStyle.Bold) };
        var newItem = new ToolStripMenuItem("New snippet...", null, (_, _) => { picker.Open(IntPtr.Zero); picker.NewBlank(); });
        var fromClip = new ToolStripMenuItem("New snippet from clipboard...", null, (_, _) => { picker.Open(IntPtr.Zero); picker.NewFromClipboard(); });
        expandItem = new ToolStripMenuItem("Expand abbreviations as I type", null, (_, _) => { settings.ExpandAbbreviations = !settings.ExpandAbbreviations; settings.Save(); Sync(); })
        { ToolTipText = "Type a snippet's abbreviation (like ;sig) in any app and it turns into the snippet." };
        restoreItem = new ToolStripMenuItem("Put my clipboard back after pasting", null, (_, _) => { settings.RestoreClipboard = !settings.RestoreClipboard; settings.Save(); Sync(); });
        rememberItem = new ToolStripMenuItem("Remember what I fill in", null, (_, _) => { settings.RememberValues = !settings.RememberValues; settings.Save(); Sync(); });
        forgetItem = new ToolStripMenuItem("Forget remembered fill-ins", null, (_, _) => ForgetValues());
        startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => { Settings.StartWithWindows = !Settings.StartWithWindows; Sync(); });
        var folder = new ToolStripMenuItem("Open snippets folder", null, (_, _) => OpenFolder());
        menu.Items.AddRange(new ToolStripItem[]
        {
            open, newItem, fromClip, new ToolStripSeparator(), expandItem, restoreItem, rememberItem, forgetItem, startupItem, folder,
            new ToolStripSeparator(), new ToolStripMenuItem("Quit Snippets", null, (_, _) => Quit()),
        });
        menu.Opening += (_, _) => Sync();
        picker.SetOptionsMenu(menu);

        tray = new NotifyIcon
        {
            Icon = Theme.AppIcon(SystemInformation.SmallIconSize),
            Text = "Snippets" + (hotkeys.HotkeyText != null ? $": press {hotkeys.HotkeyText} to paste one" : ""),
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) picker.Open(IntPtr.Zero); };
        tray.BalloonTipClicked += (_, _) => picker.Open(IntPtr.Zero);
        Sync();

        // A second launch (e.g. double-clicking the exe again) opens the window instead of a second copy.
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        var listener = new Thread(() =>
        {
            while (true)
            {
                try { showSignal.WaitOne(); } catch { return; }
                try { invoker.BeginInvoke(new Action(() => picker.Open(IntPtr.Zero))); } catch { return; }
            }
        }) { IsBackground = true, Name = "Snippets show listener" };
        listener.Start();

        picker.Open(IntPtr.Zero);
        if (!settings.FirstRunDone)
        {
            tray.ShowBalloonTip(7000, "Snippets is in your tray",
                (hotkeys.HotkeyText != null ? $"While typing anywhere, press {hotkeys.HotkeyText}" : "Click the tray icon") +
                ", search, and press Enter to paste. Four examples are waiting for you. Try typing ;today anywhere.", ToolTipIcon.None);
            settings.FirstRunDone = true;
            settings.Save();
        }
    }

    void Sync()
    {
        expandItem.Checked = settings.ExpandAbbreviations;
        if (settings.ExpandAbbreviations) watcher.Start(); else watcher.Stop();
        restoreItem.Checked = settings.RestoreClipboard;
        rememberItem.Checked = settings.RememberValues;
        forgetItem.Enabled = recent.Count > 0;
        startupItem.Checked = Settings.StartWithWindows;
    }

    /// <summary>An abbreviation was typed in another app: replace it with its snippet.</summary>
    async void Expand(Snippet s, string typed, IntPtr target)
    {
        if (expanding || !store.Items.Contains(s)) return;
        if (PasteHelper.IsPasswordBox(target)) return;
        expanding = true;
        watcher.Paused = true;
        try
        {
            string clip = Placeholders.HasClipboard(s.Body) ? Clip.GetText() : null;
            var now = DateTime.Now;

            Dictionary<string, string> values = null;
            var names = Placeholders.CustomVariables(s.Body);
            if (names.Count > 0)
            {
                using var fill = new FillForm(s, names, recent, pasteMode: true, v => Placeholders.Expand(s.Body, now, clip, v))
                {
                    StartPosition = FormStartPosition.CenterScreen, TopMost = true, ShowInTaskbar = true,
                };
                fill.Shown += (_, _) => PasteHelper.ForceForeground(fill.Handle);
                // Cancelling leaves the abbreviation as you typed it.
                if (fill.ShowDialog() != DialogResult.OK) return;
                values = fill.Values;
                if (settings.RememberValues) recent.Remember(values);
                if (fill.CopyOnly)
                {
                    Clip.SetSnippet(SnippetStore.NormalizeNewlines(Placeholders.Expand(s.Body, now, clip, values)),
                        s.IsFormatted ? Placeholders.ExpandHtml(s.Html, now, clip, values) : null);
                    store.MarkUsed(s);
                    return;
                }
            }

            string text = SnippetStore.NormalizeNewlines(Placeholders.Expand(s.Body, now, clip, values));
            string html = s.IsFormatted ? Placeholders.ExpandHtml(s.Html, now, clip, values) : null;
            store.MarkUsed(s);
            if (!await PasteHelper.PasteInto(target, text, html, settings.RestoreClipboard, typed.Length))
            {
                Clip.SetSnippet(text, html);
                tray.ShowBalloonTip(5000, "Snippets couldn't paste there",
                    $"“{s.Title}” is on your clipboard. Press Ctrl+V where you want it.", ToolTipIcon.None);
            }
        }
        catch { }
        finally
        {
            expanding = false;
            watcher.Paused = false;
        }
    }

    void ForgetValues()
    {
        var answer = MessageBox.Show("Forget all the values you've filled in (names, subdomains and so on)?\n\nYour snippets themselves aren't affected.",
            "Snippets", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer == DialogResult.Yes) recent.Clear();
        Sync();
    }

    void OpenFolder()
    {
        try
        {
            var dir = Path.GetDirectoryName(store.FilePath)!;
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{store.FilePath}\"") { UseShellExecute = true });
        }
        catch { }
    }

    void Quit()
    {
        tray.Visible = false;
        tray.Dispose();
        hotkeys.Dispose();
        watcher.Dispose();
        picker.Dispose();
        ExitThread();
    }
}
