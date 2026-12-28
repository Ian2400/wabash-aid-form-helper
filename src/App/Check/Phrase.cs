namespace AidFormHelper.Check;

/// <summary>
/// A phrase from the word lists. "a|b" means either word, "word?" may be left out, "_" allows up to three
/// other words, and a name in capitals stands for one of the groups in WordLists. The size of a phrase is fixed,
/// so the time to look for it grows only with the length of the text.
/// </summary>
sealed class Phrase
{
    const int LongestGap = 3;

    readonly record struct Part(HashSet<string>? Words, bool Optional);

    readonly Part[] parts;

    public Phrase(string pattern, IReadOnlyDictionary<string, string> groups)
    {
        parts = [.. pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            if (part == "_") return new Part(null, true);
            var optional = part.EndsWith('?');
            var words = part.TrimEnd('?').Split('|')
                .SelectMany(word => groups.TryGetValue(word, out var group) ? group.Split(' ') : [word]);
            return new Part([.. words], optional);
        })];
        if (parts.Length == 0 || parts[0].Optional || parts[0].Words is null)
            throw new ArgumentException("A phrase must begin with a word.");
    }

    public IEnumerable<string> FirstWords => parts[0].Words!;

    public IEnumerable<string> AllWords => parts.SelectMany(part => part.Words ?? []);

    /// <summary>Where the phrase ends if it starts here, or -1.</summary>
    public int EndIfAt(List<string> words, int start) => End(words, start, 0);

    int End(List<string> words, int at, int part)
    {
        if (part == parts.Length) return at;
        var (choices, optional) = parts[part];
        if (choices is null)
        {
            for (var skipped = 0; skipped <= LongestGap && at + skipped <= words.Count; skipped++)
                if (End(words, at + skipped, part + 1) is var found and >= 0) return found;
            return -1;
        }
        if (at < words.Count && choices.Contains(words[at]) && End(words, at + 1, part + 1) is var end and >= 0) return end;
        return optional ? End(words, at, part + 1) : -1;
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
            Words.UnionWith(phrase.AllWords);
            foreach (var first in phrase.FirstWords.Distinct())
            {
                if (!byFirstWord.TryGetValue(first, out var list)) byFirstWord[first] = list = [];
                list.Add(phrase);
            }
        }
    }

    public HashSet<string> Words { get; } = [];

    public IEnumerable<(int Start, int End)> FindIn(List<string> words)
    {
        for (var start = 0; start < words.Count; start++)
        {
            if (!byFirstWord.TryGetValue(words[start], out var phrases)) continue;
            foreach (var phrase in phrases)
                if (phrase.EndIfAt(words, start) is var end and >= 0) yield return (start, end);
        }
    }

    /// <summary>The words with every match blanked out, so it cannot be part of another phrase.</summary>
    public List<string> BlankOutIn(List<string> words)
    {
        var rest = new List<string>(words);
        foreach (var (start, end) in FindIn(words))
            for (var at = start; at < end; at++) rest[at] = "";
        return rest;
    }
}
