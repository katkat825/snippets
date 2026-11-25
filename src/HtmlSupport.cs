using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SnippetsApp;

/// <summary>
/// Formatted snippets are stored as an HTML fragment. On paste, the clipboard gets both the
/// "HTML Format" Windows uses for rich copy/paste (Outlook, Teams, Word, browsers) and plain text.
/// </summary>
static class HtmlSupport
{
    const string HeaderTemplate = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
    const string Before = "<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->";
    const string After = "<!--EndFragment--></body></html>";

    /// <summary>Builds the Windows "HTML Format" clipboard payload (UTF-8, with byte offsets in its header).</summary>
    public static byte[] BuildCfHtml(string fragment)
    {
        fragment ??= "";
        var utf8 = Encoding.UTF8;
        int headerLength = utf8.GetByteCount(string.Format(HeaderTemplate, 0, 0, 0, 0));
        int startHtml = headerLength;
        int startFragment = startHtml + utf8.GetByteCount(Before);
        int endFragment = startFragment + utf8.GetByteCount(fragment);
        int endHtml = endFragment + utf8.GetByteCount(After);
        return utf8.GetBytes(string.Format(HeaderTemplate, startHtml, endHtml, startFragment, endFragment) + Before + fragment + After);
    }

    /// <summary>Pulls the copied part out of an "HTML Format" payload.</summary>
    public static string ExtractFragment(string cfHtml)
    {
        if (string.IsNullOrEmpty(cfHtml)) return null;
        string frag = null;

        int s = cfHtml.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        int e = cfHtml.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (s >= 0 && e > s)
        {
            s += "<!--StartFragment-->".Length;
            frag = cfHtml[s..e];
        }
        else
        {
            var ms = Regex.Match(cfHtml, @"StartFragment:(\d+)");
            var me = Regex.Match(cfHtml, @"EndFragment:(\d+)");
            if (ms.Success && me.Success)
            {
                var bytes = Encoding.UTF8.GetBytes(cfHtml);
                int a = int.Parse(ms.Groups[1].Value), b = int.Parse(me.Groups[1].Value);
                if (a >= 0 && b > a && b <= bytes.Length) frag = Encoding.UTF8.GetString(bytes, a, b - a);
            }
            if (frag == null)
            {
                var body = Regex.Match(cfHtml, @"<body[^>]*>(.*)</body>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (body.Success) frag = body.Groups[1].Value;
            }
        }
        frag = Sanitize(frag)?.Trim();
        return string.IsNullOrWhiteSpace(ToPlainText(frag)) && !(frag ?? "").Contains("<img", StringComparison.OrdinalIgnoreCase) ? null : frag;
    }

    /// <summary>Removes anything active (scripts, embedded objects, event handlers, javascript: links) and page-wide styles.</summary>
    public static string Sanitize(string html)
    {
        if (html == null) return null;
        var opts = RegexOptions.IgnoreCase | RegexOptions.Singleline;
        html = Regex.Replace(html, @"<(script|style|iframe|object|embed|noscript|title)\b[^>]*>.*?</\1\s*>", "", opts);
        html = Regex.Replace(html, @"<(script|style|iframe|object|embed|link|meta|base|form|input|button|textarea|select)\b[^>]*/?>", "", opts);
        html = Regex.Replace(html, @"</(form|button|select|textarea)\s*>", "", opts);
        html = Regex.Replace(html, @"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", "", opts);
        html = Regex.Replace(html, @"(href|src)\s*=\s*([""']?)\s*(javascript:|vbscript:|data:(?!image/))[^""'\s>]*\2", "$1=\"#\"", opts);
        return html;
    }

    /// <summary>Cleans up what the editor produces: paragraphs become plain lines so they don't get extra spacing in Outlook.</summary>
    public static string ToSnippetHtml(string editorHtml)
    {
        if (string.IsNullOrWhiteSpace(editorHtml)) return "";
        var opts = RegexOptions.IgnoreCase;
        var h = Regex.Replace(editorHtml, @"<p(\s|>)", "<div$1", opts);
        h = Regex.Replace(h, @"</p\s*>", "</div>", opts);
        h = Regex.Replace(h, @"<div([^>]*)>\s*(&nbsp;| )?\s*</div>", "<div$1><br></div>", opts);
        // Link addresses may come back with fill-in braces percent-encoded: %7Bsubdomain%7D -> {subdomain}
        h = Regex.Replace(h, @"%7B([A-Za-z](?:[A-Za-z0-9_\-]|%20){0,60})%7D", m => "{" + m.Groups[1].Value.Replace("%20", " ") + "}", opts);
        return Sanitize(h).Trim();
    }

    /// <summary>Turns plain text into simple HTML, one line per line.</summary>
    public static string FromPlainText(string text)
    {
        var lines = SnippetStore.NormalizeNewlines(text ?? "").Split("\r\n");
        return string.Concat(lines.Select(l => l.Length == 0 ? "<div><br></div>" : "<div>" + WebUtility.HtmlEncode(l) + "</div>"));
    }

    /// <summary>A plain-text version of an HTML fragment (bullets become •).</summary>
    public static string ToPlainText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var opts = RegexOptions.IgnoreCase | RegexOptions.Singleline;
        var t = Regex.Replace(html, @"<!--.*?-->", "", opts);
        t = Regex.Replace(t, @"<br\s*/?>", "\n", opts);
        t = Regex.Replace(t, @"<li[^>]*>", "\n• ", opts);
        t = Regex.Replace(t, @"</(div|p|h[1-6]|tr|ul|ol|blockquote)\s*>", "\n", opts);
        t = Regex.Replace(t, @"<[^>]+>", "", opts);
        t = WebUtility.HtmlDecode(t).Replace(' ', ' ');
        t = Regex.Replace(t, @"[ \t]+\n", "\n");
        t = Regex.Replace(t, @"\n\s*\n• ", "\n• ");   // no blank line before a bullet
        t = Regex.Replace(t, @"\n{3,}", "\n\n");
        return SnippetStore.NormalizeNewlines(t.Trim('\n', ' '));
    }

    /// <summary>The formatted part of what's on the clipboard, or null if there is none.</summary>
    public static string GetClipboardHtml()
    {
        try
        {
            var data = Clipboard.GetDataObject();
            if (data == null || !data.GetDataPresent(DataFormats.Html)) return null;
            var raw = data.GetData(DataFormats.Html);
            string s = raw switch
            {
                string str => str,
                MemoryStream ms => Encoding.UTF8.GetString(ms.ToArray()).TrimEnd('\0'),
                _ => null,
            };
            return ExtractFragment(s);
        }
        catch { return null; }
    }
}

/// <summary>
/// A small rich-text editor (or read-only preview) built on the web engine that ships with Windows.
/// The surrounding page sets a neutral font only for display; saved snippets inherit the target app's font.
/// </summary>
class HtmlEditor : UserControl
{
    readonly WebBrowser browser;
    readonly bool editable;
    string pendingHtml = "";
    bool ready;

    public event Action SaveRequested;
    public event Action CancelRequested;

    static HtmlEditor()
    {
        // No "click" sound every time the content changes (affects this app only).
        try { CoInternetSetFeatureEnabled(21 /* FEATURE_DISABLE_NAVIGATION_SOUNDS */, 2 /* SET_FEATURE_ON_PROCESS */, true); } catch { }
    }

    [DllImport("urlmon.dll")]
    static extern int CoInternetSetFeatureEnabled(int feature, int flags, [MarshalAs(UnmanagedType.Bool)] bool enable);

    public HtmlEditor(bool editable)
    {
        this.editable = editable;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        Margin = new Padding(0);

        browser = new WebBrowser
        {
            Dock = DockStyle.Fill, ScriptErrorsSuppressed = true, AllowWebBrowserDrop = false,
            IsWebBrowserContextMenuEnabled = editable, WebBrowserShortcutsEnabled = editable, TabStop = editable,
        };
        browser.Navigating += (_, e) =>
        {
            // Never leave the page (e.g. clicking a link in the preview).
            if (ready && e.Url != null && e.Url.ToString() != "about:blank") e.Cancel = true;
        };
        browser.DocumentCompleted += (_, _) =>
        {
            if (ready || browser.Document?.Body == null) return;
            ready = true;
            browser.Document.Body.InnerHtml = pendingHtml;
            if (editable)
            {
                browser.Document.Body.KeyDown += DocumentKeyDown;
                // Belt and braces: a click outside the text still lands the cursor in it.
                browser.Document.Click += (_, _) =>
                {
                    try
                    {
                        var active = browser.Document.ActiveElement;
                        if (active == null || !string.Equals(active.TagName, "BODY", StringComparison.OrdinalIgnoreCase) && !IsInsideBody(active))
                            browser.Document.Body.Focus();
                    }
                    catch { }
                };
            }
        };
        Controls.Add(browser);

        if (editable) Controls.Add(BuildToolbar());
        browser.DocumentText = PageShell(editable);
    }

    static string PageShell(bool editable) =>
        "<!DOCTYPE html><html><head><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><style>" +
        // The editable page fills the whole box, so clicking anywhere in it puts the cursor in the text.
        "html,body{margin:0;height:100%;background:#fff;}" +
        "body{box-sizing:border-box;font-family:'Segoe UI',Calibri,Arial,sans-serif;font-size:10.5pt;color:#0F172A;padding:8px 10px;word-wrap:break-word;}" +
        "p{margin:0;} ul,ol{margin-top:2px;margin-bottom:2px;} a{color:#0F766E;}" +
        "</style></head><body" + (editable ? " contenteditable=\"true\"" : "") + "></body></html>";

    ToolStrip BuildToolbar()
    {
        var bar = new ToolStrip
        {
            Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.Teal50,
            RenderMode = ToolStripRenderMode.System, Padding = new Padding(2), Font = Theme.Ui(9.5f),
        };
        ToolStripButton B(string text, string tip, Action click, FontStyle style = FontStyle.Regular)
        {
            var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Font = Theme.Ui(10f, style), Margin = new Padding(1, 1, 1, 1) };
            b.Click += (_, _) => click();
            return b;
        }
        bar.Items.AddRange(new ToolStripItem[]
        {
            B("B", "Bold (Ctrl+B)", () => Exec("Bold"), FontStyle.Bold),
            B("I", "Italic (Ctrl+I)", () => Exec("Italic"), FontStyle.Italic),
            B("U", "Underline (Ctrl+U)", () => Exec("Underline"), FontStyle.Underline),
            new ToolStripSeparator(),
            B("• List", "Bulleted list", () => Exec("InsertUnorderedList")),
            B("1. List", "Numbered list", () => Exec("InsertOrderedList")),
            B("⇥ Indent", "Indent", () => Exec("Indent")),
            B("⇤ Outdent", "Outdent", () => Exec("Outdent")),
            new ToolStripSeparator(),
            B("Link", "Make a link (Ctrl+K)", AddLink),
            B("Unlink", "Remove link", () => Exec("Unlink")),
            new ToolStripSeparator(),
            B("Clear formatting", "Remove bold, colors, fonts... from the selection", () => { Exec("RemoveFormat"); Exec("Unlink"); }),
        });
        return bar;
    }

    void DocumentKeyDown(object sender, HtmlElementEventArgs e)
    {
        if (e.CtrlKeyPressed && (e.KeyPressedCode == 'S' || e.KeyPressedCode == 13)) { e.ReturnValue = false; SaveRequested?.Invoke(); }
        else if (e.CtrlKeyPressed && e.KeyPressedCode == 'K') { e.ReturnValue = false; AddLink(); }
        else if (e.KeyPressedCode == 27) { e.ReturnValue = false; CancelRequested?.Invoke(); }
    }

    static bool IsInsideBody(HtmlElement e)
    {
        for (var p = e; p != null; p = p.Parent)
            if (string.Equals(p.TagName, "BODY", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public bool IsReady => ready;

    public string Html => ready ? browser.Document?.Body?.InnerHtml ?? "" : pendingHtml;

    public string PlainText => ready ? browser.Document?.Body?.InnerText ?? "" : HtmlSupport.ToPlainText(pendingHtml);

    public void SetHtml(string html)
    {
        pendingHtml = html ?? "";
        if (ready && browser.Document?.Body != null) browser.Document.Body.InnerHtml = pendingHtml;
    }

    /// <summary>
    /// Gives the editor keyboard focus. Only when placeCaret is true is the caret moved into the page (used when
    /// the editor first opens); otherwise focusing the page element would reset the selection and the next
    /// keystroke would replace everything.
    /// </summary>
    public void FocusEditor(bool placeCaret = false)
    {
        try
        {
            browser.Focus();
            if (placeCaret) browser.Document?.Body?.Focus();
        }
        catch { }
    }

    void Exec(string command, object value = null)
    {
        if (!ready) return;
        try { browser.Document.ExecCommand(command, false, value); } catch { }
        Refocus();
    }

    /// <summary>Inserts text at the cursor (used for fill-ins).</summary>
    public void InsertText(string text)
    {
        if (!ready) { pendingHtml += WebUtility.HtmlEncode(text); return; }
        if (!TryPasteHtml(WebUtility.HtmlEncode(text)))
            browser.Document.Body.InnerHtml += WebUtility.HtmlEncode(text);
        Refocus();
    }

    /// <summary>
    /// Clicking a toolbar button takes the keyboard away from the page. This hands it back with the cursor
    /// (or selection) exactly where it was, so you can keep typing.
    /// </summary>
    void Refocus()
    {
        try
        {
            object range = null;
            try { range = Call(Get(browser.Document.DomDocument, "selection"), "createRange"); } catch { }
            browser.Focus();
            browser.Document.Window?.Focus();
            if (range != null) Call(range, "select");
        }
        catch { }
    }

    void AddLink()
    {
        if (!ready) return;
        string selected = SelectedText();
        using var prompt = new PromptForm("Make a link", "Link address:", "https://");
        if (prompt.ShowDialog(FindForm()) != DialogResult.OK) { Refocus(); return; }
        var url = prompt.Value.Trim();
        if (url.Length == 0) return;
        if (!Regex.IsMatch(url, @"^[a-z][a-z0-9+.\-]*:", RegexOptions.IgnoreCase)) url = "https://" + url;
        if (!string.IsNullOrEmpty(selected)) Exec("CreateLink", url);
        else if (!TryPasteHtml($"<a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(url)}</a>&nbsp;"))
            browser.Document.Body.InnerHtml += $"<a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(url)}</a>";
        Refocus();
    }

    // The engine's selection API is reached through late binding (IDispatch), so no extra interop assemblies are needed.
    string SelectedText()
    {
        try
        {
            var range = Call(Get(browser.Document.DomDocument, "selection"), "createRange");
            return Get(range, "text") as string;
        }
        catch { return null; }
    }

    bool TryPasteHtml(string html)
    {
        try
        {
            var range = Call(Get(browser.Document.DomDocument, "selection"), "createRange");
            Call(range, "pasteHTML", html);
            return true;
        }
        catch { return false; }
    }

    static object Get(object com, string name) => com.GetType().InvokeMember(name, BindingFlags.GetProperty, null, com, null);
    static object Call(object com, string name, params object[] args) => com.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, com, args);
}

/// <summary>A one-line question box.</summary>
class PromptForm : Form
{
    readonly TextBox box;
    public string Value => box.Text;

    public PromptForm(string title, string question, string initial = "")
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = title;
        Icon = Theme.AppIcon(new Size(32, 32));
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Teal50;
        Font = Theme.Ui(10f);
        ClientSize = new Size(440, 130);

        var label = new Label { Text = question, AutoSize = true, Location = new Point(16, 14), ForeColor = Theme.Teal900 };
        box = new TextBox { Location = new Point(16, 40), Width = 408, BorderStyle = BorderStyle.FixedSingle, Text = initial, Font = Theme.Ui(10.5f) };
        var ok = Theme.Button("OK", primary: true);
        var cancel = Theme.Button("Cancel");
        ok.Location = new Point(270, 84);
        cancel.Location = new Point(350, 84);
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { label, box, ok, cancel });
        Shown += (_, _) => { box.Focus(); box.SelectionStart = box.Text.Length; };
    }
}
