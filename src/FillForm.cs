namespace SnippetsApp;

/// <summary>
/// Asks for a snippet's own fill-ins ({first name}, {subdomain}...) right before pasting,
/// with your recent answers one click away and a live preview of the finished text.
/// </summary>
class FillForm : Form
{
    readonly List<(string Key, ComboBox Box)> fields = new();
    readonly TextBox preview;
    readonly Func<IReadOnlyDictionary<string, string>, string> render;
    readonly bool pasteMode;

    public Dictionary<string, string> Values { get; } = new();
    public bool CopyOnly { get; private set; }

    public FillForm(Snippet snippet, List<string> names, RecentValues recent, bool pasteMode,
                    Func<IReadOnlyDictionary<string, string>, string> render)
    {
        this.render = render;
        this.pasteMode = pasteMode;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Fill in: " + snippet.Title;
        Icon = Theme.AppIcon(new Size(32, 32));
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Teal50;
        ForeColor = Theme.Ink;
        Font = Theme.Ui(10f);
        KeyPreview = true;
        int rowsHeight = Math.Min(names.Count, 8) * 44;
        ClientSize = new Size(580, 300 + rowsHeight);
        MinimumSize = new Size(460, 260 + Math.Min(rowsHeight, 132));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18, 14, 18, 14) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // heading
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // fields
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // preview caption
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // preview
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // buttons

        var heading = new Label
        {
            Text = "Fill in the blanks", Font = Theme.UiSemibold(12f), ForeColor = Theme.Teal900,
            AutoSize = true, Margin = new Padding(0, 0, 0, 8),
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0), AutoScroll = names.Count > 8,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (names.Count > 8) { grid.AutoSize = false; grid.Height = rowsHeight; }

        foreach (var name in names)
        {
            var key = Placeholders.Key(name);
            var label = new Label
            {
                Text = name, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Teal900,
                Font = Theme.UiSemibold(10f), Margin = new Padding(0, 4, 14, 4),
            };
            var box = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Fill, Font = Theme.Ui(10.5f),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems,
                Margin = new Padding(0, 4, 0, 4), FlatStyle = FlatStyle.System,
            };
            var history = recent.Get(key);
            foreach (var v in history) box.Items.Add(v);
            box.Text = history.Count > 0 ? history[0] : "";
            // Shift+Delete on a highlighted suggestion forgets it (like browsers and Outlook do).
            box.KeyDown += (_, e) =>
            {
                if (!(e.Shift && e.KeyCode == Keys.Delete) || !box.DroppedDown || box.SelectedIndex < 0) return;
                int index = box.SelectedIndex;
                var value = box.Items[index] as string;
                e.Handled = e.SuppressKeyPress = true;
                recent.Forget(key, value);
                // Close the list before changing it; removing the last item from an open list crashes the control.
                box.DroppedDown = false;
                BeginInvoke(new Action(() =>
                {
                    box.SelectedIndex = -1;
                    if (index < box.Items.Count) box.Items.RemoveAt(index);
                    box.Text = "";
                    UpdatePreview();
                }));
            };
            box.TextChanged += (_, _) => UpdatePreview();
            box.SelectedIndexChanged += (_, _) => UpdatePreview();
            grid.Controls.Add(label);
            grid.Controls.Add(box);
            fields.Add((key, box));
        }

        var previewCaption = new Label
        {
            Text = names.Any(n => recent.Get(Placeholders.Key(n)).Count > 0)
                ? "PREVIEW        (tip: open a drop-down and press Shift+Delete to forget a remembered answer)"
                : "PREVIEW", AutoSize = true, ForeColor = Theme.Teal700, Font = Theme.Ui(8.5f, FontStyle.Bold),
            Margin = new Padding(0, 12, 0, 4),
        };
        preview = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true,
            BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Ui(10f), TabStop = false,
            Margin = new Padding(0),
        };

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            Margin = new Padding(0, 12, 0, 0),
        };
        var primary = Theme.Button(pasteMode ? "Paste  (Enter)" : "Copy  (Enter)", primary: true);
        primary.Margin = new Padding(6, 0, 0, 0);
        primary.Click += (_, _) => Finish(copyOnly: !pasteMode);
        buttons.Controls.Add(primary);
        if (pasteMode)
        {
            var copy = Theme.Button("Copy instead");
            copy.Margin = new Padding(6, 0, 0, 0);
            copy.Click += (_, _) => Finish(copyOnly: true);
            buttons.Controls.Add(copy);
        }
        var cancel = Theme.Button("Cancel");
        cancel.Margin = new Padding(6, 0, 0, 0);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        buttons.Controls.Add(cancel);
        CancelButton = cancel;

        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        layout.Controls.Add(previewCaption, 0, 2);
        layout.Controls.Add(preview, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);
        ResumeLayout(true);

        UpdatePreview();
        Shown += (_, _) =>
        {
            // Start in the first blank field; if everything is pre-filled, start at the top with it selected.
            var first = fields.FirstOrDefault(f => f.Box.Text.Length == 0).Box ?? fields.FirstOrDefault().Box;
            if (first == null) return;
            first.Focus();
            first.SelectAll();
        };
    }

    Dictionary<string, string> Current() => fields.ToDictionary(f => f.Key, f => f.Box.Text);

    void UpdatePreview() => preview.Text = SnippetStore.NormalizeNewlines(render(Current()));

    void Finish(bool copyOnly)
    {
        foreach (var (key, box) in fields) Values[key] = box.Text;
        CopyOnly = copyOnly;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool dropped = fields.Any(f => f.Box.DroppedDown);
        if (keyData == Keys.Enter && !dropped) { Finish(copyOnly: !pasteMode); return true; }
        if (keyData == (Keys.Control | Keys.Enter)) { Finish(copyOnly: true); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
