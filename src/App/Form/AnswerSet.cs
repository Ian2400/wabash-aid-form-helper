namespace AidFormHelper.Form;

/// <summary>
/// One household's answers, held in memory only. Rows count from 0: row 0 of an adult item is the applicant,
/// row 1 the first other adult, and so on, however many there are. Nothing here ever prints an answer to a log.
/// </summary>
public sealed class AnswerSet
{
    /// <summary>Far more than any household needs. It stops a slip from asking for thousands of pages.</summary>
    public const int MostRows = 500;

    int adults;

    /// <summary>
    /// How many adults are in the household. Set it even if some gave no answers, so that each gets a place and pages to sign.
    /// If a later adult has answers, that adult counts too.
    /// </summary>
    public int Adults
    {
        get => adults;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MostRows);
            adults = value;
        }
    }

    readonly Dictionary<(string FieldId, int Row), IReadOnlyList<string>> answers = [];

    /// <summary>Sets a written answer. One with nothing to see in it takes the answer away.</summary>
    /// <param name="row">For lines that adults share (<see cref="FieldInfo.Shared"/>), the number of the adult who answers.</param>
    public void Write(string fieldId, string? text, int row = 0) => Put(fieldId, row, [text ?? ""]);

    /// <summary>Sets which boxes are checked or words circled, by the names in <see cref="FieldInfo.Choices"/>.</summary>
    public void Choose(string fieldId, IEnumerable<string> choices, int row = 0) => Put(fieldId, row, [.. choices.Distinct()]);

    public void Choose(string fieldId, string choice, int row = 0) => Choose(fieldId, [choice], row);

    internal IReadOnlyList<string> this[string fieldId, int row] => answers.GetValueOrDefault((fieldId, row), []);

    internal IEnumerable<(string FieldId, int Row)> Given => answers.Keys;

    void Put(string fieldId, int row, string[] values)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, MostRows);
        values = [.. values.Where(value => !string.IsNullOrWhiteSpace(Lettering.WithoutHidden(value)))];
        if (values.Length == 0) answers.Remove((fieldId, row));
        else answers[(fieldId, row)] = values;
    }
}
