using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace SnippetsApp;

/// <summary>Snippets.exe --selftest [out.txt]. Uses a temporary folder; never touches your real snippets.</summary>
static class SelfTest
{
    public static int Run(string outPath)
    {
        var report = new StringBuilder();
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail = "")
        {
            if (ok) { pass++; report.AppendLine("PASS  " + name); }
            else { fail++; report.AppendLine("FAIL  " + name + (detail.Length > 0 ? "  -> " + detail : "")); }
        }

        var dir = Path.Combine(Path.GetTempPath(), "Snippets-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        var file = Path.Combine(dir, "snippets.json");
        try
        {
            // First run seeds examples and writes the file.
            var store = new SnippetStore(file);
            store.Load();
            Check("first run: creates file", File.Exists(file));
            Check("first run: four examples", store.Items.Count == 4, store.Items.Count.ToString());

            // Add, save, reload round-trip keeps exact text (newlines, quotes, unicode, braces).
            var body = "Line one\r\nLine \"two\" — café\r\n\ttabbed {unknown} {date}";
            var added = new Snippet { Title = "Ticket closed thanks", Tags = "support, bolddesk", Body = body };
            store.Add(added);
            var again = new SnippetStore(file);
            again.Load();
            var back = again.Items.FirstOrDefault(s => s.Id == added.Id);
            Check("round-trip: snippet survives reload", back != null);
            Check("round-trip: text exact", back?.Body == body, back?.Body ?? "");
            Check("round-trip: tags kept", back?.Tags == "support, bolddesk");
            Check("save keeps a .bak", File.Exists(file + ".bak"));

            // Usage tracking and ordering.
            again.MarkUsed(back);
            Check("mark used: count", back.Uses == 1);
            Check("empty search: most recently used first", again.Search("").First().Id == added.Id);

            // Search ranking.
            again.Add(new Snippet { Title = "Closing time", Body = "nothing about tickets" });
            again.Add(new Snippet { Title = "Invoice reminder", Body = "Please find the closing statement attached" });
            var r = again.Search("clos");
            Check("search: title-start match ranks first", r.Count >= 3 && r[0].Title == "Closing time", string.Join(" | ", r.Select(s => s.Title)));
            Check("search: body matches included", r.Any(s => s.Title == "Invoice reminder"));
            Check("search: tag match", again.Search("bolddesk").FirstOrDefault()?.Id == added.Id);
            Check("search: all words must match", again.Search("ticket invoice").Count == 0);
            Check("search: case-insensitive", again.Search("TICKET").Any(s => s.Id == added.Id));

            // Delete.
            again.Remove(back);
            var third = new SnippetStore(file);
            third.Load();
            Check("delete: gone after reload", third.Items.All(s => s.Id != added.Id));

            // Unreadable file is preserved, not overwritten.
            File.WriteAllText(file, "{ this is not json");
            var broken = new SnippetStore(file);
            broken.Load();
            Check("corrupt file: reports a problem", broken.LoadProblem != null);
            Check("corrupt file: original left untouched", File.ReadAllText(file) == "{ this is not json");
            Check("corrupt file: copy kept", Directory.GetFiles(dir, "snippets.unreadable-*.json").Length == 1);

            // Placeholders.
            var us = CultureInfo.GetCultureInfo("en-US");
            var when = new DateTime(2026, 11, 13, 14, 5, 0);
            Check("fill-in {date}", Placeholders.Expand("{date}", when, null, culture: us) == "11/13/2026");
            Check("fill-in {longdate}", Placeholders.Expand("{longdate}", when, null, culture: us) == "Friday, November 13, 2026");
            Check("fill-in {time}", Placeholders.Expand("{time}", when, null, culture: us) == "2:05 PM");
            Check("fill-in {day}", Placeholders.Expand("{DAY}", when, null, culture: us) == "Friday");
            Check("fill-in {clipboard}", Placeholders.Expand("> {clipboard}", when, "copied", culture: us) == "> copied");
            Check("fill-in: unknown braces left alone", Placeholders.Expand("{nope} {date}", when, null, culture: us) == "{nope} 11/13/2026");
            Check("fill-in: empty clipboard is blank", Placeholders.Expand("[{clipboard}]", when, null, culture: us) == "[]");

            // Your own fill-ins.
            var vars = Placeholders.CustomVariables("Hi {first name}, see https://{subdomain}.example.com - {First  Name} {date} {{angular}} { spaced} {9lives} {x}");
            Check("custom fill-ins: found in order, no duplicates or built-ins", string.Join("|", vars) == "first name|subdomain|x", string.Join("|", vars));
            var vals = new Dictionary<string, string> { ["first name"] = "Dana", ["subdomain"] = "acme" };
            Check("custom fill-ins: URL", Placeholders.Expand("https://{subdomain}.example.com/login", when, null, vals, us) == "https://acme.example.com/login");
            Check("custom fill-ins: any capitalization", Placeholders.Expand("Hi {First Name}!", when, null, vals, us) == "Hi Dana!");
            Check("custom fill-ins: mixed with built-ins", Placeholders.Expand("{first name} on {date}", when, null, vals, us) == "Dana on 11/13/2026");
            Check("custom fill-ins: typed value isn't re-expanded",
                Placeholders.Expand("{subdomain}", when, null, new Dictionary<string, string> { ["subdomain"] = "{date}" }, us) == "{date}");
            Check("custom fill-ins: blank answer", Placeholders.Expand("[{subdomain}]", when, null, new Dictionary<string, string> { ["subdomain"] = "" }, us) == "[]");
            Check("custom fill-ins: unanswered left as-is", Placeholders.Expand("{other}", when, null, vals, us) == "{other}");
            Check("double braces left alone", Placeholders.Expand("{{title}} {{ date }}", when, null, vals, us) == "{{title}} {{ date }}");

            // Remembered answers.
            var rv = new RecentValues(Path.Combine(dir, "recent-values.json"));
            rv.Remember(new Dictionary<string, string> { ["subdomain"] = "acme", ["first name"] = "" });
            rv.Remember(new Dictionary<string, string> { ["subdomain"] = "globex" });
            rv.Remember(new Dictionary<string, string> { ["subdomain"] = "acme" });
            Check("remembered: most recent first, no duplicates", string.Join("|", rv.Get("subdomain")) == "acme|globex", string.Join("|", rv.Get("subdomain")));
            Check("remembered: blanks not saved", rv.Get("first name").Count == 0);
            for (int i = 0; i < 15; i++) rv.Remember(new Dictionary<string, string> { ["n"] = "v" + i });
            Check("remembered: keeps the last 10", rv.Get("n").Count == 10 && rv.Get("n")[0] == "v14");
            var rv2 = new RecentValues(Path.Combine(dir, "recent-values.json"));
            Check("remembered: survives restart", rv2.Get("subdomain").FirstOrDefault() == "acme");
            rv2.Forget("subdomain", "acme");
            Check("remembered: forget one answer", string.Join("|", new RecentValues(Path.Combine(dir, "recent-values.json")).Get("subdomain")) == "globex");
            rv2.Clear();
            Check("remembered: forget clears everything", new RecentValues(Path.Combine(dir, "recent-values.json")).Count == 0);

            // Formatted snippets: the Windows "HTML Format" clipboard payload.
            var frag = "<div>Caf\u00e9 \u2014 <b>bold</b> &amp; <a href=\"https://example.com\">link</a></div>";
            var cf = HtmlSupport.BuildCfHtml(frag);
            var cfText = Encoding.UTF8.GetString(cf);
            int sf = int.Parse(System.Text.RegularExpressions.Regex.Match(cfText, @"StartFragment:(\d+)").Groups[1].Value);
            int ef = int.Parse(System.Text.RegularExpressions.Regex.Match(cfText, @"EndFragment:(\d+)").Groups[1].Value);
            int sh = int.Parse(System.Text.RegularExpressions.Regex.Match(cfText, @"StartHTML:(\d+)").Groups[1].Value);
            Check("HTML clipboard: fragment byte offsets exact", Encoding.UTF8.GetString(cf, sf, ef - sf) == frag);
            Check("HTML clipboard: StartHTML points at <html>", Encoding.UTF8.GetString(cf, sh, 6) == "<html>");
            Check("HTML clipboard: round trip", HtmlSupport.ExtractFragment(cfText) == frag, HtmlSupport.ExtractFragment(cfText) ?? "(null)");
            var chromeLike = "Version:0.9\r\nStartHTML:0000000105\r\nEndHTML:0000000300\r\nStartFragment:0000000141\r\nEndFragment:0000000264\r\n" +
                             "<html><body>\r\n<!--StartFragment--><ul><li>One</li><li>Two</li></ul><!--EndFragment-->\r\n</body></html>";
            Check("HTML clipboard: reads browser-style copy", HtmlSupport.ExtractFragment(chromeLike) == "<ul><li>One</li><li>Two</li></ul>");
            Check("HTML clipboard: nothing visible = no formatting", HtmlSupport.ExtractFragment("<html><body><!--StartFragment--> <span></span> <!--EndFragment--></body></html>") == null);

            // Safety: nothing active survives.
            var dirty = "<div onclick=\"evil()\">Hi<script>alert(1)</script><style>body{color:red}</style><a href=\"javascript:alert(2)\">x</a><img src=\"data:image/png;base64,AAA\"></div>";
            var clean = HtmlSupport.Sanitize(dirty);
            Check("sanitize: scripts, styles, handlers, javascript: links removed",
                !clean.Contains("script", StringComparison.OrdinalIgnoreCase) && !clean.Contains("onclick") && !clean.Contains("javascript:") && !clean.Contains("color:red"), clean);
            Check("sanitize: inline images kept", clean.Contains("data:image/png"));

            // Editor output cleanup and conversions.
            Check("editor HTML: paragraphs become lines", HtmlSupport.ToSnippetHtml("<P>Hi</P><P>&nbsp;</P><P class=x>There</P>") == "<div>Hi</div><div><br></div><div class=x>There</div>",
                HtmlSupport.ToSnippetHtml("<P>Hi</P><P>&nbsp;</P><P class=x>There</P>"));
            Check("editor HTML: encoded braces in links restored",
                HtmlSupport.ToSnippetHtml("<a href=\"https://%7Bsub%20domain%7D.example.com\">x</a>") == "<a href=\"https://{sub domain}.example.com\">x</a>");
            Check("plain to HTML: escaped, one line each", HtmlSupport.FromPlainText("a < b\r\n\r\nc") == "<div>a &lt; b</div><div><br></div><div>c</div>");
            var plainOut = HtmlSupport.ToPlainText("<div>Hi <b>Dana</b></div><ul><li>One</li><li>Two</li></ul><a href='x'>link</a>");
            Check("HTML to plain: bullets, lines, links", plainOut == "Hi Dana\r\n• One\r\n• Two\r\nlink", plainOut.Replace("\r\n", "\\n"));

            // Fill-ins inside formatted snippets.
            var hv = new Dictionary<string, string> { ["first name"] = "A&B <C>", ["subdomain"] = "acme" };
            Check("formatted fill-ins: values are HTML-encoded, links work",
                Placeholders.ExpandHtml("<b>Hi {first name}</b> <a href=\"https://{subdomain}.example.com\">site</a>", when, null, hv, us) ==
                "<b>Hi A&amp;B &lt;C&gt;</b> <a href=\"https://acme.example.com\">site</a>");
            Check("formatted fill-ins: non-breaking space in the name", Placeholders.ExpandHtml("{first&nbsp;name}", when, null, hv, us) == "A&amp;B &lt;C&gt;");
            Check("formatted fill-ins: clipboard lines become <br>", Placeholders.ExpandHtml("{clipboard}", when, "x\ny", culture: us) == "x<br>y");
            Check("formatted fill-ins: built-ins", Placeholders.ExpandHtml("<i>{date}</i>", when, null, culture: us) == "<i>11/13/2026</i>");
            var keys = Placeholders.CustomKeysInHtml("<b>{first&nbsp;name}</b> {Subdomain} {date} {first <b>name</b>}");
            Check("formatted fill-ins: found in HTML", keys.SetEquals(new[] { "first name", "subdomain" }), string.Join("|", keys));

            // Formatted snippets save and reload; old plain snippets stay plain.
            var fstore = new SnippetStore(Path.Combine(dir, "formatted.json"));
            fstore.Load();
            var fs = new Snippet { Title = "Formatted", Body = "Hi", Html = "<b>Hi</b>" };
            fstore.Add(fs);
            var freload = new SnippetStore(Path.Combine(dir, "formatted.json"));
            freload.Load();
            Check("formatted: survives reload", freload.Items.First(x => x.Id == fs.Id).Html == "<b>Hi</b>");
            Check("formatted: older plain snippets unaffected", freload.Items.Where(x => x.Id != fs.Id).All(x => !x.IsFormatted));
            Check("formatted: helper fields not written to file", !File.ReadAllText(Path.Combine(dir, "formatted.json")).Contains("IsFormatted"));

            // Line breaks from browsers/editors (LF) become Windows line breaks (CRLF).
            Check("newlines: LF to CRLF", SnippetStore.NormalizeNewlines("a\nb\r\nc\rd") == "a\r\nb\r\nc\r\nd");

            // Titles from copied text.
            Check("title from text: first non-blank line", SnippetStore.TitleFrom("\r\n\r\n  Hello   world  \r\nmore") == "Hello world");
            Check("title from text: long text shortened", SnippetStore.TitleFrom(new string('a', 80)).Length == 48);

            // Abbreviations: saved with the snippet.
            var withAbbr = new Snippet { Title = "Signature", Body = "Thanks,\r\nKat", Abbreviation = ";sig" };
            var astore = new SnippetStore(Path.Combine(dir, "abbr.json"));
            astore.Load();
            astore.Add(withAbbr);
            var areload = new SnippetStore(Path.Combine(dir, "abbr.json"));
            areload.Load();
            Check("abbreviation: survives reload", areload.Items.First(x => x.Id == withAbbr.Id).Abbreviation == ";sig");
            Check("abbreviation: examples have some", areload.Items.Count(x => x.Abbreviation.Length > 0) == 3);
            Check("abbreviation: exact search match ranks first", areload.Search(";sig").FirstOrDefault()?.Id == withAbbr.Id);

            // Abbreviations: rules.
            var existing = new List<Snippet> { new() { Title = "Sig", Abbreviation = ";sig" }, new() { Title = "None" } };
            Check("rules: empty is fine", AbbreviationRules.Problem("", existing) == null);
            Check("rules: new one is fine", AbbreviationRules.Problem(";addr", existing) == null);
            Check("rules: too short", AbbreviationRules.Problem(";", existing) != null);
            Check("rules: no spaces", AbbreviationRules.Problem(";my sig", existing) != null);
            Check("rules: duplicate (any capitals)", AbbreviationRules.Problem(";SIG", existing) != null);
            Check("rules: can't sit inside another", AbbreviationRules.Problem(";si", existing) != null);
            Check("rules: can't contain another", AbbreviationRules.Problem(";sig2", existing) != null);
            Check("rules: surrounding spaces trimmed", AbbreviationRules.Clean("  ;sig ") == ";sig");

            // Abbreviations: matching what's typed.
            var pool = new List<Snippet>
            {
                new() { Title = "Sig", Abbreviation = ";sig" },
                new() { Title = "BTW", Abbreviation = "btw" },
            };
            Snippet TypeAll(AbbreviationMatcher m, string keys)
            {
                Snippet hit = null;
                foreach (var c in keys) hit = m.Feed(c) ?? hit;
                return hit;
            }
            var m1 = new AbbreviationMatcher(() => pool);
            Check("match: ;sig expands", TypeAll(m1, "Thanks ;sig")?.Title == "Sig");
            Check("match: right after a word too (symbol start)", TypeAll(new AbbreviationMatcher(() => pool), "word;sig")?.Title == "Sig");
            Check("match: capitals ignored", TypeAll(new AbbreviationMatcher(() => pool), ";SIG")?.Title == "Sig");
            Check("match: btw on its own", TypeAll(new AbbreviationMatcher(() => pool), "ok btw")?.Title == "BTW");
            Check("match: not inside a word", TypeAll(new AbbreviationMatcher(() => pool), "abtw") == null);
            Check("match: half-typed does nothing", TypeAll(new AbbreviationMatcher(() => pool), ";si") == null);
            var m2 = new AbbreviationMatcher(() => pool);
            TypeAll(m2, ";six"); m2.Backspace();
            Check("match: backspace fixes a typo", TypeAll(m2, "g")?.Title == "Sig");
            var m3 = new AbbreviationMatcher(() => pool);
            TypeAll(m3, ";si"); m3.Reset();
            Check("match: moving the caret forgets", TypeAll(m3, "g") == null);
            var m4 = new AbbreviationMatcher(() => pool);
            TypeAll(m4, "hello"); m4.Boundary();
            Check("match: after Enter", TypeAll(m4, "btw")?.Title == "BTW");
            var m5 = new AbbreviationMatcher(() => pool);
            TypeAll(m5, new string('x', 500));
            Check("match: keeps only the last few characters", m5.Typed.Length <= 64);
            Check("match: snippets without one are skipped", TypeAll(new AbbreviationMatcher(() => new[] { new Snippet { Title = "x" } }), "anything") == null);

            // Keyboard input structure has the size Windows expects (40 bytes on 64-bit).
            int size = Marshal.SizeOf<PasteHelper.INPUT>();
            Check("SendInput structure size", size == (IntPtr.Size == 8 ? 40 : 28), size.ToString());
        }
        catch (Exception ex)
        {
            fail++;
            report.AppendLine("FAIL  crashed: " + ex);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        report.Insert(0, $"Snippets self-test: {pass} passed, {fail} failed{Environment.NewLine}{Environment.NewLine}");
        File.WriteAllText(outPath, report.ToString());
        return fail == 0 ? 0 : 1;
    }
}
