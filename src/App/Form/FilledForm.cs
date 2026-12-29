using PdfSharp.Drawing;

namespace AidFormHelper.Form;

public enum Reason
{
    /// <summary>There is not enough room, even at 9 point, or on two lines at 8 point where the form has room for them.</summary>
    TooLong,

    /// <summary>It has a letter that the program's font cannot print properly.</summary>
    LetterNotAvailable,

    /// <summary>The form's print calls for a date, phone number or number in figures, and this is something else:
    /// words, not a real date, or not in an order this program reads.</summary>
    WrongShape,

    /// <summary>
    /// The adults on the page share these lines, and they went to another adult, given in <see cref="NotPrinted.LinesHeldByRow"/>.
    /// See <see cref="FieldInfo.Shared"/> for the rule.
    /// </summary>
    SharedLinesTaken,
}

/// <summary>An answer that was left off the form, whole. It never holds the answer itself.</summary>
/// <param name="Row">Counts from 0, as in <see cref="AnswerSet"/>.</param>
/// <param name="PdfPage">The page of the filled form where the answer belongs, counting from 1.</param>
public sealed record NotPrinted(string FieldId, int Row, string Label, int PdfPage, Reason Reason)
{
    /// <summary>A plain name for the row, such as "relative 8". Null for an item asked only once.</summary>
    public string? RowName { get; init; }

    /// <summary>Where on that page it belongs, such as "second line". Null for an item asked only once.</summary>
    public string? Place { get; init; }

    /// <summary>For SharedLinesTaken only, the row of the adult whose answers hold the lines. Otherwise null.</summary>
    public int? LinesHeldByRow { get; init; }

    /// <summary>For a name that is repeated from page 1, the items it is made of. Otherwise empty.</summary>
    public IReadOnlyList<string> FilledFrom { get; init; } = [];
}

/// <summary>A page added after the form's own 12.</summary>
/// <param name="PdfPage">Its place in the filled form, counting from 1.</param>
/// <param name="CopyOf">The page of the blank form it is a copy of.</param>
/// <param name="Purpose">What it is for, for the staff's list. It can hold adults' names, so it must not be logged.</param>
public sealed record ExtraPage(int PdfPage, int CopyOf, string Purpose)
{
    public override string ToString() => $"Page {PdfPage}, a copy of page {CopyOf}";
}

/// <summary>One of the three spaces for an adult on a page of the filled form.</summary>
/// <param name="Space">"Applicant", "first Other Adult" or "second Other Adult", by the form's own headings.</param>
/// <param name="Row">The adult the space is for, counting from 0. Null if it is for nobody and stays empty.</param>
/// <param name="Name">That adult's name as given, or null if none was given. It must not be logged.</param>
/// <param name="Filled">True if the helper printed anything in it. On pages 8 and 9 it never does.</param>
public sealed record AdultSpace(int PdfPage, int CopyOf, string Space, int? Row, string? Name, bool Filled)
{
    public override string ToString() => $"Page {PdfPage}, {Space}: {(Row is null ? "nobody" : $"adult {Row + 1}")}";
}

/// <summary>A row with no answers at all although a later row has some, or an adult who gave none.</summary>
/// <param name="RowName">Such as "adult 3" or "debt 5".</param>
public sealed record Gap(string RowName, int Row);

/// <summary>A filled TA-1 in memory. If NotPrinted is not empty, someone has to shorten those answers or write them by hand.</summary>
public sealed class FilledForm
{
    internal FilledForm(byte[] pdf, bool isPractice, Layout layout, IReadOnlyList<Mark> marks)
    {
        Pdf = pdf;
        IsPractice = isPractice;
        ExtraPages = layout.ExtraPages;
        AdultSpaces = layout.AdultSpaces;
        NotPrinted = layout.NotPrinted;
        Gaps = layout.Gaps;
        Marks = marks;
    }

    public byte[] Pdf { get; }

    /// <summary>True if every page is marked as practice.</summary>
    public bool IsPractice { get; }

    public IReadOnlyList<ExtraPage> ExtraPages { get; }

    /// <summary>Who is in each adult's space, on every page that has them, in page order.</summary>
    public IReadOnlyList<AdultSpace> AdultSpaces { get; }

    public IReadOnlyList<NotPrinted> NotPrinted { get; }

    public IReadOnlyList<Gap> Gaps { get; }

    /// <summary>Every space that was drawn in, so tests can check that nothing else changed.</summary>
    internal IReadOnlyList<Mark> Marks { get; }
}

/// <summary>A space on one page of the filled form that holds ink, and the item it belongs to.</summary>
sealed record Mark(int PdfPage, XRect Area, bool IsCircle, string FieldId);
