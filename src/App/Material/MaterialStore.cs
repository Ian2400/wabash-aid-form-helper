using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AidFormHelper.Material;

/// <summary>
/// Reads the approved material and records the trustee's approval of it.
/// Anything missing, changed, damaged or out of date is never "approved".
/// </summary>
public static class MaterialStore
{
    // Practice has its own file, so a practice approval can neither pass for a real one nor replace it.
    // Neither file is material, so neither counts in the fingerprint.
    internal const string ApprovalFile = "approval.json";
    internal const string PracticeApprovalFile = "approval-practice.json";

    const string VersionsFile = "versions.txt";
    const string ReferFile = "refer-to-staff.txt";
    const string DocumentsFolder = "documents/", ExplanationsFolder = "explanations/", NoticesFolder = "notices/";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, RespectNullableAnnotations = true };

    /// <summary>What is written when the trustee approves.</summary>
    sealed record Approval
    {
        public required string Fingerprint { get; init; }
        public required AskSettings Settings { get; init; }
        /// <summary>Each file's path and the fingerprint of its content.</summary>
        public required SortedDictionary<string, string> Files { get; init; }
        public required string ApproverName { get; init; }
        public required string ReaderName { get; init; }
        public required DateOnly ApprovedOn { get; init; }
        public required DateOnly ReviewBy { get; init; }
        public required bool Practice { get; init; }
    }

    /// <summary>The folder read once, so what is checked, shown and approved is the same thing.</summary>
    sealed record Snapshot(
        SortedDictionary<string, string> Hashes, string Fingerprint, List<string> Problems,
        List<MaterialFile> Files, List<ReferTopic> Topics);

    /// <param name="practice">Only practice may use a practice approval. Leave it false for real residents.</param>
    public static MaterialSet Load(string folder, AskSettings settings, bool practice = false) =>
        Load(folder, settings, practice, Today());

    internal static MaterialSet Load(string folder, AskSettings settings, bool practice, DateOnly today)
    {
        var now = Read(folder, settings);
        var approval = FindApproval(folder, now, practice, out var damaged);
        var changes = Changes(now, settings, approval, today);
        if (damaged) changes.Insert(0, "The record of the last approval is damaged, so it does not count.");

        return new MaterialSet
        {
            State = changes.Count > 0 ? new MaterialState.Pending(changes)
                : today > approval!.ReviewBy ? new MaterialState.PastReviewDate(approval.ReviewBy)
                : new MaterialState.Approved(approval.ReviewBy),
            Fingerprint = now.Fingerprint,
            PracticeOnly = approval?.Practice ?? false,
            MinimumAnswersToRead = MinimumAnswersToRead(now, settings, approval),
            Files = [.. now.Files.Select(file => file with { UnchangedSinceApproval = IsUnchanged(file.Path, now, approval) })],
            ReferToStaff = now.Topics,
        };
    }

    /// <summary>
    /// Records the trustee's approval of the files as they are now. It refuses unless the report is for these exact
    /// files, models and rules, every test passed and every answer that needed reading was read.
    /// </summary>
    /// <param name="practice">Records an approval that works only in practice. A practice report needs this.</param>
    /// <exception cref="ApprovalRefusedException">Says everything that is wrong. Nothing was written.</exception>
    public static void Approve(string folder, AskSettings settings, TestReport report, string approverName, DateOnly reviewBy,
        bool practice = false) => Approve(folder, settings, report, approverName, reviewBy, practice, Today());

    internal static void Approve(string folder, AskSettings settings, TestReport report, string approverName, DateOnly reviewBy,
        bool practice, DateOnly today)
    {
        var now = Read(folder, settings);
        var minimum = MinimumAnswersToRead(now, settings, FindApproval(folder, now, practice, out _));

        var reasons = new List<string>(now.Problems);
        if (report.Practice && !practice) reasons.Add("The test report is from practice.");
        if (report.Fingerprint != now.Fingerprint) reasons.Add("The test report is for different files, models or rules. Run the tests again.");
        if (!report.AllGroupsPassed) reasons.Add("Not every group of answer tests passed.");
        if (!report.PlantedAnswersCaught) reasons.Add("The reviewer missed a planted bad answer, so its other results cannot be trusted.");
        if (report.AnswersToRead < minimum) reasons.Add($"The report lists {report.AnswersToRead} answers to read. At least {minimum} are needed.");
        if (report.AnswersRead < report.AnswersToRead) reasons.Add($"Only {report.AnswersRead} of {report.AnswersToRead} answers were read.");
        if (string.IsNullOrWhiteSpace(report.ReaderName)) reasons.Add("The name of the person who read the answers is missing.");
        AddSignatureProblems(reasons, approverName, reviewBy, today);
        if (reasons.Count > 0) throw new ApprovalRefusedException(reasons);

        Write(folder, new Approval
        {
            Fingerprint = now.Fingerprint,
            Settings = settings,
            Files = now.Hashes,
            ApproverName = approverName.Trim(),
            ReaderName = report.ReaderName.Trim(),
            ApprovedOn = today,
            ReviewBy = reviewBy,
            Practice = practice,
        });
    }

    /// <summary>Gives approved material that has not changed a new review date. That needs no new tests.</summary>
    /// <exception cref="ApprovalRefusedException">Something changed, or it was never approved.</exception>
    public static void Redate(string folder, AskSettings settings, string approverName, DateOnly reviewBy, bool practice = false) =>
        Redate(folder, settings, approverName, reviewBy, practice, Today());

    internal static void Redate(string folder, AskSettings settings, string approverName, DateOnly reviewBy, bool practice, DateOnly today)
    {
        var now = Read(folder, settings);
        var approval = FindApproval(folder, now, practice, out _);
        var reasons = Changes(now, settings, approval, today);
        AddSignatureProblems(reasons, approverName, reviewBy, today);
        if (reasons.Count > 0) throw new ApprovalRefusedException(reasons);

        // In practice this leaves a real approval alone and writes a practice one.
        Write(folder, approval! with { ApproverName = approverName.Trim(), ApprovedOn = today, ReviewBy = reviewBy, Practice = practice });
    }

    static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    static void AddSignatureProblems(List<string> reasons, string approverName, DateOnly reviewBy, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(approverName)) reasons.Add("The name of the person approving is missing.");
        if (reviewBy <= today) reasons.Add("The review-by date has to be after today.");
    }

    // ---- What changed

    /// <summary>Empty only if there is an approval for exactly this and nothing is wrong with the files.</summary>
    static List<string> Changes(Snapshot now, AskSettings settings, Approval? approval, DateOnly today)
    {
        var changes = new List<string>(now.Problems);
        if (approval is null)
        {
            changes.Add("This material has not been approved.");
            return changes;
        }

        if (today < approval.ApprovedOn) changes.Add("This computer's date is earlier than the approval. Check the date.");
        changes.AddRange(ChangedSettings(settings, approval.Settings));
        foreach (var path in ChangedFiles(now, approval))
            changes.Add((approval.Files.ContainsKey(path), now.Hashes.ContainsKey(path)) switch
            {
                (false, _) => $"New: {path}",
                (_, false) => $"Removed: {path}",
                _ => $"Changed: {path}",
            });

        // The lists above explain; the fingerprint decides.
        if (changes.Count == 0 && approval.Fingerprint != now.Fingerprint) changes.Add("Something changed since the approval.");
        return changes;
    }

    static IEnumerable<string> ChangedSettings(AskSettings now, AskSettings approved)
    {
        if (now.AnswerModel != approved.AnswerModel) yield return $"The model that answers changed from {approved.AnswerModel} to {now.AnswerModel}.";
        if (now.ReviewerModel != approved.ReviewerModel) yield return $"The model that reviews changed from {approved.ReviewerModel} to {now.ReviewerModel}.";
        if (now.RulesVersion != approved.RulesVersion) yield return $"The rules changed from {approved.RulesVersion} to {now.RulesVersion}.";
    }

    static IEnumerable<string> ChangedFiles(Snapshot now, Approval approval) =>
        now.Hashes.Keys.Union(approval.Files.Keys).Order(StringComparer.Ordinal).Where(path => !IsUnchanged(path, now, approval));

    static bool IsUnchanged(string path, Snapshot now, Approval? approval) =>
        now.Hashes.TryGetValue(path, out var current) && approval is not null
        && approval.Files.TryGetValue(path, out var approved) && current == approved;

    static int MinimumAnswersToRead(Snapshot now, AskSettings settings, Approval? approval)
    {
        const int afterBigChanges = 73, afterSmallEdits = 45;
        if (approval is null || ChangedSettings(settings, approval.Settings).Any()) return afterBigChanges;

        var changed = ChangedFiles(now, approval).ToList();
        return changed.Count > 0 && changed.All(path =>
            path == ReferFile || path.StartsWith(ExplanationsFolder, StringComparison.Ordinal) || path.StartsWith(NoticesFolder, StringComparison.Ordinal))
            ? afterSmallEdits : afterBigChanges;
    }

    // ---- The approval record

    /// <summary>In practice, a practice approval or a real one will do: the one that fits the files, then the later review date.</summary>
    static Approval? FindApproval(string folder, Snapshot now, bool practice, out bool damaged)
    {
        var real = ReadApproval(folder, practice: false, out damaged);
        if (!practice) return real;
        var forPractice = ReadApproval(folder, practice: true, out var practiceDamaged);
        damaged = practiceDamaged || (damaged && forPractice is null);
        return new[] { forPractice, real }.OfType<Approval>()
            .OrderByDescending(approval => approval.Fingerprint == now.Fingerprint)
            .ThenByDescending(approval => approval.ReviewBy)
            .FirstOrDefault();
    }

    static Approval? ReadApproval(string folder, bool practice, out bool damaged)
    {
        damaged = false;
        var file = Path.Combine(folder, practice ? PracticeApprovalFile : ApprovalFile);
        if (!Path.Exists(file)) return null;
        try
        {
            var approval = JsonSerializer.Deserialize<Approval>(File.ReadAllText(file), Json);
            // A practice record renamed to look real still says it is practice.
            if (approval is not null
                && approval.Practice == practice
                && approval.Fingerprint == FingerprintOf(approval.Files, approval.Settings)
                && !string.IsNullOrWhiteSpace(approval.ApproverName))
                return approval;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Falls through: a record nobody can read approves nothing.
        }
        damaged = true;
        return null;
    }

    static void Write(string folder, Approval approval) =>
        File.WriteAllText(
            Path.Combine(folder, approval.Practice ? PracticeApprovalFile : ApprovalFile),
            JsonSerializer.Serialize(approval, Json));

    // ---- Reading the folder

    static Snapshot Read(string folder, AskSettings settings)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.AnswerModel)) problems.Add("The model that answers is not set.");
        if (string.IsNullOrWhiteSpace(settings.ReviewerModel)) problems.Add("The model that reviews is not set.");
        if (string.IsNullOrWhiteSpace(settings.RulesVersion)) problems.Add("The rules version is not set.");

        try
        {
            // Hidden files count too, and a folder that cannot be opened is an error rather than a gap.
            var everything = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = 0 };
            foreach (var file in Directory.EnumerateFiles(folder, "*", everything))
            {
                var path = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (path.Equals(ApprovalFile, StringComparison.OrdinalIgnoreCase)
                    || path.Equals(PracticeApprovalFile, StringComparison.OrdinalIgnoreCase)) continue;
                ReadFile(file, path, hashes, texts, problems);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            problems.Add("The material folder is missing or cannot be read.");
        }

        foreach (var needed in new[] { DocumentsFolder, ExplanationsFolder, NoticesFolder })
            if (!hashes.Keys.Any(path => path.StartsWith(needed, StringComparison.Ordinal))) problems.Add($"Missing: {needed} has no files.");

        var infos = ReadVersions(texts, problems);
        var topics = ReadTopics(texts, problems);
        var files = texts.Select(entry => entry.Key.StartsWith(DocumentsFolder, StringComparison.Ordinal)
            ? ReadDocument(entry.Key, entry.Value, infos, problems)
            : new MaterialFile(entry.Key, entry.Value, SendToClaude: false, UnchangedSinceApproval: false, Info: null)).ToList();

        return new Snapshot(hashes, FingerprintOf(hashes, settings), problems, files, topics);
    }

    static void ReadFile(string file, string path,
        SortedDictionary<string, string> hashes, SortedDictionary<string, string> texts, List<string> problems)
    {
        byte[] content;
        try
        {
            content = File.ReadAllBytes(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            hashes[path] = "unreadable";
            problems.Add($"Cannot be read: {path}");
            return;
        }

        if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            hashes[path] = Hash(content);
            problems.Add($"Not a text file, so nobody can review it here. Take it out of the material folder: {path}");
            return;
        }

        // git writes lines as CR LF on some computers and LF on others, and Notepad may do either. That changes no word,
        // so both count as the same file. Every other byte counts.
        content = WithPlainLineEndings(content);
        hashes[path] = Hash(content);

        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF');
            if (!string.IsNullOrWhiteSpace(text) && !text.Any(c => char.IsControl(c) && c is not ('\n' or '\t')))
            {
                texts[path] = text;
                return;
            }
        }
        catch (DecoderFallbackException)
        {
            // Reported below with the other kinds of damage.
        }
        problems.Add($"Empty, damaged, or not saved as UTF-8 text: {path}");
    }

    static byte[] WithPlainLineEndings(byte[] content) =>
        [.. content.Where((value, at) => !(value == '\r' && at + 1 < content.Length && content[at + 1] == '\n'))];

    static MaterialFile ReadDocument(string path, string text, Dictionary<string, DocumentInfo> infos, List<string> problems)
    {
        var parts = text.Split('\n', 2);
        var send = parts[0] == "Send to Claude: yes";
        var body = parts.Length > 1 ? parts[1].Trim('\n') : "";
        if ((!send && parts[0] != "Send to Claude: no") || string.IsNullOrWhiteSpace(body))
        {
            send = false;
            problems.Add($"The first line has to be \"Send to Claude: yes\" or \"Send to Claude: no\", with the text below it: {path}");
        }

        if (!infos.TryGetValue(path, out var info)) problems.Add($"Not listed in {VersionsFile}: {path}");
        return new MaterialFile(path, body, send, UnchangedSinceApproval: false, info);
    }

    static Dictionary<string, DocumentInfo> ReadVersions(SortedDictionary<string, string> texts, List<string> problems)
    {
        var infos = new Dictionary<string, DocumentInfo>(StringComparer.Ordinal);
        foreach (var (line, parts) in Lines(VersionsFile, columns: 5, texts, problems))
        {
            var path = DocumentsFolder + parts[0];
            if (!DateOnly.TryParseExact(parts[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var copiedOn))
                problems.Add($"{VersionsFile}, line {line}: the date copied has to look like 2026-01-31.");
            else if (!infos.TryAdd(path, new DocumentInfo(parts[1], parts[2], copiedOn, parts[4])))
                problems.Add($"{VersionsFile}, line {line}: {parts[0]} is listed twice.");
            else if (!texts.ContainsKey(path))
                problems.Add($"Listed in {VersionsFile} but missing or damaged: {path}");
        }
        return infos;
    }

    static List<ReferTopic> ReadTopics(SortedDictionary<string, string> texts, List<string> problems) =>
        [.. from line in Lines(ReferFile, columns: 3, texts, problems)
            let words = line.Parts[1].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            select new ReferTopic(line.Parts[0], words, line.Parts[2])];

    /// <summary>The lines of a list, split at each "|". Lines starting with # are notes.</summary>
    static List<(int Line, string[] Parts)> Lines(string file, int columns, SortedDictionary<string, string> texts, List<string> problems)
    {
        var found = new List<(int, string[])>();
        if (!texts.TryGetValue(file, out var text))
        {
            problems.Add($"Missing or damaged: {file}");
            return found;
        }

        var lines = text.Split('\n');
        for (var at = 0; at < lines.Length; at++)
        {
            if (string.IsNullOrWhiteSpace(lines[at]) || lines[at].StartsWith('#')) continue;
            var parts = lines[at].Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length == columns && parts.All(part => part.Trim(';', ' ').Length > 0)) found.Add((at + 1, parts));
            else problems.Add($"{file}, line {at + 1}: expected {columns} parts with | between them.");
        }
        if (found.Count == 0) problems.Add($"{file} lists nothing.");
        return found;
    }

    // ---- Fingerprints

    static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    static string FingerprintOf(IDictionary<string, string> files, AskSettings settings)
    {
        // JSON puts quotes around each part, so no two different sets of material can run together into the same text.
        var parts = files.OrderBy(file => file.Key, StringComparer.Ordinal).SelectMany(file => new[] { file.Key, file.Value });
        string[] all = [settings.AnswerModel, settings.ReviewerModel, settings.RulesVersion, .. parts];
        return Hash(JsonSerializer.SerializeToUtf8Bytes(all));
    }
}
