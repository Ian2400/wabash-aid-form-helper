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
                    // One character at a time: a long pile of accents would otherwise be slow to sort.
                    if (!plainForms.TryGetValue(rune.Value, out var form))
                    {
                        form = string.Concat(rune.ToString().Normalize(NormalizationForm.FormKD)
                            .Where(part => CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                            .Select(char.ToLowerInvariant));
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
        || text[at] is '\'' or '@' or '$' or '*' && at > 0 && at + 1 < text.Length
            && char.IsLetter(text[at - 1]) && char.IsLetter(text[at + 1]);

    static void AddWord(List<string> words, string word)
    {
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

    /// <summary>"killlll" becomes "kill".</summary>
    static string Squeeze(string word)
    {
        var shorter = new StringBuilder(word.Length);
        foreach (var letter in word)
            if (char.IsDigit(letter) || shorter.Length < 2 || shorter[^1] != letter || shorter[^2] != letter)
                shorter.Append(letter);
        return shorter.ToString();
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
