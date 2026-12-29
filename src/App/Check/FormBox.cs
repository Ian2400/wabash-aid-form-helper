using System.Text.RegularExpressions;

namespace AidFormHelper.Check;

/// <summary>The rules for form boxes that hold a phone number, a date or a ZIP code.</summary>
static partial class FormBox
{
    /// <summary>Contact: a phone box where people also write words, such as "same as mine" or "765-555-0142 (work)".</summary>
    public enum Kind { Text, Phone, Contact, Date, Zip }

    /// <summary>
    /// The TA-1 boxes that hold a phone number, from the field map in form/ta1-field-map.json. "relative.contact" is labelled
    /// "Relative's phone". The telephone bill, "owed.landline", asks for an amount, so it is not here.
    /// </summary>
    static readonly Dictionary<string, Kind> PhoneIds = new()
    {
        ["phone"] = Kind.Phone,
        ["landlord.phone"] = Kind.Phone,
        ["relative.contact"] = Kind.Contact,
    };

    static readonly HashSet<string> PhoneWords = ["phone", "phones", "telephone", "tel", "cell", "cellphone", "mobile", "fax"];
    static readonly HashSet<string> DateWords = ["date", "dates", "dob", "birthdate", "birthday"];

    /// <summary>
    /// Looks the id up in the list above, then reads the kind from its words, such as "p1-applicant-phone" or "birthDate".
    /// Any other box is an ordinary text box.
    /// </summary>
    public static Kind KindOf(string fieldId)
    {
        if (PhoneIds.TryGetValue(fieldId, out var listed)) return listed;
        if (fieldId.EndsWith(".zip", StringComparison.Ordinal)) return Kind.Zip;
        var words = new List<string>();
        var word = "";
        for (var at = 0; at <= fieldId.Length; at++)
        {
            var letter = at < fieldId.Length ? fieldId[at] : ' ';
            var newWord = !char.IsLetter(letter) || char.IsUpper(letter) && at > 0 && !char.IsUpper(fieldId[at - 1]);
            if (newWord && word != "") { words.Add(word); word = ""; }
            if (char.IsLetter(letter)) word += char.ToLowerInvariant(letter);
        }
        return words.Any(PhoneWords.Contains) ? Kind.Phone : words.Any(DateWords.Contains) ? Kind.Date : Kind.Text;
    }

    /// <summary>"46992" or "46992-1234". Nine digits without the hyphen could be a Social Security number.</summary>
    public static bool IsZip(string clean) => ZipCode().IsMatch(clean.Trim());

    [GeneratedRegex(@"^[0-9]{5}(-[0-9]{4})?\z")]
    private static partial Regex ZipCode();

    /// <summary>Digits and the signs people put between them.</summary>
    [GeneratedRegex(@"[+(]*[0-9][0-9 ()\-.+/]*")]
    private static partial Regex DigitStretch();

    /// <summary>
    /// Takes out every whole phone number, and leaves everything else for the other rules. A stretch of digits that is not exactly
    /// one phone number, or several with ten digits each, stays as it is, so an SSN beside a phone number is still found.
    /// </summary>
    public static string WithoutPhones(string clean) =>
        DigitStretch().Replace(clean, stretch => IsPhone(stretch.Value) || AreFullPhones(stretch.Value) ? " , " : stretch.Value);

    static bool AreFullPhones(string stretch) => FullPhones().IsMatch(stretch.Trim());

    [GeneratedRegex(@"^(\(?[0-9]{3}\)?[ \-.]?[0-9]{3}[ \-.]?[0-9]{4}( +(/ *)?|/ *|\z)){2,}\z")]
    private static partial Regex FullPhones();

    /// <summary>
    /// For the box "Relative's phone": a private number other than a phone number. Beside "ssn" or "social", nothing counts as
    /// a phone number, because "ssn: 000-1234 and 56" would lose its first seven digits.
    /// </summary>
    public static bool HasPrivateNumberBesidePhones(string clean, NumberFinder numbers) =>
        numbers.MentionsSocial ? numbers.HasPrivateNumber() : new NumberFinder(WithoutPhones(clean)).HasPrivateNumberForForm();

    /// <summary>One phone number, or several with a comma, "or" or "and" between them. Empty is fine.</summary>
    public static bool HoldsOnlyPhones(string clean) =>
        IsPhone(clean) || WithoutPhones(clean).Split([' ', ',', ';', '\n', '&'], StringSplitOptions.RemoveEmptyEntries).All(rest => rest is "or" or "and");

    /// <summary>Seven or ten digits, with an optional 1 in front and an optional extension. Empty is fine.</summary>
    public static bool IsPhone(string clean)
    {
        clean = clean.Trim();
        if (clean == "") return true;
        foreach (var mark in new[] { "extension", "ext", "x" })
        {
            var at = clean.IndexOf(mark, StringComparison.Ordinal);
            if (at < 0) continue;
            var extension = clean[(at + mark.Length)..].Trim(' ', '.', ':');
            if (extension.Length is 0 or > 5 || !extension.All(char.IsAsciiDigit)) return false;
            clean = clean[..at].TrimEnd(' ', ',');
            break;
        }
        if (!clean.All(letter => char.IsAsciiDigit(letter) || " ()-.+/".Contains(letter))) return false;
        var groups = clean.Split([' ', '(', ')', '-', '.', '+', '/'], StringSplitOptions.RemoveEmptyEntries).Select(group => group.Length).ToArray();
        if (groups is [1, ..] && clean.TrimStart('+', '(', ' ')[0] == '1') groups = groups[1..];
        return groups is [7] or [10] or [3, 4] or [3, 3, 4] or [3, 7] or [6, 4]
            || groups is [11] && clean.TrimStart('+')[0] == '1';
    }

    /// <summary>One real calendar date, or a month and year, or a year. Empty is fine.</summary>
    public static bool IsDate(string clean)
    {
        var parts = clean.Split([' ', '/', '-', '.', ',', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return clean.Trim() == "";
        if (parts is [{ Length: 8 } run] && run.All(char.IsAsciiDigit))
            parts = [run[..2], run[2..4], run[4..]];
        if (parts.Length > 3) return false;

        int? month = null;
        var numbers = new List<string>();
        foreach (var part in parts)
        {
            if (month is null && NumberFinder.Months.TryGetValue(part, out var named)) { month = named; continue; }
            var digits = part.Length is 3 or 4 && part[^2..] is "st" or "nd" or "rd" or "th" ? part[..^2] : part;
            if (digits.Length is 0 or 3 or > 4 || !digits.All(char.IsAsciiDigit)) return false;
            numbers.Add(digits);
        }

        if (month is not null)
            return numbers switch
            {
                [var year] => IsYear(year),
                [var day, var year] => IsReal(year, month.Value, day),
                _ => false,
            };
        return numbers switch
        {
            [{ Length: 4 } year] => IsYear(year),
            [var first, { Length: 4 } year] => IsReal(year, int.Parse(first), "1"),
            [{ Length: 4 } year, var second, var day] => IsReal(year, int.Parse(second), day),
            [var first, var day, var year] => IsReal(year, int.Parse(first), day),
            _ => false,
        };
    }

    static bool IsYear(string year) => year.Length is 2 or 4 && (year.Length == 2 || int.Parse(year) is >= 1900 and <= 2099);

    static bool IsReal(string year, int month, string day) =>
        IsYear(year) && month is >= 1 and <= 12 && day.Length <= 2
        && int.Parse(day) is var number && number >= 1
        && number <= DateTime.DaysInMonth(year.Length == 2 ? 2000 + int.Parse(year) : int.Parse(year), month);
}
