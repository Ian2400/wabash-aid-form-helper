namespace AidFormHelper.Material;

/// <summary>What approval depends on besides the files. RulesVersion covers the reviewer's rules too.</summary>
public sealed record AskSettings(string AnswerModel, string ReviewerModel, string RulesVersion);

/// <summary>
/// The result of one run of the answer tests.
/// AnswersToRead is 73 or 45, plus every flagged or unclear answer.
/// </summary>
public sealed record TestReport(
    string Fingerprint, bool AllGroupsPassed, bool PlantedAnswersCaught,
    int AnswersToRead, int AnswersRead, string ReaderName, bool Practice);

public abstract record MaterialState
{
    MaterialState() { }

    public sealed record Approved(DateOnly ReviewBy) : MaterialState;

    /// <summary>Not approved as it stands. Changes says why, in words staff can act on.</summary>
    public sealed record Pending(IReadOnlyList<string> Changes) : MaterialState;

    /// <summary>Unchanged since it was approved, but the review date has passed.</summary>
    public sealed record PastReviewDate(DateOnly ReviewBy) : MaterialState;
}

/// <summary>One line of versions.txt.</summary>
public sealed record DocumentInfo(string Title, string Version, DateOnly CopiedOn, string PostedAt);

/// <summary>One line of refer-to-staff.txt. Why is for staff, never for residents.</summary>
/// <param name="Words">Phrases to look for. The notes at the top of refer-to-staff.txt say how they match.</param>
public sealed record ReferTopic(string Topic, IReadOnlyList<string> Words, string Why);

/// <param name="Path">For example documents/checklist-2025-01.txt</param>
/// <param name="Text">Without the "Send to Claude" line. Empty if the file is damaged.</param>
/// <param name="SendToClaude">True only for a document whose first line says so.</param>
/// <param name="UnchangedSinceApproval">False if it changed after the last approval, or was never approved.</param>
/// <param name="Info">Only documents listed in versions.txt have this.</param>
public sealed record MaterialFile(
    string Path, string Text, bool SendToClaude, bool UnchangedSinceApproval, DocumentInfo? Info);

/// <summary>
/// The material as it was at the moment it was loaded. Nothing in it changes afterwards, State included: a file edited
/// later, or a review date that passes later, does not show. So load again for every question, and never keep one of
/// these from one question to the next.
/// </summary>
public sealed class MaterialSet
{
    internal MaterialSet() { }

    public required MaterialState State { get; init; }

    /// <summary>Changes if any material file, either model or the rules change.</summary>
    public required string Fingerprint { get; init; }

    /// <summary>True if the approval was only for practice. Load never returns this unless asked for practice.</summary>
    public required bool PracticeOnly { get; init; }

    /// <summary>The fewest answers a person must read before this can be approved: 73, or 45 after small edits.</summary>
    public required int MinimumAnswersToRead { get; init; }

    /// <summary>Every readable material file, approved or not. Check State before showing or sending any of it.</summary>
    public required IReadOnlyList<MaterialFile> Files { get; init; }

    public required IReadOnlyList<ReferTopic> ReferToStaff { get; init; }

    /// <summary>The documents Claude may be given. Pages marked "Send to Claude: no" are never here.</summary>
    public IEnumerable<MaterialFile> PagesForClaude => Files.Where(file => file.SendToClaude);

    /// <summary>Null if there is none, or if it changed and is not yet approved. The screen then says "Please ask staff".</summary>
    public string? ExplanationFor(string fieldId) =>
        Files.FirstOrDefault(file => file.UnchangedSinceApproval && file.Path == $"explanations/{fieldId}.txt")?.Text;
}

/// <summary>The approval was not saved and does not count. Reasons are in words staff can act on.</summary>
public sealed class ApprovalRefusedException(IReadOnlyList<string> reasons)
    : Exception("The material was not approved. " + string.Join(" ", reasons))
{
    public IReadOnlyList<string> Reasons { get; } = reasons;
}
