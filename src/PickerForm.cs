namespace SnippetsApp;

/// <summary>The main window: search, pick, paste. Also where snippets are created, edited and deleted.</summary>
class PickerForm : Form
{
    readonly SnippetStore store;
    readonly Settings settings;
    readonly RecentValues recent;
    readonly Button optionsButton;
    ContextMenuStrip optionsMenu;

    /// <summary>Shows the same menu as the tray icon from a button in the window.</summary>
    public void SetOptionsMenu(ContextMenuStrip menu)
    {
        optionsMenu = menu;
        optionsButton.Visible = menu != null;
    }
    readonly string hotkeyText;
    readonly TextBox search;
    readonly ListBox list;
    readonly TextBox preview;
    readonly HtmlEditor htmlPreview;
    readonly Label meta, status, countLabel;
    readonly Button useButton, copyButton, editButton, deleteButton;
    readonly System.Windows.Forms.Timer statusTimer = new() { Interval = 4000 };
    IntPtr target;
    string targetTitle;
    bool modalOpen, busy;
    List<Snippet> shown = new();

    public PickerForm(SnippetStore store, Settings settings, RecentValues recent, string hotkeyText)
    {
        this.store = store;
        this.settings = settings;
        this.recent = recent;
        this.hotkeyText = hotkeyText;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Snippets";
        Icon = Theme.AppIcon(new Size(32, 32));
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(860, 540);
        MinimumSize = new Size(640, 420);
        BackColor = Theme.Teal50;
        ForeColor = Theme.Ink;
        Font = Theme.Ui(10f);
        KeyPreview = true;
        ShowInTaskbar = true;

        // ---------- Header ----------
        var header = new GradientPanel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(16, 0, 16, 0) };
        var logo = new PictureBox
        {
            Image = Theme.AppIcon(new Size(48, 48)).ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(36, 36), Location = new Point(16, 14), BackColor = Color.Transparent,
        };
        var title = new Label { Text = "Snippets", Font = Theme.UiSemibold(17f), ForeColor = Color.White, AutoSize = true, Location = new Point(58, 8), BackColor = Color.Transparent };
        countLabel = new Label { ForeColor = Theme.Teal100, Font = Theme.Ui(9f), AutoSize = true, Location = new Point(61, 39), BackColor = Color.Transparent };
        var headerButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent,
            Padding = new Padding(0, 16, 0, 0),
        };
        var newButton = Theme.HeaderButton("+ New");
        var fromClipButton = Theme.HeaderButton("+ From clipboard");
        optionsButton = Theme.HeaderButton("Options ▾");
        optionsButton.Visible = false;
        optionsButton.Click += (_, _) => optionsMenu?.Show(optionsButton, new Point(0, optionsButton.Height));
        newButton.Click += (_, _) => NewSnippet(null);
        fromClipButton.Click += (_, _) => NewFromClipboard();
        headerButtons.Controls.Add(newButton);
        headerButtons.Controls.Add(fromClipButton);
        headerButtons.Controls.Add(optionsButton);
        header.Controls.Add(headerButtons);
        header.Controls.Add(logo);
        header.Controls.Add(title);
        header.Controls.Add(countLabel);

        // ---------- Footer ----------
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Color.White, Padding = new Padding(16, 0, 16, 0) };
        footer.Paint += (_, e) => { using var p = new Pen(Theme.Line); e.Graphics.DrawLine(p, 0, 0, footer.Width, 0); };
        status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted, AutoEllipsis = true };
        footer.Controls.Add(status);

        // ---------- Body ----------
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 10) };

        search = new TextBox
        {
            Dock = DockStyle.Top, Font = Theme.Ui(12.5f), BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Search snippets by name, tag or text...",
        };
        search.TextChanged += (_, _) => RefreshList();
        search.KeyDown += SearchKeyDown;

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        list = new ListBox
        {
            Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50, IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White, Margin = new Padding(0, 0, 10, 0),
        };
        list.DrawItem += DrawItem;
        list.SelectedIndexChanged += (_, _) => ShowPreview();
        list.DoubleClick += (_, _) => UseSelected(copyOnly: false);
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) { e.Handled = true; DeleteSelected(); }
        };

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0) };
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true,
            BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Ui(10.5f), Margin = new Padding(0),
            TabStop = false,
        };
        htmlPreview = new HtmlEditor(editable: false) { Dock = DockStyle.Fill, Visible = false };
        var previewHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        previewHost.Controls.Add(preview);
        previewHost.Controls.Add(htmlPreview);
        meta = new Label { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(8.5f), Margin = new Padding(0, 6, 0, 6) };
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        useButton = Theme.Button("Paste", primary: true);
        copyButton = Theme.Button("Copy");
        editButton = Theme.Button("Edit");
        deleteButton = Theme.Button("Delete", danger: true);
        useButton.Click += (_, _) => UseSelected(copyOnly: false);
        copyButton.Click += (_, _) => UseSelected(copyOnly: true);
        editButton.Click += (_, _) => EditSelected();
        deleteButton.Click += (_, _) => DeleteSelected();
        actions.Controls.AddRange(new Control[] { useButton, copyButton, editButton, deleteButton });
        right.Controls.Add(previewHost, 0, 0);
        right.Controls.Add(meta, 0, 1);
        right.Controls.Add(actions, 0, 2);

        split.Controls.Add(list, 0, 0);
        split.Controls.Add(right, 1, 0);

        body.Controls.Add(split);
        body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10 });
        body.Controls.Add(search);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
        ResumeLayout(true);

        statusTimer.Tick += (_, _) => { statusTimer.Stop(); ShowHint(); };
        Load += (_, _) => list.ItemHeight = (int)Math.Round(50 * DeviceDpi / 96.0);
        Deactivate += (_, _) =>
        {
            // In paste mode it behaves like a launcher: click away and it gets out of the way.
            if (target != IntPtr.Zero && !modalOpen && !busy) Hide();
        };
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };
    }

    // ---------- Opening ----------

    /// <summary>Opens the window. target = the window to paste into, or zero for copy-only mode.</summary>
    public void Open(IntPtr pasteTarget)
    {
        target = pasteTarget;
        targetTitle = PasteHelper.TitleOf(pasteTarget);
        search.Text = "";
        RefreshList();
        ShowHint();
        if (store.LoadProblem != null) Flash(store.LoadProblem, warn: true);

        if (!Visible)
        {
            var screen = Screen.FromPoint(Cursor.Position);
            var wa = screen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 3);
            Show();
        }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        TopMost = true;
        TopMost = false;
        Activate();
        search.Focus();
    }

    void ShowHint()
    {
        status.ForeColor = Theme.Muted;
        var mode = target != IntPtr.Zero
            ? $"Enter: paste into “{targetTitle ?? "the window you were in"}”   ·   Ctrl+Enter: copy"
            : $"Enter: copy to clipboard{(hotkeyText != null ? $"   ·   tip: press {hotkeyText} while typing anywhere to paste straight in" : "")}";
        status.Text = mode + "   ·   Ctrl+N: new   ·   Esc: close";
        useButton.Text = target != IntPtr.Zero ? "Paste" : "Copy";
        copyButton.Visible = target != IntPtr.Zero;   // in copy-only mode the main button already copies
    }

    // ---------- List ----------

    void RefreshList()
    {
        var keep = Selected?.Id;
        shown = store.Search(search.Text);
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var s in shown) list.Items.Add(s);
        list.EndUpdate();
        if (shown.Count > 0)
        {
            int idx = keep != null && search.Text.Length == 0 ? Math.Max(0, shown.FindIndex(s => s.Id == keep)) : 0;
            list.SelectedIndex = idx;
        }
        countLabel.Text = $"{store.Items.Count} saved" + (search.Text.Trim().Length > 0 ? $"  ·  {shown.Count} matching" : "");
        ShowPreview();
    }

    Snippet Selected => list.SelectedIndex >= 0 && list.SelectedIndex < shown.Count ? shown[list.SelectedIndex] : null;

    void ShowPreview()
    {
        var s = Selected;
        bool has = s != null;
        useButton.Enabled = editButton.Enabled = deleteButton.Enabled = has;
        if (!has)
        {
            preview.Text = store.Items.Count == 0
                ? "No snippets yet.\r\n\r\nClick “+ New” to write one, or copy some text and click “+ From clipboard”."
                : $"Nothing matches “{search.Text.Trim()}”.\r\n\r\nPress Ctrl+N to create a snippet named that.";
            meta.Text = "";
            htmlPreview.Visible = false;
            preview.Visible = true;
            return;
        }
        if (s.IsFormatted)
        {
            htmlPreview.SetHtml(s.Html);
            htmlPreview.Visible = true;
            preview.Visible = false;
        }
        else
        {
            preview.Text = SnippetStore.NormalizeNewlines(s.Body);
            preview.Visible = true;
            htmlPreview.Visible = false;
        }
        var parts = new List<string>();
        if (s.IsFormatted) parts.Add("Formatted");
        if (!string.IsNullOrWhiteSpace(s.Abbreviation)) parts.Add("Type " + s.Abbreviation + " anywhere");
        if (!string.IsNullOrWhiteSpace(s.Tags)) parts.Add("Tags: " + s.Tags);
        parts.Add(s.Uses == 0 ? "Never used" : $"Used {s.Uses} time{(s.Uses == 1 ? "" : "s")}, last {s.LastUsed:g}");
        var asks = Placeholders.CustomVariables(s.Body);
        if (asks.Count > 0) parts.Add("Asks for: " + string.Join(", ", asks));
        else if (Placeholders.HasAnyFillIn(s.Body)) parts.Add("Fill-ins are replaced when pasted");
        meta.Text = string.Join("   ·   ", parts);
    }

    void DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= shown.Count) return;
        var s = shown[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var bg = new SolidBrush(selected ? Theme.Teal100 : Color.White)) g.FillRectangle(bg, e.Bounds);
        using (var sep = new Pen(Theme.Teal50)) g.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        if (selected) using (var bar = new SolidBrush(Theme.Teal600)) g.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top, (int)(3 * DeviceDpi / 96.0), e.Bounds.Height);

        int pad = (int)(12 * DeviceDpi / 96.0);
        int half = e.Bounds.Height / 2;
        var top = new Rectangle(e.Bounds.Left + pad, e.Bounds.Top + 3, e.Bounds.Width - pad * 2, half - 1);
        var bottom = new Rectangle(e.Bounds.Left + pad, e.Bounds.Top + half, e.Bounds.Width - pad * 2, half - 4);
        using var bold = Theme.UiSemibold(10f);
        using var small = Theme.Ui(8.5f);
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (!string.IsNullOrWhiteSpace(s.Abbreviation))
        {
            // The abbreviation sits on the right of the name line, and the name is shortened to make room.
            var abbrSize = TextRenderer.MeasureText(g, s.Abbreviation, small, top.Size, flags);
            var abbrRect = new Rectangle(top.Right - abbrSize.Width, top.Top, abbrSize.Width, top.Height);
            TextRenderer.DrawText(g, s.Abbreviation, small, abbrRect, Theme.Teal700, flags | TextFormatFlags.Bottom | TextFormatFlags.Right);
            top.Width = Math.Max(0, top.Width - abbrSize.Width - pad / 2);
        }
        TextRenderer.DrawText(g, s.Title, bold, top, Theme.Ink, flags | TextFormatFlags.Bottom);
        TextRenderer.DrawText(g, s.PreviewLine, small, bottom, Theme.Muted, flags | TextFormatFlags.Top);
    }

    void SearchKeyDown(object sender, KeyEventArgs e)
    {
        if (shown.Count == 0) return;
        int i = list.SelectedIndex;
        switch (e.KeyCode)
        {
            case Keys.Down: list.SelectedIndex = Math.Min(shown.Count - 1, i + 1); e.Handled = true; break;
            case Keys.Up: list.SelectedIndex = Math.Max(0, i - 1); e.Handled = true; break;
            case Keys.PageDown: list.SelectedIndex = Math.Min(shown.Count - 1, i + 8); e.Handled = true; break;
            case Keys.PageUp: list.SelectedIndex = Math.Max(0, i - 8); e.Handled = true; break;
        }
    }

    // ---------- Actions ----------

    async void UseSelected(bool copyOnly)
    {
        var s = Selected;
        if (s == null || busy) return;
        busy = true;
        try
        {
            string clip = Placeholders.HasClipboard(s.Body) ? Clip.GetText() : null;
            var now = DateTime.Now;

            // Ask for the snippet's own fill-ins ({first name}, {subdomain}...), if it has any.
            Dictionary<string, string> values = null;
            var names = Placeholders.CustomVariables(s.Body);
            if (names.Count > 0)
            {
                bool pasteMode = !copyOnly && target != IntPtr.Zero;
                using var fill = new FillForm(s, names, recent, pasteMode, v => Placeholders.Expand(s.Body, now, clip, v));
                DialogResult answer;
                modalOpen = true;
                try { answer = fill.ShowDialog(this); }
                finally { modalOpen = false; }
                if (answer != DialogResult.OK) { Flash("Cancelled. Nothing was pasted."); search.Focus(); return; }
                values = fill.Values;
                if (fill.CopyOnly) copyOnly = true;
                if (settings.RememberValues) recent.Remember(values);
            }

            string text = SnippetStore.NormalizeNewlines(Placeholders.Expand(s.Body, now, clip, values));
            string html = s.IsFormatted ? Placeholders.ExpandHtml(s.Html, now, clip, values) : null;
            store.MarkUsed(s);

            if (copyOnly || target == IntPtr.Zero)
            {
                if (Clip.SetSnippet(text, html)) Flash($"✓ Copied “{s.Title}”. Paste it with Ctrl+V.");
                else Flash("Another app is holding the clipboard. Try again in a moment.", warn: true);
                return;
            }

            var into = target;
            Hide();
            bool ok = await PasteHelper.PasteInto(into, text, html, settings.RestoreClipboard);
            if (!ok)
            {
                Clip.SetSnippet(text, html);
                Open(IntPtr.Zero);
                Flash("Couldn't switch back to that window, so the snippet is on your clipboard instead. Press Ctrl+V where you want it.", warn: true);
            }
        }
        finally { busy = false; }
    }

    void NewSnippet(string body, string title = null, string html = null)
    {
        using var editor = new EditorForm(null, store.Items, body, title, html);
        modalOpen = true;
        try
        {
            if (editor.ShowDialog(this) == DialogResult.OK && editor.Result != null)
            {
                store.Add(editor.Result);
                search.Text = "";
                RefreshList();
                list.SelectedIndex = Math.Max(0, shown.FindIndex(x => x.Id == editor.Result.Id));
                Flash($"✓ Saved “{editor.Result.Title}”.");
            }
        }
        catch (Exception ex) { Flash("Couldn't save: " + ex.Message, warn: true); }
        finally { modalOpen = false; Activate(); search.Focus(); }
    }

    public void NewFromClipboard()
    {
        var text = Clip.GetText();
        var html = HtmlSupport.GetClipboardHtml();   // formatting, when what you copied has it
        if (string.IsNullOrEmpty(text) && html != null) text = HtmlSupport.ToPlainText(html);
        if (string.IsNullOrEmpty(text)) { Flash("There's no text on your clipboard. Copy something first.", warn: true); return; }
        NewSnippet(text, SnippetStore.TitleFrom(text), html);
    }

    public void NewBlank() => NewSnippet(null);

    void EditSelected()
    {
        var s = Selected;
        if (s == null) return;
        using var editor = new EditorForm(s, store.Items);
        modalOpen = true;
        try
        {
            if (editor.ShowDialog(this) == DialogResult.OK)
            {
                store.Save();
                RefreshList();
                Flash($"✓ Updated “{s.Title}”.");
            }
        }
        catch (Exception ex) { Flash("Couldn't save: " + ex.Message, warn: true); }
        finally { modalOpen = false; Activate(); search.Focus(); }
    }

    void DeleteSelected()
    {
        var s = Selected;
        if (s == null) return;
        modalOpen = true;
        var answer = MessageBox.Show(this, $"Delete “{s.Title}”?\n\nA backup of your snippets file is kept as snippets.json.bak.",
            "Snippets", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        modalOpen = false;
        if (answer != DialogResult.Yes) return;
        try
        {
            store.Remove(s);
            RefreshList();
            Flash($"Deleted “{s.Title}”.");
        }
        catch (Exception ex) { Flash("Couldn't delete: " + ex.Message, warn: true); }
    }

    void Flash(string message, bool warn = false)
    {
        status.ForeColor = warn ? Theme.Amber : Theme.Teal700;
        status.Text = message;
        statusTimer.Stop();
        statusTimer.Start();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Hide(); return true;
            case Keys.Enter when !editButton.Focused && !deleteButton.Focused: UseSelected(copyOnly: false); return true;
            case Keys.Control | Keys.Enter: UseSelected(copyOnly: true); return true;
            case Keys.Control | Keys.N: NewSnippet(null, search.Text.Trim().Length > 0 ? search.Text.Trim() : null); return true;
            case Keys.Control | Keys.Shift | Keys.N: NewFromClipboard(); return true;
            case Keys.Control | Keys.E: EditSelected(); return true;
            case Keys.Control | Keys.F: search.Focus(); search.SelectAll(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
