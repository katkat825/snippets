namespace SnippetsApp;

/// <summary>Rules for a snippet's abbreviation, the short text you type anywhere to expand it (like ;sig).</summary>
static class AbbreviationRules
{
    public const int MinLength = 2, MaxLength = 24;

    /// <summary>Trimmed abbreviation, or "" for none.</summary>
    public static string Clean(string abbr) => (abbr ?? "").Trim();

    /// <summary>Why this abbreviation can't be used, or null if it's fine. Empty means "no abbreviation" and is fine.</summary>
    public static string Problem(string abbr, IEnumerable<Snippet> others)
    {
        abbr = Clean(abbr);
        if (abbr.Length == 0) return null;
        if (abbr.Length < MinLength) return $"An abbreviation needs at least {MinLength} characters.";
        if (abbr.Length > MaxLength) return $"Keep the abbreviation to {MaxLength} characters or fewer.";
        if (abbr.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return "An abbreviation can't contain spaces.";

        foreach (var o in others ?? Enumerable.Empty<Snippet>())
        {
            var other = Clean(o.Abbreviation);
            if (other.Length == 0) continue;
            if (other.Equals(abbr, StringComparison.OrdinalIgnoreCase))
                return $"“{o.Title}” already uses {other}.";
            // Abbreviations expand the moment they're typed, so one inside another would always win.
            if (other.Contains(abbr, StringComparison.OrdinalIgnoreCase))
                return $"{abbr} is part of {other} (“{o.Title}”), so {other} could never be typed. Pick something else.";
            if (abbr.Contains(other, StringComparison.OrdinalIgnoreCase))
                return $"{other} (“{o.Title}”) is part of {abbr}, so typing {abbr} would expand {other} first. Pick something else.";
        }
        return null;
    }
}

/// <summary>
/// Remembers the last few characters you typed and says when they end with a snippet's abbreviation.
/// Pure logic with no Windows calls, so it can be tested. Matching ignores capitals.
/// </summary>
class AbbreviationMatcher
{
    const int Max = 64;
    readonly System.Text.StringBuilder typed = new();
    readonly Func<IEnumerable<Snippet>> snippets;

    public AbbreviationMatcher(Func<IEnumerable<Snippet>> snippets) { this.snippets = snippets; }

    public string Typed => typed.ToString();

    /// <summary>Adds a typed character. Returns the snippet whose abbreviation was just completed, if any.</summary>
    public Snippet Feed(char c)
    {
        if (char.IsControl(c)) { Boundary(); return null; }
        typed.Append(c);
        if (typed.Length > Max) typed.Remove(0, typed.Length - Max);
        return Match();
    }

    /// <summary>Enter or Tab: a break between words, like a space.</summary>
    public void Boundary()
    {
        typed.Append('\n');
        if (typed.Length > Max) typed.Remove(0, typed.Length - Max);
    }

    public void Backspace() { if (typed.Length > 0) typed.Length--; }

    /// <summary>The caret may have moved (click, arrow keys, another window): forget what was typed.</summary>
    public void Reset() => typed.Clear();

    Snippet Match()
    {
        var text = Typed;
        foreach (var s in snippets())
        {
            var abbr = AbbreviationRules.Clean(s.Abbreviation);
            if (abbr.Length < AbbreviationRules.MinLength || !text.EndsWith(abbr, StringComparison.OrdinalIgnoreCase)) continue;
            // "btw" shouldn't fire inside "abtw"; abbreviations that start with a symbol (;sig) fire anywhere.
            int before = text.Length - abbr.Length - 1;
            bool startsWord = !char.IsLetterOrDigit(abbr[0]) || before < 0 || !char.IsLetterOrDigit(text[before]);
            if (startsWord) return s;
        }
        return null;
    }
}
