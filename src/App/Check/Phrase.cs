namespace AidFormHelper.Check;

/// <summary>
/// A phrase from the word lists. "a|b" means either word, "word?" may be left out, "_" allows up to three
/// other words, "!a|b" means the next word is neither of these, "$" is the end of the message, and a name in capitals stands for one of the groups
/// in WordLists. The size of a phrase is fixed,
/// so the time to look for it grows only with the length of the text.
/// </summary>
sealed class Phrase
{
    const int LongestGap = 3;

    readonly record struct Part(HashSet<string>? Words, bool Optional, bool Not = false, bool AtEnd = false);

    readonly Part[] parts;

    /// <summary>The line as written in the list.</summary>
    public string Pattern { get; }

    public Phrase(string pattern, IReadOnlyDictionary<string, string> groups)
    {
        Pattern = pattern;
        parts = [.. pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            if (part == "_") return new Part(null, true);
            if (part == "$") return new Part([], false, AtEnd: true);
            var optional = part.EndsWith('?');
            var not = part.StartsWith('!');
            var words = part.TrimStart('!').TrimEnd('?').Split('|')
                .SelectMany(word => groups.TryGetValue(word, out var group) ? group.Split(' ') : [word]);
            return new Part([.. words], optional, not);
        })];
        if (parts.Length == 0 || parts[0].Optional || parts[0].Not || parts[0].AtEnd || parts[0].Words is null)
            throw new ArgumentException("A phrase must begin with a word.");
    }

    public IEnumerable<string> FirstWords => parts[0].Words!;

    public IEnumerable<string> AllWords => parts.Where(part => !part.Not).SelectMany(part => part.Words ?? []);

    /// <summary>Where the phrase ends if it starts here, or -1.</summary>
    /// <param name="starts">Where sentences start. "_" never skips words from another sentence.</param>
    public int EndIfAt(List<string> words, int start, HashSet<int>? starts = null) => End(words, start, 0, starts);

    int End(List<string> words, int at, int part, HashSet<int>? starts)
    {
        if (part == parts.Length) return at;
        var (choices, optional, not, atEnd) = parts[part];
        if (atEnd) return at == words.Count ? at : -1;
        if (choices is null)
        {
            for (var skipped = 0; skipped <= LongestGap && at + skipped <= words.Count; skipped++)
            {
                if (skipped > 0 && words[at + skipped - 1] == PlainText.Break) return -1;
                if (skipped > 0 && starts is not null && (starts.Contains(at) || starts.Contains(at + skipped))) return -1;
                if (End(words, at + skipped, part + 1, starts) is var found and >= 0) return found;
            }
            return -1;
        }
        if (not)
        {
            var follows = at < words.Count && starts?.Contains(at) != true && choices.Contains(words[at]);
            return follows ? -1 : End(words, at, part + 1, starts);
        }
        if (at < words.Count && choices.Contains(words[at]) && End(words, at + 1, part + 1, starts) is var end and >= 0) return end;
        return optional ? End(words, at, part + 1, starts) : -1;
    }
}

/// <summary>Many phrases, sorted by first word so that most of them are never tried.</summary>
sealed class PhraseList
{
    readonly Dictionary<string, List<Phrase>> byFirstWord = [];

    public PhraseList(string patterns, IReadOnlyDictionary<string, string> groups)
    {
        foreach (var line in patterns.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('#')) continue;
            var phrase = new Phrase(line, groups);
            Phrases.Add(phrase);
            Words.UnionWith(phrase.AllWords);
            foreach (var first in phrase.FirstWords.Distinct())
            {
                if (!byFirstWord.TryGetValue(first, out var list)) byFirstWord[first] = list = [];
                list.Add(phrase);
            }
        }
    }

    public HashSet<string> Words { get; } = [];

    public List<Phrase> Phrases { get; } = [];

    public IEnumerable<(int Start, int End, Phrase Phrase)> FindIn(List<string> words, HashSet<int>? starts = null)
    {
        for (var start = 0; start < words.Count; start++)
        {
            if (!byFirstWord.TryGetValue(words[start], out var phrases)) continue;
            foreach (var phrase in phrases)
                if (phrase.EndIfAt(words, start, starts) is var end and >= 0) yield return (start, end, phrase);
        }
    }

    /// <summary>
    /// The words with every match blanked out, so it cannot be part of another phrase. Words that "_" skipped stay,
    /// because the phrase says nothing about them: "I owe for cancer treatment on my visa".
    /// </summary>
    public List<string> BlankOutIn(List<string> words)
    {
        var rest = new List<string>(words);
        foreach (var (start, end, phrase) in FindIn(words))
            for (var at = start; at < end; at++)
                if (phrase.AllWords.Contains(words[at])) rest[at] = "";
        return rest;
    }
}
