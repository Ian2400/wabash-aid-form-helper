using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AidFormHelper.Fonts;
using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace AidFormHelper.Form;

/// <summary>Words ready to draw: where each piece starts, in points.</summary>
sealed record Line(string Text, double X, double Baseline, XFont Font);

/// <summary>Works out whether an answer can be printed whole in its place. It never cuts one or goes below 9 point.</summary>
static partial class Lettering
{
    static readonly XFont[] Sizes = [HelperFont.Create(10), HelperFont.Create(9.5), HelperFont.Create(9)];

    // Measuring needs a drawing surface, and this one is never saved.
    static readonly XGraphics Ruler = XGraphics.CreateMeasureContext(new XSize(612, 792), XGraphicsUnit.Point, XPageDirection.Downwards);

    /// <summary>
    /// False if the font lacks a letter, or if this simple drawing would show it wrongly: scripts written right to left,
    /// and marks that must be placed on another letter. A blank box or question mark must never print in silence.
    /// </summary>
    public static bool CanPrint(string text) => text.EnumerateRunes().All(letter =>
        Rune.IsWhiteSpace(letter)
        || (letter != Rune.ReplacementChar
            && letter.Value is not (>= 0x590 and < 0x900 or >= 0xFB1D and < 0xFE00 or >= 0xFE70 and < 0xFF00 or >= 0x2500 and < 0x2600)
            && Rune.GetUnicodeCategory(letter) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark or UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
            && GlyphHelper.GlyphIndexFromCodePoint(letter.Value, Sizes[0]) != 0));

    /// <summary>The same words with each accent joined to its letter, or null if the text is broken.</summary>
    public static string? Tidy(string text)
    {
        if (text.EnumerateRunes().Any(letter => letter == Rune.ReplacementChar)) return null;
        return text.Normalize(NormalizationForm.FormC).Trim();
    }

    /// <summary>Words on one or more lines, or null if they do not fit. Line breaks are kept when there is room for them.</summary>
    public static List<Line>? Write(string text, IReadOnlyList<XRect> places, bool atBottom)
    {
        var paragraphs = text.Split('\n').Select(Words).Where(words => words.Length > 0).ToArray();
        string[][] together = [Words(text)];
        foreach (var font in Sizes)
        {
            var lines = Wrap(paragraphs, places, font) ?? Wrap(together, places, font);
            if (lines is null) continue;
            // A single line in a box can use the height of the whole box.
            var roomAbove = atBottom && lines.Count == 1 ? places[^1].Y - places[0].Y : 0;
            if (atBottom) lines.InsertRange(0, Enumerable.Repeat("", places.Count - lines.Count));

            var drawn = new List<Line>();
            var tooTall = false;
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].Length == 0) continue;
                var (up, down) = Reach(lines[i]);
                tooTall |= (up + down) * font.Size > places[i].Height + roomAbove;
                drawn.Add(new(lines[i], places[i].X + Overhang, places[i].Bottom - down * font.Size, font));
            }
            if (!tooTall) return drawn;
        }
        return null;
    }

    /// <summary>Short number parts, each centered in its own space between the form's slashes or dashes.</summary>
    public static List<Line>? WriteParts(IReadOnlyList<string> parts, IReadOnlyList<XRect> places)
    {
        foreach (var font in Sizes)
        {
            var widths = parts.Select(part => Width(part, font)).ToList();
            if (Enumerable.Range(0, parts.Count).Any(i => widths[i] > places[i].Width || DigitHeight * font.Size > places[i].Height)) continue;
            return [.. Enumerable.Range(0, parts.Count).Where(i => parts[i].Length > 0).Select(i => new Line(
                parts[i], places[i].X + (places[i].Width - widths[i]) / 2, places[i].Bottom - DigitDip * font.Size, font))];
        }
        return null;
    }

    /// <summary>Month, day and year as given, any of them blank. Null if the text is not a date in numbers.</summary>
    public static string[]? DateParts(string text)
    {
        var match = MonthDayYear().Match(text);
        if (!match.Success) match = YearMonthDay().Match(text);
        string[] parts = [match.Groups["month"].Value, match.Groups["day"].Value, match.Groups["year"].Value];
        return match.Success && parts.Any(part => part.Length > 0) ? parts : null;
    }

    /// <summary>Area code (blank if not given) and the two halves of the number. Null if it is anything else.</summary>
    public static string[]? PhoneParts(string text)
    {
        var match = Phone().Match(text);
        return match.Success ? [match.Groups["area"].Value, match.Groups["first"].Value, match.Groups["last"].Value] : null;
    }

    public static bool IsNumber(string text) => Number().IsMatch(text);

    static List<string>? Wrap(string[][] paragraphs, IReadOnlyList<XRect> places, XFont font)
    {
        var lines = new List<string>();
        bool FitsNext(string words) => lines.Count < places.Count && Width(words, font) <= places[lines.Count].Width - Overhang;

        foreach (var words in paragraphs)
        {
            var current = "";
            foreach (var word in words)
            {
                var longer = current.Length == 0 ? word : $"{current} {word}";
                if (FitsNext(longer))
                {
                    current = longer;
                    continue;
                }
                // On to the next line with room for the word. A line too short for it stays empty.
                if (current.Length > 0) lines.Add(current);
                while (lines.Count < places.Count && !FitsNext(word)) lines.Add("");
                if (lines.Count == places.Count) return null;
                current = word;
            }
            lines.Add(current);
        }
        return lines;
    }

    static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    static double Width(string text, XFont font)
    {
        lock (Ruler) return Ruler.MeasureString(text, font).Width;
    }

    // How far this font's ink goes above and below the line, as a share of the letter size.
    const double DigitHeight = 0.75, DigitDip = 0.02;

    /// <summary>Some letters, such as j, begin a little left of where they are drawn.</summary>
    const double Overhang = 0.6;

    static (double Up, double Down) Reach(string text) => (text.Max(Up), text.Max(Down));

    static double Up(char letter) => letter switch
    {
        < '\u0080' => 0.745,
        <= '\u00FF' => char.IsUpper(letter) ? 0.885 : 0.81,
        // Plain letters of the Latin, Greek and Russian alphabets, without an accent on top.
        <= '\u017F' or (>= '\u0391' and <= '\u03C9') or (>= '\u0410' and <= '\u044F')
            when letter.ToString().IsNormalized(NormalizationForm.FormD) => 0.745,
        _ => 0.985,
    };

    // The last is for tails such as the one on \u00E7, which Windows draws a little lower than the font says.
    static double Down(char letter) =>
        letter < 0x80 || (letter <= 0xFF && !"\u00A6\u00B8\u00C7\u00E7\u00B5\u00FD\u00FE\u00FF".Contains(letter)) ? 0.215 : 0.27;

    [GeneratedRegex(@"^(?<month>[0-9]{1,2})?\s*[/-]\s*(?<day>[0-9]{1,2})?\s*[/-]\s*(?<year>[0-9]{4}|[0-9]{2})?$")]
    private static partial Regex MonthDayYear();

    [GeneratedRegex("^(?<year>[0-9]{4})-(?<month>[0-9]{2})-(?<day>[0-9]{2})$")]
    private static partial Regex YearMonthDay();

    [GeneratedRegex(@"^(\(?(?<area>[0-9]{3})\)?[\s.-]*)?(?<first>[0-9]{3})[\s.-]*(?<last>[0-9]{4})$")]
    private static partial Regex Phone();

    [GeneratedRegex("^[0-9]+([.][0-9]+)?$")]
    private static partial Regex Number();
}
