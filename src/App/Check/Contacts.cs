namespace AidFormHelper.Check;

/// <summary>
/// Email addresses, web links and long codes. People paste these, and no question about the TA-1 needs one.
/// Used for the question box only. Street addresses are a known miss: they look like ordinary words.
/// </summary>
static class Contacts
{
    static readonly HashSet<string> Endings = [.. "com org net gov edu io us info biz co me app".Split(' ')];

    /// <summary>Letters that ordinarily touch numbers: "June2025", "10am-4pm", "12x14".</summary>
    static readonly HashSet<string> Everyday =
        [.. NumberFinder.Months.Keys, .. "am pm st nd rd th x ft sq sqft br bd ba k p a o mid hr hrs wk mo yr yrs mi lbs apt to and".Split(' ')];

    public static bool IsIn(string plain)
    {
        var pieces = plain.Split([' ', '\n', ',', ';', '(', ')', '<', '>', '"'], StringSplitOptions.RemoveEmptyEntries);
        for (var at = 0; at < pieces.Length; at++)
        {
            var piece = pieces[at].Trim('.', '!', '?', ':', '\'');
            if (IsEmail(piece) || IsLink(piece) || IsCode(piece)) return true;

            // "jane at example dot com"
            if (at > 0 && piece == "dot" && at + 1 < pieces.Length && Endings.Contains(pieces[at + 1].Trim('.', '!', '?'))) return true;
        }
        return false;
    }

    static bool IsEmail(string piece)
    {
        var sign = piece.IndexOf('@');
        return sign > 0 && sign + 1 < piece.Length && char.IsLetterOrDigit(piece[sign - 1]) && piece.IndexOf('.', sign) > sign + 1;
    }

    static bool IsLink(string piece)
    {
        if (piece.Contains("://") || piece.StartsWith("www.")) return true;
        var site = piece.Split('/', '?', '#')[0];
        var dot = site.LastIndexOf('.');
        return dot > 0 && char.IsLetterOrDigit(site[dot - 1]) && site[..dot].Any(char.IsLetter) && Endings.Contains(site[(dot + 1)..]);
    }

    /// <summary>Ten or more letters and digits in one piece, three of them digits, as in case codes, passwords and ID numbers.</summary>
    static bool IsCode(string piece)
    {
        if (piece.IndexOfAny([':', '/', '$', '@']) >= 0) return false;
        var text = string.Concat(piece.Where(char.IsLetterOrDigit));
        if (text.Length < 10 || text.Count(char.IsAsciiDigit) < 3) return false;
        var words = new List<string> { "" };
        foreach (var letter in text)
        {
            if (!char.IsAsciiDigit(letter)) words[^1] += letter;
            else if (words[^1] != "") words.Add("");
        }
        return words.Any(word => word != "" && !Everyday.Contains(word));
    }
}
