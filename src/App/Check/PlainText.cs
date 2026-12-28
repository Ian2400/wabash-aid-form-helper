using System.Globalization;
using System.Text;

namespace AidFormHelper.Check;

/// <summary>
/// Turns typed text into plain lower-case letters and digits, so that look-alikes, accents and invisible
/// characters cannot hide anything. Everything here goes through the text once, so long text cannot hang it.
/// </summary>
static class PlainText
{
    /// <summary>Stands between sentences in the word list.</summary>
    public const string Break = ".";

    /// <summary>Letters of other alphabets that look like Latin ones, so "suicide" cannot be typed past the check with a borrowed letter.</summary>
    static readonly Dictionary<char, char> LookAlikes = "\u0430a \u0435e \u043eo \u0440p \u0441c \u0443y \u0445x \u0456i \u0455s \u0458j \u043ak \u043cm \u0442t \u043dh \u0432b \u0501d \u04bbh \u04cfl \u051bq \u051dw \u03b1a \u03b5e \u03b9i \u03bfo \u03bak \u03bdv \u03c5u \u03c1p \u03c4t \u03c7x \u03b7n \u0131i \u0142l \u00f8o \u0111d \u0578n \u0585o \u026ai \u0261g"
        .Split(' ').ToDictionary(pair => pair[0], pair => pair[1]);

    public static string From(string text)
    {
        var plain = new StringBuilder(text.Length);
        var plainForms = new Dictionary<int, string>(); // looking one up is slow, so each is looked up once
        foreach (var rune in text.EnumerateRunes()) // half characters come out as U+FFFD instead of failing
        {
            if (rune.Value is '\'' or '`' or 0xB4 or 0x2018 or 0x2019 or 0x201B or 0x2BC or 0x2032 or 0xFF07)
            {
                plain.Append('\'');
                continue;
            }
            if (rune.IsAscii && !Rune.IsControl(rune))
            {
                plain.Append(char.ToLowerInvariant((char)rune.Value));
                continue;
            }
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark:
                    break; // invisible, or sits on top of another character
                case UnicodeCategory.Control:
                    if (rune.Value == '\t') plain.Append(' ');
                    else if (rune.Value is '\n' or '\r' or '\v' or '\f' or 0x85) plain.Append('\n');
                    break;
                case UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator:
                    plain.Append('\n');
                    break;
                case UnicodeCategory.SpaceSeparator:
                    plain.Append(' ');
                    break;
                case UnicodeCategory.DashPunctuation:
                    plain.Append('-');
                    break;
                case UnicodeCategory.DecimalDigitNumber: // digits of every script
                    plain.Append((char)('0' + (int)Rune.GetNumericValue(rune)));
                    break;
                default:
                    if (rune.Value is 0x115F or 0x1160 or 0x3164 or 0xFFA0) break; // letters that show as nothing
                    if (rune.Value == 0x2212) { plain.Append('-'); break; }
                    if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherNotAssigned) break; // means nothing, and Windows refuses to simplify some
                    // One character at a time: a long pile of accents would otherwise be slow to sort.
                    if (!plainForms.TryGetValue(rune.Value, out var form))
                    {
                        form = string.Concat(rune.ToString().Normalize(NormalizationForm.FormKD)
                            .Where(part => CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                            .Select(char.ToLowerInvariant)
                            .Select(letter => LookAlikes.GetValueOrDefault(letter, letter)));
                        plainForms[rune.Value] = form;
                    }
                    plain.Append(form);
                    break;
            }
        }
        return plain.ToString();
    }

    /// <summary>The words in one standard form ("I'm", "im" and "I am" all become "i am"), with a mark between sentences.</summary>
    public static List<string> Words(string plain)
    {
        var words = new List<string>();
        var at = 0;
        while (at < plain.Length)
        {
            if (!IsWordPart(plain, at))
            {
                var ends = plain[at] == '\n'
                    || plain[at] is '.' or '!' or '?' or ';' && (at + 1 == plain.Length || !char.IsLetterOrDigit(plain[at + 1]));
                if (ends && words.Count > 0 && words[^1] != Break) words.Add(Break);
                at++;
                continue;
            }
            var start = at;
            while (at < plain.Length && IsWordPart(plain, at)) at++;
            AddWord(words, plain[start..at]);
        }
        return JoinSpelledOut(words);
    }

    /// <summary>A sign such as @, $ or * counts when it stands in for a letter inside a word.</summary>
    static bool IsWordPart(string text, int at) =>
        char.IsLetterOrDigit(text[at])
        || text[at] is '\'' or '@' or '$' or '*' or '!' or '|' && at > 0 && at + 1 < text.Length
            && char.IsLetter(text[at - 1]) && char.IsLetter(text[at + 1]);

    static void AddWord(List<string> words, string word)
    {
        // "k!ll" is a word, but "help!he" is two
        if (word.IndexOfAny(['!', '|']) >= 0)
        {
            string[] readings = [word.Replace('!', 'i').Replace('|', 'l'), word.Replace('!', 'i').Replace('|', 'i')];
            if (readings.FirstOrDefault(reading => WordLists.IsKnown(WordLists.Standard(reading))) is { } known) words.Add(WordLists.Standard(known));
            else foreach (var part in word.Split(['!', '|'], StringSplitOptions.RemoveEmptyEntries)) AddWord(words, part);
            return;
        }

        var mark = word.LastIndexOf('\'');
        if (mark > 0)
        {
            var (first, ending) = (word[..mark].Replace("'", ""), word[(mark + 1)..]);
            var second = ending switch
            {
                "s" => "is", "m" => "am", "re" => "are", "ve" => "have", "ll" => "will", "d" => "would", _ => null,
            };
            if (second is not null)
            {
                words.Add(WordLists.Standard(Squeeze(first)));
                words.Add(second);
                return;
            }
            word = word.Replace("'", "");
        }

        word = Squeeze(word);
        if (WordLists.Expansions.TryGetValue(word, out var expanded)) words.AddRange(expanded);
        else words.Add(WordLists.Standard(word));
    }

    /// <summary>"killlll" becomes "kill" and "diiie" becomes "die". A letter typed three or more times was meant once or twice.</summary>
    static string Squeeze(string word)
    {
        // Longer than any word in the lists, even after stretching is taken out.
        var shorter = new StringBuilder();
        foreach (var letter in word)
            if (char.IsDigit(letter) || shorter.Length < 3 || shorter[^1] != letter || shorter[^2] != letter || shorter[^3] != letter)
                shorter.Append(letter);
        if (shorter.Length > 60) return word;
        word = shorter.ToString();

        List<string> readings = [""];
        var stretched = false;
        for (var at = 0; at < word.Length;)
        {
            var end = at;
            while (end < word.Length && word[end] == word[at]) end++;
            var (once, twice) = (word[at..(at + 1)], word[at..Math.Min(end, at + 2)]);
            var isStretch = end - at >= 3 && !char.IsDigit(word[at]);
            stretched |= isStretch;
            var piece = isStretch ? twice : word[at..end];
            // Four stretches in one word are plenty to try both ways.
            readings = isStretch && readings.Count <= 8
                ? [.. readings.Select(reading => reading + twice), .. readings.Select(reading => reading + once)]
                : [.. readings.Select(reading => reading + piece)];
            at = end;
        }
        return stretched ? readings.FirstOrDefault(WordLists.IsKnown) ?? readings[0] : word;
    }

    /// <summary>
    /// "911" anywhere, also as "9-1-1" or "9 1 1". Only a dollar amount or a part of a longer number does not count.
    /// </summary>
    public static bool HasEmergencyNumber(string plain)
    {
        for (var at = plain.IndexOf('9'); at >= 0; at = plain.IndexOf('9', at + 1))
        {
            var end = at + 1;
            var spaced = false;
            foreach (var _ in "11")
            {
                if (end < plain.Length && plain[end] is ' ' or '-' or '.') { end++; spaced = true; }
                if (end < plain.Length && plain[end] == '1') end++;
                else { end = -1; break; }
            }
            if (end < 0) continue;

            var before = plain.AsSpan(0, at).TrimEnd(' ');
            var after = plain.AsSpan(end);
            var gapBefore = at - before.Length;
            var next = after.TrimStart(' ');
            var isMoney = before.EndsWith('$') || next.StartsWith("dollar") || next.StartsWith("bucks") || after.StartsWith('$');
            var joinedBefore = gapBefore == 0 && (EndsInDigit(before) || before.Length > 1 && before[^1] is '-' or '.' or ',' or '/' && EndsInDigit(before[..^1]));
            var joinedAfter = after.Length > 0 && (char.IsDigit(after[0]) || after.Length > 1 && after[0] is '-' or '.' or ',' or '/' && char.IsDigit(after[1]));
            // "260 911 0100" is one phone number, but "911 2 kids are hurt" is not. "4 9 1 1" is one number too.
            var spacedOut = gapBefore > 0 && EndsInDigit(before) && next.Length > 0 && char.IsDigit(next[0])
                || spaced && (EndsInDigit(before) || next.Length > 0 && char.IsDigit(next[0]));
            if (!isMoney && !joinedBefore && !joinedAfter && !spacedOut) return true;
        }
        return false;

        static bool EndsInDigit(ReadOnlySpan<char> text) => text.Length > 0 && char.IsDigit(text[^1]);
    }

    /// <summary>Puts "s u i c i d e" back together.</summary>
    static List<string> JoinSpelledOut(List<string> words)
    {
        var joined = new List<string>(words.Count);
        for (var at = 0; at < words.Count;)
        {
            var end = at;
            while (end < words.Count && words[end].Length == 1 && char.IsLetter(words[end][0])) end++;
            if (end - at >= 3)
            {
                var word = string.Concat(words.Skip(at).Take(end - at));
                if (WordLists.IsKnown(WordLists.Standard(word)))
                {
                    joined.Add(WordLists.Standard(word));
                    at = end;
                    continue;
                }
            }
            joined.AddRange(words.Skip(at).Take(Math.Max(1, end - at)));
            at = Math.Max(at + 1, end);
        }
        return joined;
    }
}
