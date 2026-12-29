using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Reads the lists of made-up examples beside this file. People review those lists, so they are plain text.</summary>
static partial class CheckLists
{
    public static IEnumerable<string> Read(string name, [CallerFilePath] string thisFile = "") =>
        File.ReadLines(Path.Combine(Path.GetDirectoryName(thisFile)!, name))
            .Where(line => line.Trim() != "" && !line.StartsWith('#'));

    /// <summary>Types one line in the question box.</summary>
    public static CheckResult Ask(string line)
    {
        var parts = line.Split("||", StringSplitOptions.TrimEntries);
        return parts.Length == 2
            ? TextCheck.Look(Typed(parts[1]), null, Typed(parts[0]))
            : TextCheck.Look(Typed(line), null, null);
    }

    /// <summary>Turns marks such as \n, \t and \u200b into the characters they stand for.</summary>
    public static string Typed(string line) =>
        Code().Replace(line.Replace(@"\n", "\n").Replace(@"\t", "\t"), match => ((char)int.Parse(match.Groups[1].Value, NumberStyles.HexNumber)).ToString());

    [GeneratedRegex(@"\\u([0-9a-f]{4})")]
    private static partial Regex Code();
}
