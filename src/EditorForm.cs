using System.Text.RegularExpressions;

namespace SnippetsApp;

/// <summary>Create or edit one snippet, as plain text or formatted (bold, links, bullets...).</summary>
class EditorForm : Form
{
    readonly TextBox titleBox, tagsBox, abbrBox, bodyBox;
    readonly HtmlEditor htmlBox;
    readonly CheckBox formattedBox;
    readonly Label warning, asks;
    readonly System.Windows.Forms.Timer asksTimer = new() { Interval = 600 };
    readonly Snippet editing;
    readonly List<Snippet> others;
    bool normalizing, switching;
    public Snippet Result { get; private set; }

    bool Formatted => formattedBox.Checked;

    public EditorForm(Snippet existing, IEnumerable<Snippet> allSnippets, string initialBody = null, string initialTitle = null, string initialHtml = null)
    {
        editing = existing;
        others = (allSnippets ?? Enumerable.Empty<Snippet>()).Where(s => s != existing).ToList();
        // New blank snippets start formatted; copied text keeps formatting if it had any.
        bool startFormatted = existing != null ? existing.IsFormatted : (initialHtml != null || initialBody == null);
        string startHtml = existing?.Html ?? initialHtml ?? (startFormatted && initialBody != null ? HtmlSupport.FromPlainText(initialBody) : "");

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = existing == null ? "New snippet" : "Edit snippet";
        Icon = Theme.AppIcon(new Size(32, 32));
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(680, 620);
        MinimumSize = new Size(520, 500);
        BackColor = Theme.Teal50;
        ForeColor = Theme.Ink;
        Font = Theme.Ui(10f);
        ShowInTaskbar = false;
        MinimizeBox = false;
        KeyPreview = true;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 11, Padding = new Padding(18, 14, 18, 14) };
        for (int i = 0; i < 11; i++) layout.RowStyles.Add(new RowStyle(i == 7 ? SizeType.Percent : SizeType.AutoSize, 100));

        Label Caption(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.Teal700, Font = Theme.Ui(8.5f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 2) };

        titleBox = new TextBox { Dock = DockStyle.Fill, Font = Theme.Ui(11f), BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "e.g. Ticket closed: thanks", Text = existing?.Title ?? initialTitle ?? "" };
        tagsBox = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "optional, e.g. support, email (extra words to search by)", Text = existing?.Tags ?? "" };
        abbrBox = new TextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, MaxLength = AbbreviationRules.MaxLength,
            PlaceholderText = "optional, e.g. ;sig  (type it anywhere and it turns into this snippet)", Text = existing?.Abbreviation ?? "",
        };

        bodyBox = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Vertical,
            Font = Theme.Ui(10.5f), BorderStyle = BorderStyle.FixedSingle, MaxLength = int.MaxValue, WordWrap = true,
            Text = SnippetStore.NormalizeNewlines(existing?.Body ?? initialBody ?? ""), Visible = !startFormatted,
        };
        htmlBox = new HtmlEditor(editable: true) { Dock = DockStyle.Fill, Visible = startFormatted };
        htmlBox.SetHtml(startHtml);
        htmlBox.SaveRequested += TrySave;
        htmlBox.CancelRequested += () => { DialogResult = DialogResult.Cancel; Close(); };
        var bodyHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        bodyHost.Controls.Add(bodyBox);
        bodyHost.Controls.Add(htmlBox);

        var bodyHeader = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 2) };
        var bodyCaption = Caption("TEXT TO PASTE");
        bodyCaption.Margin = new Padding(0, 8, 10, 0);
        var insert = Theme.Button("Insert a fill-in ▾");
        insert.MinimumSize = new Size(0, 28);
        var menu = new ContextMenuStrip { Font = Theme.Ui(9.5f) };
        menu.Items.Add(new ToolStripMenuItem("Your own fill-in, like {first name} or {subdomain}...", null, (_, _) => InsertCustom())
            { Font = Theme.Ui(9.5f, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        foreach (var (token, desc) in Placeholders.All)
            menu.Items.Add($"{token}   {desc}", null, (_, _) => InsertToken(token));
        insert.Click += (_, _) => menu.Show(insert, new Point(0, insert.Height));
        formattedBox = new CheckBox
        {
            Text = "Keep formatting (bold, links, bullets)", AutoSize = true, Checked = startFormatted,
            ForeColor = Theme.Teal900, Margin = new Padding(14, 7, 0, 0),
        };
        formattedBox.CheckedChanged += (_, _) => SwitchMode();
        bodyHeader.Controls.Add(bodyCaption);
        bodyHeader.Controls.Add(insert);
        bodyHeader.Controls.Add(formattedBox);

        warning = new Label { AutoSize = true, ForeColor = Theme.Amber, Margin = new Padding(0, 6, 0, 0), Text = "" };
        asks = new Label { AutoSize = true, ForeColor = Theme.Teal700, Margin = new Padding(0, 6, 0, 0), Font = Theme.Ui(9f) };
        bodyBox.TextChanged += (_, _) => { NormalizeBody(); UpdateAsks(); };
        asksTimer.Tick += (_, _) => { if (Formatted) UpdateAsks(); };
        asksTimer.Start();
        FormClosed += (_, _) => asksTimer.Dispose();
        UpdateAsks();

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
        var save = Theme.Button("Save  (Ctrl+S)", primary: true);
        var cancel = Theme.Button("Cancel");
        save.Margin = new Padding(6, 0, 0, 0);
        cancel.Margin = new Padding(6, 0, 0, 0);
        save.Click += (_, _) => TrySave();
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        CancelButton = cancel;

        layout.Controls.Add(Caption("NAME"), 0, 0);
        layout.Controls.Add(titleBox, 0, 1);
        layout.Controls.Add(Caption("TAGS"), 0, 2);
        layout.Controls.Add(tagsBox, 0, 3);
        layout.Controls.Add(Caption("ABBREVIATION"), 0, 4);
        layout.Controls.Add(abbrBox, 0, 5);
        layout.Controls.Add(bodyHeader, 0, 6);
        layout.Controls.Add(bodyHost, 0, 7);
        layout.Controls.Add(asks, 0, 8);
        layout.Controls.Add(warning, 0, 9);
        layout.Controls.Add(buttons, 0, 10);
        Controls.Add(layout);
        ResumeLayout(true);

        Shown += (_, _) =>
        {
            bool emptyBody = Formatted ? string.IsNullOrWhiteSpace(HtmlSupport.ToPlainText(startHtml)) : string.IsNullOrWhiteSpace(bodyBox.Text);
            if (emptyBody) { if (Formatted) htmlBox.FocusEditor(placeCaret: true); else bodyBox.Focus(); }
            else titleBox.Focus();
            titleBox.SelectAll();
        };
    }

    string CurrentPlainText() => Formatted ? SnippetStore.NormalizeNewlines(htmlBox.PlainText ?? "").TrimEnd() : bodyBox.Text;

    void SwitchMode()
    {
        if (switching) return;
        switching = true;
        try
        {
            if (Formatted)
            {
                htmlBox.SetHtml(HtmlSupport.FromPlainText(bodyBox.Text));
                bodyBox.Visible = false;
                htmlBox.Visible = true;
                htmlBox.FocusEditor(placeCaret: true);
            }
            else
            {
                var plain = SnippetStore.NormalizeNewlines(htmlBox.PlainText ?? "").TrimEnd();
                bool hadFormatting = Regex.IsMatch(htmlBox.Html ?? "", @"<(b|strong|i|em|u|a|ul|ol|li|span|font|table|img)\b", RegexOptions.IgnoreCase);
                if (hadFormatting && MessageBox.Show(this, "Switch to plain text? Bold, links, bullets and other formatting will be removed.",
                        "Snippets", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    formattedBox.Checked = true;
                    return;
                }
                bodyBox.Text = plain;
                htmlBox.Visible = false;
                bodyBox.Visible = true;
                bodyBox.Focus();
            }
            UpdateAsks();
        }
        finally { switching = false; }
    }

    /// <summary>Text pasted in from browsers and code editors uses bare line feeds, which this box won't show as new lines.</summary>
    void NormalizeBody()
    {
        if (normalizing) return;
        var t = bodyBox.Text;
        if (!Regex.IsMatch(t, "(?<!\\r)\\n|\\r(?!\\n)")) return;
        normalizing = true;
        int caret = Math.Min(bodyBox.SelectionStart, t.Length);
        int newCaret = SnippetStore.NormalizeNewlines(t[..caret]).Length;
        bodyBox.Text = SnippetStore.NormalizeNewlines(t);
        bodyBox.SelectionStart = newCaret;
        bodyBox.SelectionLength = 0;
        normalizing = false;
    }

    void UpdateAsks()
    {
        var names = Placeholders.CustomVariables(CurrentPlainText());
        var text = names.Count > 0
            ? "When you paste this, you'll be asked for: " + string.Join(", ", names)
            : "Tip: type {anything} in braces, like {first name}, and you'll be asked for it each time you paste.";
        if (asks.Text != text) asks.Text = text;
        asks.ForeColor = names.Count > 0 ? Theme.Teal700 : Theme.Muted;
    }

    /// <summary>Asks for a name and inserts it as a fill-in, e.g. {first name}.</summary>
    void InsertCustom()
    {
        using var prompt = new PromptForm("Your own fill-in", "What should it be called? (e.g. first name, subdomain)");
        if (prompt.ShowDialog(this) != DialogResult.OK) return;
        var name = Regex.Replace(prompt.Value, @"[^A-Za-z0-9 _\-]", "").Trim();
        if (name.Length == 0 || !char.IsLetter(name[0]))
        {
            warning.Text = "Fill-in names start with a letter and use letters, numbers, spaces, - or _.";
            return;
        }
        if (name.Length > 40) name = name[..40].TrimEnd();
        InsertToken("{" + name + "}");
    }

    void InsertToken(string token)
    {
        if (Formatted) { htmlBox.InsertText(token); UpdateAsks(); return; }
        bodyBox.Focus();
        bodyBox.SelectedText = token;
    }

    void TrySave()
    {
        warning.Text = "";
        string text = CurrentPlainText();
        string html = null;
        if (Formatted)
        {
            html = HtmlSupport.ToSnippetHtml(htmlBox.Html);
            // The plain-text version (for apps that only take text) is built from the cleaned-up HTML:
            // one line per line, bullets as •, no doubled blank lines between paragraphs.
            text = HtmlSupport.ToPlainText(html);
            bool hasImage = html.Contains("<img", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(text) && !hasImage) { warning.Text = "Add some text to paste first."; htmlBox.FocusEditor(); return; }

            // A fill-in that's partly bold (or partly a link) can't be found in the formatted version.
            var inHtml = Placeholders.CustomKeysInHtml(html);
            var broken = Placeholders.CustomVariables(text).Where(n => !inHtml.Contains(Placeholders.Key(n))).ToList();
            if (broken.Count > 0)
            {
                warning.Text = $"Part of {{{broken[0]}}} has different formatting from the rest. Select the whole fill-in and make it all one style (or use Clear formatting).";
                return;
            }
        }
        else if (string.IsNullOrWhiteSpace(text))
        {
            warning.Text = "Add some text to paste first.";
            bodyBox.Focus();
            return;
        }

        var abbr = AbbreviationRules.Clean(abbrBox.Text);
        var abbrProblem = AbbreviationRules.Problem(abbr, others);
        if (abbrProblem != null) { warning.Text = abbrProblem; abbrBox.Focus(); abbrBox.SelectAll(); return; }

        var title = titleBox.Text.Trim();
        if (title.Length == 0) title = SnippetStore.TitleFrom(text);

        Result = editing ?? new Snippet();
        Result.Title = title;
        Result.Tags = tagsBox.Text.Trim();
        Result.Abbreviation = abbr;
        Result.Body = SnippetStore.NormalizeNewlines(text);
        Result.Html = html;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S) || keyData == (Keys.Control | Keys.Enter)) { TrySave(); return true; }
        if (keyData == (Keys.Control | Keys.A) && bodyBox.Focused) { bodyBox.SelectAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
