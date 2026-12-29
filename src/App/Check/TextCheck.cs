namespace AidFormHelper.Check;

/// <summary>What the check decided. It never holds any of the words that were typed.</summary>
public abstract record CheckResult
{
    CheckResult() { }

    /// <summary>Nothing recognizable was found. This is not proof that the text is harmless.</summary>
    public sealed record Ok : CheckResult;

    /// <summary>Do not send it or keep it.</summary>
    public sealed record Stop(StopReason Reason) : CheckResult;

    /// <summary>Call staff now. This wins over everything else.</summary>
    public sealed record Crisis : CheckResult;
}

/// <summary>Kept broad on purpose, so that a reason says nothing about the person.</summary>
public enum StopReason
{
    /// <summary>The check itself failed or could not be sure.</summary>
    CouldNotCheck,

    /// <summary>A number that could be a Social Security, ID, account, card or phone number.</summary>
    Number,

    /// <summary>Words about a person's health, immigration status or convictions.</summary>
    PrivateDetail,

    /// <summary>A phone box holds something other than a phone number, or a date box something other than a date.</summary>
    WrongKind,
}

/// <summary>
/// Looks for private or crisis text on this computer, before anything can be sent. It needs no internet,
/// and it keeps, logs and repeats nothing. It cannot catch everything: tests/Tests/Check/known-misses.txt lists examples.
/// </summary>
public static class TextCheck
{
    /// <summary>Far longer than any real question. Beyond this the answer is "could not check".</summary>
    internal const int LongestText = 20_000;

    /// <summary>No real box has a longer id than this.</summary>
    internal const int LongestFieldId = 200;

    /// <summary>Crisis words are looked for even in text that is too long, up to this many characters, so nothing can hang the check.</summary>
    internal const int LongestCrisisSearch = 200_000;

    /// <param name="fieldId">
    /// The form box the text was typed in, or null for the question box. A question ABOUT a form box is still a
    /// question, so pass null for it: form boxes have looser rules, because what is typed there is never sent.
    /// </param>
    /// <param name="previousText">The question before this one, so a number split over two is caught.
    /// Form boxes have none. Text that comes with one is always held to the question box's rules.</param>
    public static CheckResult Look(string text, string? fieldId, string? previousText) =>
        FailClosed(() => Decide(text, fieldId, previousText));

    /// <summary>Any failure at all means "do not send". The error is dropped, because it could repeat what was typed.</summary>
    internal static CheckResult FailClosed(Func<CheckResult> look)
    {
        try
        {
            return look() ?? new CheckResult.Stop(StopReason.CouldNotCheck);
        }
        catch (Exception)
        {
            return new CheckResult.Stop(StopReason.CouldNotCheck);
        }
    }

    static CheckResult Decide(string text, string? fieldId, string? previousText)
    {
        // Crisis comes first, whatever else is in the text.
        var clean = PlainText.From(text.Length > LongestCrisisSearch ? text[..LongestCrisisSearch] : text);
        var words = PlainText.Words(clean);
        if (WordLists.IsCrisis(words) || PlainText.HasEmergencyNumber(clean)) return new CheckResult.Crisis();
        if (text.Length > LongestText || previousText?.Length > LongestText || fieldId?.Length > LongestFieldId)
            return new CheckResult.Stop(StopReason.CouldNotCheck);

        var before = previousText is null ? null : PlainText.From(previousText);
        if (before is not null)
        {
            // A phrase can be split over two messages too. An earlier crisis already called staff, so it does not count again.
            var wordsBefore = PlainText.Words(before);
            if (!WordLists.IsCrisis(wordsBefore) && WordLists.IsCrisis([.. wordsBefore, .. words]))
                return new CheckResult.Crisis();
        }

        var numbers = new NumberFinder(clean);
        if (fieldId is not null && previousText is null)
        {
            return FormBox.KindOf(fieldId) switch
            {
                FormBox.Kind.Phone => OkIf(FormBox.HoldsOnlyPhones(clean), StopReason.WrongKind),
                FormBox.Kind.Contact => OkIf(!new NumberFinder(FormBox.WithoutPhones(clean)).HasPrivateNumberForForm(), StopReason.Number),
                FormBox.Kind.Date => OkIf(FormBox.IsDate(clean), StopReason.WrongKind),
                FormBox.Kind.Zip when FormBox.IsZip(clean) => new CheckResult.Ok(),
                _ => OkIf(!numbers.HasPrivateNumberForForm(), StopReason.Number),
            };
        }

        if (numbers.HasPrivateNumber()) return new CheckResult.Stop(StopReason.Number);
        if (Contacts.IsIn(clean)) return new CheckResult.Stop(StopReason.PrivateDetail);
        if (before is not null && NumberFinder.IsSplitOver(new NumberFinder(before), numbers))
            return new CheckResult.Stop(StopReason.Number);
        return OkIf(!WordLists.IsPrivateDetail(words), StopReason.PrivateDetail);
    }

    static CheckResult OkIf(bool fine, StopReason otherwise) =>
        fine ? new CheckResult.Ok() : new CheckResult.Stop(otherwise);
}
