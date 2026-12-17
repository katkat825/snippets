using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SnippetsApp;

class Snippet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Tags { get; set; } = "";
    /// <summary>Optional short text (like ;sig) that turns into this snippet as you type it anywhere.</summary>
    public string Abbreviation { get; set; } = "";
    public int Uses { get; set; }
    public DateTime? LastUsed { get; set; }
    public DateTime Created { get; set; } = DateTime.Now;

    /// <summary>Formatted version (an HTML fragment), or null for plain-text snippets. Body always holds the plain text.</summary>
    public string Html { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFormatted => !string.IsNullOrWhiteSpace(Html);

    [System.Text.Json.Serialization.JsonIgnore]
    public string PreviewLine
    {
        get
        {
            var line = Body.Replace("\r", "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
            return line;
        }
    }
}

class SnippetFile
{
    public int Version { get; set; } = 1;
    public List<Snippet> Snippets { get; set; } = new();
}

/// <summary>
/// Snippets live in one human-readable JSON file (default: Documents\Snippets\snippets.json).
/// Saves are atomic and keep a .bak of the previous version. A file that can't be read is never overwritten.
/// </summary>
class SnippetStore
{
    public string FilePath { get; }
    public List<Snippet> Items { get; private set; } = new();
    public string LoadProblem { get; private set; }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Snippets", "snippets.json");

    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public SnippetStore(string filePath) { FilePath = filePath; }

    public void Load()
    {
        LoadProblem = null;
        if (!File.Exists(FilePath))
        {
            Items = Starters();
            Save();
            return;
        }
        try
        {
            var file = JsonSerializer.Deserialize<SnippetFile>(File.ReadAllText(FilePath));
            Items = file?.Snippets?.Where(s => s != null).ToList() ?? new List<Snippet>();
            foreach (var s in Items)
            {
                s.Title ??= ""; s.Body ??= ""; s.Tags ??= ""; s.Abbreviation ??= "";
                if (string.IsNullOrEmpty(s.Id)) s.Id = Guid.NewGuid().ToString("N");
            }
        }
        catch (Exception ex)
        {
            // Keep the unreadable file safe under a new name, then start fresh.
            var keep = Path.Combine(Path.GetDirectoryName(FilePath)!, $"snippets.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            try { File.Copy(FilePath, keep, false); } catch { }
            LoadProblem = $"Your snippets file couldn't be read ({ex.Message}). A copy was kept as {Path.GetFileName(keep)}.";
            Items = new List<Snippet>();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var json = JsonSerializer.Serialize(new SnippetFile { Snippets = Items }, JsonOptions);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, json);
        if (!File.Exists(FilePath)) { File.Move(temp, FilePath); return; }
        try { File.Replace(temp, FilePath, FilePath + ".bak", true); }
        catch (IOException)
        {
            // Some sync tools (e.g. OneDrive) briefly lock files; fall back to a plain copy.
            File.Copy(FilePath, FilePath + ".bak", true);
            File.Copy(temp, FilePath, true);
            File.Delete(temp);
        }
    }

    public void Add(Snippet s) { Items.Add(s); Save(); }
    public void Remove(Snippet s) { Items.Remove(s); Save(); }

    public void MarkUsed(Snippet s)
    {
        s.Uses++;
        s.LastUsed = DateTime.Now;
        Save();
    }

    /// <summary>Empty query: most recently used first. Otherwise every word must match title, tags or text.</summary>
    public List<Snippet> Search(string query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return Items.OrderByDescending(s => s.LastUsed ?? DateTime.MinValue)
                        .ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

        var scored = new List<(Snippet s, int score)>();
        foreach (var s in Items)
        {
            int total = 0;
            bool all = true;
            foreach (var w in words)
            {
                int sc = Score(s, w);
                if (sc == 0) { all = false; break; }
                total += sc;
            }
            if (all) scored.Add((s, total + Math.Min(s.Uses, 20)));
        }
        return scored.OrderByDescending(x => x.score)
                     .ThenByDescending(x => x.s.LastUsed ?? DateTime.MinValue)
                     .Select(x => x.s).ToList();
    }

    static int Score(Snippet s, string w)
    {
        var cmp = StringComparison.CurrentCultureIgnoreCase;
        if (s.Title.StartsWith(w, cmp)) return 100;
        if (Regex.IsMatch(s.Title, @"(^|[\s\-_/.])" + Regex.Escape(w), RegexOptions.IgnoreCase)) return 60;
        if (s.Title.Contains(w, cmp)) return 40;
        if (s.Abbreviation.Equals(w, cmp)) return 120;
        if (s.Tags.Contains(w, cmp)) return 30;
        if (s.Body.Contains(w, cmp)) return 10;
        return 0;
    }

    /// <summary>Windows text boxes only show line breaks written as CR+LF; text copied from browsers and editors often uses bare LF.</summary>
    public static string NormalizeNewlines(string text) =>
        text == null ? null : Regex.Replace(text, "\r\n|\r|\n", "\r\n");

    public static string TitleFrom(string text)
    {
        var line = (text ?? "").Replace("\r", "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
        line = Regex.Replace(line, @"\s+", " ");
        return line.Length <= 48 ? line : line[..45].TrimEnd() + "...";
    }

    static List<Snippet> Starters() => new()
    {
        new Snippet
        {
            Title = "Example: follow-up email", Tags = "example, email", Abbreviation = ";fu",
            Body = "Hi,\r\n\r\nJust following up on this. Let me know if you need anything else from me.\r\n\r\nThanks,",
        },
        new Snippet
        {
            Title = "Example: today's date", Tags = "example, date", Abbreviation = ";today",
            Body = "{longdate}",
        },
        new Snippet
        {
            Title = "Example: course link for a client", Tags = "example, fill-in",
            Body = "Hi {first name},\r\n\r\nYou can log in here: https://{subdomain}.example.com\r\n\r\nThanks,",
        },
        new Snippet
        {
            Title = "Example: quote what I copied", Tags = "example, clipboard",
            Body = "As of {date} at {time}, I'm seeing this:\r\n\r\n> {clipboard}",
        },
    };
}

/// <summary>
/// Fill-ins that get replaced when a snippet is pasted. Built-in ones ({date}, {time}...) fill themselves in;
/// anything else in braces, like {first name} or {subdomain}, is asked for when pasting.
/// Text inside double braces ({{like this}}, as in Angular templates) is left alone.
/// </summary>
static class Placeholders
{
    public static readonly (string Token, string Description)[] All =
    {
        ("{date}", "today's date, short (e.g. 11/13/2026)"),
        ("{longdate}", "today's date, long (e.g. Friday, November 13, 2026)"),
        ("{time}", "the current time"),
        ("{day}", "the day of the week"),
        ("{clipboard}", "whatever text was on your clipboard"),
    };

    static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase) { "date", "longdate", "time", "day", "clipboard" };

    // A name starts with a letter and may contain letters, digits, spaces, - and _ (up to 40 characters).
    static readonly Regex Token = new(@"(?<!\{)\{([A-Za-z][A-Za-z0-9 _\-]{0,39})\}(?!\})");

    /// <summary>Lookup key for a name: trimmed, single-spaced, lower case ({First  Name} and {first name} are the same).</summary>
    public static string Key(string name) => Regex.Replace((name ?? "").Trim(), @"\s+", " ").ToLowerInvariant();

    public static bool HasClipboard(string body) => Token.Matches(body ?? "").Any(m => Key(m.Groups[1].Value) == "clipboard");

    public static bool HasAnyFillIn(string body) => Token.IsMatch(body ?? "");

    /// <summary>Your own fill-ins in the order they first appear, without duplicates or built-ins.</summary>
    public static List<string> CustomVariables(string body)
    {
        var seen = new HashSet<string>();
        var names = new List<string>();
        foreach (Match m in Token.Matches(body ?? ""))
        {
            var name = Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ");
            var key = Key(name);
            if (key.Length == 0 || BuiltIn.Contains(key)) continue;
            if (seen.Add(key)) names.Add(name);
        }
        return names;
    }

    // In formatted snippets the editor may write the space in {first name} as a non-breaking space.
    static readonly Regex HtmlToken = new(@"(?<!\{)\{([A-Za-z](?:[A-Za-z0-9 _\-]|&nbsp;|\u00A0){0,60})\}(?!\})");

    static string HtmlKey(string raw) => Key(raw.Replace("&nbsp;", " ").Replace('\u00A0', ' '));

    /// <summary>Lookup keys of your own fill-ins found in a formatted snippet's HTML.</summary>
    public static HashSet<string> CustomKeysInHtml(string html)
    {
        var keys = new HashSet<string>();
        foreach (Match m in HtmlToken.Matches(html ?? ""))
        {
            var key = HtmlKey(m.Groups[1].Value);
            if (key.Length > 0 && !BuiltIn.Contains(key)) keys.Add(key);
        }
        return keys;
    }

    /// <summary>Like Expand, for formatted snippets: everything inserted is HTML-encoded, and clipboard line breaks become &lt;br&gt;.</summary>
    public static string ExpandHtml(string html, DateTime now, string clipboard, IReadOnlyDictionary<string, string> values = null, CultureInfo culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        string Enc(string v) => System.Net.WebUtility.HtmlEncode(v ?? "");
        return HtmlToken.Replace(html ?? "", m =>
        {
            var key = HtmlKey(m.Groups[1].Value);
            switch (key)
            {
                case "date": return Enc(now.ToString("d", culture));
                case "longdate": return Enc(now.ToString("D", culture));
                case "time": return Enc(now.ToString("t", culture).Replace('\u202F', ' '));
                case "day": return Enc(now.ToString("dddd", culture));
                case "clipboard": return Enc(SnippetStore.NormalizeNewlines(clipboard ?? "")).Replace("\r\n", "<br>");
            }
            return values != null && values.TryGetValue(key, out var v) ? Enc(v) : m.Value;
        });
    }

    /// <summary>Replaces fill-ins in one pass, so a value you type is never itself treated as a fill-in.</summary>
    public static string Expand(string body, DateTime now, string clipboard, IReadOnlyDictionary<string, string> values = null, CultureInfo culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return Token.Replace(body ?? "", m =>
        {
            var key = Key(m.Groups[1].Value);
            switch (key)
            {
                case "date": return now.ToString("d", culture);
                case "longdate": return now.ToString("D", culture);
                case "time": return now.ToString("t", culture).Replace('\u202F', ' ');
                case "day": return now.ToString("dddd", culture);
                case "clipboard": return clipboard ?? "";
            }
            return values != null && values.TryGetValue(key, out var v) ? v ?? "" : m.Value;
        });
    }
}

/// <summary>Your recent answers for each fill-in (e.g. the subdomains you use), kept in %AppData%\Snippets.</summary>
class RecentValues
{
    const int MaxPerName = 10;
    public string FilePath { get; }
    Dictionary<string, List<string>> map = new();

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Snippets", "recent-values.json");

    public RecentValues(string filePath)
    {
        FilePath = filePath;
        try
        {
            if (File.Exists(filePath))
                map = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(filePath)) ?? new();
        }
        catch { map = new(); }
    }

    public IReadOnlyList<string> Get(string key) =>
        map.TryGetValue(key, out var list) ? list : (IReadOnlyList<string>)Array.Empty<string>();

    public int Count => map.Count;

    public void Remember(IReadOnlyDictionary<string, string> values)
    {
        foreach (var (key, value) in values)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (!map.TryGetValue(key, out var list)) map[key] = list = new List<string>();
            list.RemoveAll(x => x == value);
            list.Insert(0, value);
            if (list.Count > MaxPerName) list.RemoveRange(MaxPerName, list.Count - MaxPerName);
        }
        Save();
    }

    /// <summary>Removes one remembered answer (e.g. a typo) for one fill-in.</summary>
    public void Forget(string key, string value)
    {
        if (!map.TryGetValue(key, out var list) || !list.Remove(value)) return;
        if (list.Count == 0) map.Remove(key);
        Save();
    }

    public void Clear()
    {
        map.Clear();
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
