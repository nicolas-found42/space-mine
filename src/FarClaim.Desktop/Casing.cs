using System.Collections.Frozen;
using System.Text.RegularExpressions;
using FarClaim.Core;

namespace FarClaim.Desktop;

/// <summary>
/// Labels are authored in capitals because the same string identifies a control to probes, replays and assistive
/// technology. On screen they read as sentence case: "TRANSMIT ORDER" becomes "Transmit order". The mapping keeps the
/// length of the text, so measuring, trimming and drawing agree on every index.
/// </summary>
internal static partial class Casing
{
    private const int CacheLimit = 4096;
    private const int LongestName = 4;
    // Control characters have no glyph and no width.
    private const char Silent = '\u0001';

    private static readonly FrozenSet<string> Acronyms =
        new[] { "ETA", "ID", "UI", "AI", "HUD", "FC", "LB", "RB", "LT", "RT", "LS", "RS", "LMB", "RMB", "MMB", "FPS", "VO", "OK", "II", "III" }.ToFrozenSet();
    // Two-letter tokens are sector marks unless they are one of these words.
    private static readonly FrozenSet<string> ShortWords =
        new[] { "AM", "AN", "AS", "AT", "BE", "BY", "DO", "IF", "IN", "IS", "IT", "LV", "MY", "NO", "OF", "ON", "OR", "SO", "TO", "UP", "US", "VS", "WE" }.ToFrozenSet();
    private static readonly FrozenSet<string> Units =
        new[] { "T", "CR", "U", "S", "U/S", "U/S²", "DEG", "DEG/S", "CR/T", "T/S", "CR/CYCLE", "CELLS/M", "T/60S", "V", "M", "HOPS", "HOP" }.ToFrozenSet();
    private static readonly FrozenDictionary<string, string> Fixed = new Dictionary<string, string>
    {
        ["ESC"] = "Esc", ["PGUP"] = "PgUp", ["PGDN"] = "PgDn", ["CREATE"] = "Create", ["FREEHOLD"] = "Freehold", ["MERIDIAN"] = "Meridian",
        ["RSHIFT"] = "RShift", ["LSHIFT"] = "LShift", ["CINDER"] = "Cinder", ["VESPER"] = "Vesper", ["DUALSENSE"] = "DualSense", ["XBOX"] = "Xbox", ["VOICEOVER"] = "VoiceOver"
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, string> Keys = new Dictionary<string, string>
    {
        ["SPACE"] = "Space", ["SHIFT"] = "Shift", ["ENTER"] = "Enter", ["TAB"] = "Tab", ["ESC"] = "Esc", ["LEFT"] = "Left",
        ["RIGHT"] = "Right", ["ARROWS"] = "Arrows", ["LEFT/RIGHT"] = "Left/Right",
        ["CROSS"] = "Cross", ["CIRCLE"] = "Circle", ["SQUARE"] = "Square", ["TRIANGLE"] = "Triangle", ["OPTIONS"] = "Options",
        ["SHARE"] = "Share", ["VIEW"] = "View", ["MENU"] = "Menu"
    }.ToFrozenDictionary();

    // Messages from the simulation name game terms by their identifier, such as "GunneryChief".
    private static readonly FrozenDictionary<string, string> Terms = typeof(Campaign).Assembly.GetTypes()
        .Where(type => type.IsEnum).SelectMany(Enum.GetNames).Distinct()
        .Where(name => name.Skip(1).Any(char.IsUpper))
        .ToFrozenDictionary(name => name, name => string.Concat(name.Select((letter, index) =>
            index > 0 && char.IsUpper(letter) ? $" {char.ToLowerInvariant(letter)}" : letter.ToString())));

    [GeneratedRegex(@"(?<![\d.,/])(\d[\d,]*) ((?:[A-Za-z-]+ ){0,3}[A-Za-z-]+)\(s\)")]
    private static partial Regex OptionalPlural();
    [GeneratedRegex(@"(?<![\d.,/])1 (hop|hull|unit|cell|ship)s\b")]
    private static partial Regex PluralOne();

    /// <summary>
    /// Writes a simulation message as ordinary words: "GunneryChief" becomes "Gunnery chief" and "2 hull(s)" becomes "2 hulls".
    /// </summary>
    public static string Words(string text)
    {
        if (text.Contains("(s)", StringComparison.Ordinal))
            text = OptionalPlural().Replace(text, match => $"{match.Groups[1]} {match.Groups[2]}{(match.Groups[1].Value == "1" ? "" : "s")}");
        if (text.Contains("1 ", StringComparison.Ordinal)) text = PluralOne().Replace(text, "1 $1");
        for (var i = 1; i < text.Length; i++)
        {
            if (!char.IsUpper(text[i]) || !char.IsLower(text[i - 1])) continue;
            var start = i;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            while (i < text.Length && char.IsLetter(text[i])) i++;
            if (!Terms.TryGetValue(text[start..i], out var words)) continue;
            // Inside a sentence the term is an ordinary noun.
            if (start > 1 && text[start - 1] == ' ' && char.IsLower(text[start - 2])) words = char.ToLowerInvariant(words[0]) + words[1..];
            text = string.Concat(text.AsSpan(0, start), words, text.AsSpan(i));
            i = start + words.Length;
        }
        return text;
    }

    private static readonly HashSet<string> marks = [];
    private static readonly Dictionary<string, string> names = new() { ["FAR CLAIM"] = "Far Claim" };
    private static readonly Dictionary<string, string> cache = [];
    private static readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> cached =
        cache.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Registers a proper name, so labels that capitalise it still show the name as it is written.</summary>
    public static void Learn(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var key = name.ToUpperInvariant();
        if (key == name) return;
        if (key.Length != name.Length || !names.TryAdd(key, name)) return;
        cache.Clear();
    }

    /// <summary>Registers a sector mark. A label that is only a mark keeps its capitals even when it spells a word.</summary>
    public static void LearnMark(string mark)
    {
        if (marks.Add(mark)) cache.Clear();
    }

    /// <summary>Text that keeps its capitals, such as a sector mark that has not been registered.</summary>
    public static string Verbatim(string text) => Silent + text;

    /// <summary>The text as it is drawn. Text that is already mixed case comes back unchanged.</summary>
    public static ReadOnlySpan<char> Present(ReadOnlySpan<char> text)
    {
        if (!text.IsEmpty && text[0] == Silent) return text;
        if (!HasCapitalRun(text) && !HasWideSeparator(text)) return text;
        if (cached.TryGetValue(text, out var known)) return known;
        if (cache.Count >= CacheLimit) cache.Clear();
        var key = text.ToString();
        return cache[key] = Convert(key);
    }

    private static bool HasCapitalRun(ReadOnlySpan<char> text)
    {
        for (var i = 1; i < text.Length; i++)
            if (char.IsAsciiLetterUpper(text[i]) && (char.IsAsciiLetterUpper(text[i - 1]) || char.IsAsciiDigit(text[i - 1]) ||
                i > 1 && text[i - 1] == ' ' && char.IsAsciiDigit(text[i - 2])))
                return true;
        return false;
    }

    private static bool HasWideSeparator(ReadOnlySpan<char> text) =>
        text.Contains(" / ", StringComparison.Ordinal) || text.Contains("  /", StringComparison.Ordinal) || text.Contains("  ·", StringComparison.Ordinal);

    // "RELAY OFFLINE / OUT OF CELLS" separates two phrases; "3 / 5" is a ratio.
    private static bool JoinsPhrases(ReadOnlySpan<char> text, int i) =>
        i > 1 && i + 2 < text.Length && text[i - 1] == ' ' && text[i + 1] == ' ' &&
        (text[i - 2] == ' ' || text[i + 2] == ' ' ||
         char.IsAsciiLetterOrDigit(text[i - 2]) && char.IsAsciiLetterUpper(text[i + 2]) ||
         char.IsAsciiLetter(text[i - 2]) && char.IsAsciiDigit(text[i + 2]));

    // Authored separators carry extra spaces around a slash or a dot. Every one reads as a single middle dot;
    // the spare spaces become a silent character so indices into the authored text still hold.
    private static void JoinSeparators(string authored, char[] text)
    {
        for (var i = 2; i < text.Length; i++)
        {
            if (text[i] is not ('/' or '·') || !JoinsPhrases(authored, i)) continue;
            text[i] = '·';
            for (var left = i - 2; left >= 0 && text[left] == ' '; left--) text[left] = Silent;
            for (var right = i + 2; right < text.Length && text[right] == ' '; right++)
                text[right] = Silent;
        }
    }

    private static string Convert(string text)
    {
        var result = text.ToCharArray();
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && !Breaks(text, i)) continue;
            ConvertPhrase(text, result, start, i);
            start = i + 1;
        }
        JoinSeparators(text, result);
        return new string(result);
    }

    // A dot, spaced slash, colon, arrow, double space or new line starts a new phrase with its own capital.
    private static bool Breaks(string text, int i) => text[i] switch
    {
        '·' or ':' or '\n' or '→' or '(' or ')' or '[' or ']' => true,
        '/' => i > 0 && text[i - 1] == ' ',
        ' ' => i > 0 && text[i - 1] == ' ',
        _ => false
    };

    private static void ConvertPhrase(string text, char[] result, int start, int end)
    {
        // A phrase someone wrote in mixed case is prose, so its key names keep their capital.
        var prose = false;
        for (var i = start; i < end; i++) prose |= char.IsAsciiLetterLower(text[i]);

        Span<(int Start, int End)> words = stackalloc (int, int)[64];
        var count = 0;
        for (var i = start; i < end && count < words.Length;)
        {
            while (i < end && text[i] == ' ') i++;
            var from = i;
            while (i < end && text[i] != ' ') i++;
            if (i > from) words[count++] = (from, i);
        }

        if (count == 1 && marks.Contains(text[words[0].Start..words[0].End])) return;
        var opening = true;
        for (var w = 0; w < count; w++)
        {
            if (NameAt(text, words[..count], w) is { } name)
            {
                name.Proper.CopyTo(0, result, words[w].Start, name.Proper.Length);
                w += name.Words - 1;
                opening = false;
                continue;
            }
            var (from, to) = words[w];
            while (from < to && !char.IsLetterOrDigit(text[from]) && text[from] != '+' && text[from] != '-') from++;
            while (to > from && !char.IsLetterOrDigit(text[to - 1])) to--;
            if (from == to) continue;
            opening |= w > 0 && text[words[w - 1].End - 1] == '.';
            var word = text[from..to];
            var afterNumber = w > 0 && char.IsAsciiDigit(text[words[w - 1].End - 1]);
            if (Units.Contains(word) && (afterNumber || word.StartsWith("U/", StringComparison.Ordinal) || word is "CR/T" or "DEG/S"))
                Lower(result, from, to);
            else if (AttachedUnit(word) is > 0 and var digits)
                Lower(result, from + digits, to);
            // "60 S LEFT" is time remaining, not the arrow key.
            else if (prose && !(word is "LEFT" or "RIGHT" && CountsDown(text, words[..count], w)) && Keys.TryGetValue(word, out var key)) key.CopyTo(0, result, from, key.Length);
            else if (prose && !word.All(char.IsAsciiLetterUpper)) { }
            else if (!Keep(word) || word == "GO" && w + 1 < count && text[words[w + 1].Start..words[w + 1].End] == "TO" || word == "A" && !opening && w < count - 1 && words[w - 1].End - words[w - 1].Start > 2 &&
                     text[words[w - 1].Start..words[w - 1].End] is not ("PRESS" or "HOLD" or "TAP"))
            {
                if (Fixed.TryGetValue(word, out var exact)) exact.CopyTo(0, result, from, exact.Length);
                else Lower(result, opening ? from + 1 : from, to);
            }
            opening = false;
        }
    }

    private static bool CountsDown(string text, ReadOnlySpan<(int Start, int End)> words, int at) =>
        at > 0 && char.IsAsciiDigit(text[words[at - 1].Start]) || at > 1 && char.IsAsciiDigit(text[words[at - 2].Start]);

    private static bool Keep(string word)
    {
        // "2-PERIOD" is a counted word, not a code.
        if (word.IndexOf('-') is > 0 and var dash && word.Length - dash > 3 && word[..dash].All(char.IsAsciiDigit)) return false;
        if (word.Length == 1 || Acronyms.Contains(word)) return true;
        foreach (var character in word)
            if (char.IsAsciiDigit(character)) return true;
        return word.Length == 2 && !ShortWords.Contains(word) && word.All(char.IsAsciiLetterUpper);
    }

    // "20T" and "16S": the number and its unit are one token.
    private static int AttachedUnit(string word)
    {
        var digits = 0;
        while (digits < word.Length && (char.IsAsciiDigit(word[digits]) || word[digits] is '.' or ',' or '+' or '-' or '/')) digits++;
        return digits > 0 && digits < word.Length && char.IsAsciiDigit(word[digits - 1]) && Units.Contains(word[digits..]) ? digits : 0;
    }

    private static (string Proper, int Words)? NameAt(string text, ReadOnlySpan<(int Start, int End)> words, int first)
    {
        for (var size = Math.Min(LongestName, words.Length - first); size > 0; size--)
        {
            var span = text[words[first].Start..words[first + size - 1].End].TrimEnd('.', ',', ';', '!', '?');
            if (names.TryGetValue(span, out var proper)) return (proper, size);
        }
        return null;
    }

    private static void Lower(char[] result, int from, int to)
    {
        for (var i = from; i < to; i++) result[i] = char.ToLowerInvariant(result[i]);
    }
}

internal sealed partial class FarClaimGame
{
    private Campaign? namedCampaign;
    private int namedShips;

    // Sentence case would flatten the proper names in capitalised labels, so the campaign's names are registered first.
    private void LearnNames()
    {
        if (namedCampaign == campaign && namedShips == campaign.State.Ships.Count) return;
        if (namedCampaign != campaign)
        {
            foreach (var sector in campaign.State.Sectors)
            {
                var spec = campaign.Spec(sector.Id);
                Casing.Learn(spec.Name);
                Casing.LearnMark(spec.Mark);
            }
            foreach (var banner in Catalog.Banners)
            {
                Casing.Learn(Catalog.Faction(banner).ShortName);
                Casing.Learn(campaign.HouseName(banner));
            }
        }
        foreach (var ship in campaign.State.Ships) Casing.Learn(ship.Name);
        namedCampaign = campaign;
        namedShips = campaign.State.Ships.Count;
    }
}
