using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AidFormHelper.Material;

/// <summary>
/// Reads the approved material and records the trustee's approval of it.
/// Anything missing, changed, damaged or out of date is never "approved".
/// Two limits: the approval record is not signed, so anyone who can change the material folder could write one,
/// and dates come from this computer's clock. A clock set back to a day before the approval is noticed.
/// One set back to a later day is not, and then a passed review date looks as if it were still to come.
/// </summary>
public static partial class MaterialStore
{
    // Practice has its own file, so a practice approval can neither pass for a real one nor replace it.
    internal const string ApprovalFile = "approval.json";
    internal const string PracticeApprovalFile = "approval-practice.json";

    /// <summary>
    /// The staff log of what is kept from Claude, and why. The program never reads it, so a note about feedback needs no
    /// new tests. Moving a passage to a page Claude may see changes both pages, and that does.
    /// </summary>
    internal const string HeldBackFile = "held-back.txt";

    /// <summary>Not material, so they do not count in the fingerprint and are never in Files.</summary>
    static readonly string[] NotMaterial = [ApprovalFile, PracticeApprovalFile, HeldBackFile];

    const string VersionsFile = "versions.txt";
    const string ReferFile = "refer-to-staff.txt";
    const string NotSent = "-not-sent";
    const string DocumentsFolder = "documents/", ExplanationsFolder = "explanations/", NoticesFolder = "notices/";

    /// <summary>Standards are reviewed every year. The extra month leaves time to do it.</summary>
    internal const int LongestReviewInMonths = 13;

    /// <summary>
    /// How long one load or approval waits, in all, for files another program is using. A starting helper opens
    /// every file for a moment, to see whether this Windows account may change it.
    /// </summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(0.5);

    /// <summary>The same for a record that makes no sense. Writing one takes a moment at most, so longer means damage.</summary>
    static readonly TimeSpan PatienceWithRecord = TimeSpan.FromSeconds(0.15);

    /// <summary>The trial file that check makes, which is gone as soon as it is closed. Only this exact pattern is ignored.</summary>
    [GeneratedRegex(@"^\.access-check-[0-9a-f]{32}\z")]
    private static partial Regex AccessCheckFile();

    /// <summary>Letters that look alike, or cannot be seen, could make one file pass for another.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9._-]+\z")]
    private static partial Regex PlainName();

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, RespectNullableAnnotations = true };

    /// <summary>What is written when the trustee approves.</summary>
    sealed record Approval
    {
        public required string Fingerprint { get; init; }
        public required AskSettings Settings { get; init; }
        /// <summary>Each file's path and the fingerprint of its content.</summary>
        public required Dictionary<string, string> Files { get; init; }
        public required string ApproverName { get; init; }
        public required string ReaderName { get; init; }
        /// <summary>The day it was approved after the tests. A new date later does not change this.</summary>
        public required DateOnly ApprovedOn { get; init; }
        public required DateOnly ReviewBy { get; init; }
        public required bool Practice { get; init; }
        /// <summary>New dates given since, oldest first, with no new tests.</summary>
        public required List<NewDate> NewDates { get; init; }

        public DateOnly LastSignedOn() => NewDates.Count > 0 ? NewDates[^1].SignedOn : ApprovedOn;
        public DateOnly CurrentReviewBy() => NewDates.Count > 0 ? NewDates[^1].ReviewBy : ReviewBy;

        /// <summary>False if a name is missing, the days are out of order, or a review date is too far off.</summary>
        public bool IsInOrder()
        {
            var last = DateOnly.MinValue;
            foreach (var signed in NewDates.Prepend(new NewDate(ApproverName, ApprovedOn, ReviewBy)))
            {
                if (signed is null || string.IsNullOrWhiteSpace(signed.ApproverName) || signed.SignedOn < last
                    || signed.ReviewBy <= signed.SignedOn || IsTooFar(signed.ReviewBy, signed.SignedOn)) return false;
                last = signed.SignedOn;
            }
            return !string.IsNullOrWhiteSpace(ReaderName);
        }
    }

    sealed record NewDate(string ApproverName, DateOnly SignedOn, DateOnly ReviewBy);

    /// <summary>The folder read once, so what is checked, shown and approved is the same thing.</summary>
    /// <param name="IsUnread">Something could not be read, so Problems says only that. The rest cannot be judged.</param>
    sealed record Snapshot(
        SortedDictionary<string, string> Hashes, string Fingerprint, List<string> Problems, bool IsUnread,
        List<MaterialFile> Files, List<ReferTopic> Topics);

    /// <param name="practice">Only practice may use a practice approval. Leave it false for real residents.</param>
    public static MaterialSet Load(string folder, AskSettings settings, bool practice = false) =>
        Load(folder, settings, practice, Today());

    internal static MaterialSet Load(string folder, AskSettings settings, bool practice, DateOnly today)
    {
        var waiting = Stopwatch.StartNew();
        var now = Read(folder, settings, waiting);
        var approval = FindApproval(folder, now, practice, waiting, out var trouble);
        var changes = Changes(now, settings, approval, trouble, today);

        return new MaterialSet
        {
            State = changes.Count > 0 ? new MaterialState.Pending(changes)
                : today > approval!.CurrentReviewBy() ? new MaterialState.PastReviewDate(approval.CurrentReviewBy())
                : new MaterialState.Approved(approval.CurrentReviewBy()),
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
    /// <exception cref="ApprovalRefusedException">Says everything that is wrong. This approval was not saved and does not count.</exception>
    public static void Approve(string folder, AskSettings settings, TestReport report, string approverName, DateOnly reviewBy,
        bool practice = false) => Approve(folder, settings, report, approverName, reviewBy, practice, Today());

    internal static void Approve(string folder, AskSettings settings, TestReport report, string approverName, DateOnly reviewBy,
        bool practice, DateOnly today)
    {
        var waiting = Stopwatch.StartNew();
        var before = CurrentRecord(folder, practice, waiting);
        var now = Read(folder, settings, waiting);
        if (now.IsUnread) throw new ApprovalRefusedException(now.Problems);
        var minimum = MinimumAnswersToRead(now, settings, FindApproval(folder, now, practice, waiting, out _));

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
            Files = new(now.Hashes, StringComparer.Ordinal),
            ApproverName = approverName.Trim(),
            ReaderName = report.ReaderName.Trim(),
            ApprovedOn = today,
            ReviewBy = reviewBy,
            Practice = practice,
            NewDates = [],
        }, before, waiting);
    }

    /// <summary>
    /// Gives approved material that has not changed a new review date. That needs no new tests.
    /// The record keeps the day of the original approval and adds the new date beside it.
    /// </summary>
    /// <exception cref="ApprovalRefusedException">Something changed, or it was never approved.</exception>
    public static void Redate(string folder, AskSettings settings, string approverName, DateOnly reviewBy, bool practice = false) =>
        Redate(folder, settings, approverName, reviewBy, practice, Today());

    internal static void Redate(string folder, AskSettings settings, string approverName, DateOnly reviewBy, bool practice, DateOnly today)
    {
        var waiting = Stopwatch.StartNew();
        var before = CurrentRecord(folder, practice, waiting);
        var now = Read(folder, settings, waiting);
        var approval = FindApproval(folder, now, practice, waiting, out var trouble);
        var reasons = Changes(now, settings, approval, trouble, today);
        AddSignatureProblems(reasons, approverName, reviewBy, today);
        if (reasons.Count > 0) throw new ApprovalRefusedException(reasons);

        // In practice this leaves a real approval alone and writes a practice one.
        NewDate added = new(approverName.Trim(), today, reviewBy);
        Write(folder, approval! with { NewDates = [.. approval.NewDates, added], Practice = practice }, before, waiting);
    }

    static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    static void AddSignatureProblems(List<string> reasons, string approverName, DateOnly reviewBy, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(approverName)) reasons.Add("The name of the person approving is missing.");
        if (reviewBy <= today) reasons.Add("The review-by date has to be after today.");
        if (IsTooFar(reviewBy, today)) reasons.Add($"The review-by date can be at most {LongestReviewInMonths} months ahead. Check the year.");
    }

    static bool IsTooFar(DateOnly reviewBy, DateOnly signedOn) =>
        signedOn <= DateOnly.MaxValue.AddMonths(-LongestReviewInMonths) && reviewBy > signedOn.AddMonths(LongestReviewInMonths);

    // ---- What changed

    /// <summary>Empty only if there is an approval for exactly this and nothing is wrong with the files.</summary>
    static List<string> Changes(Snapshot now, AskSettings settings, Approval? approval, string? trouble, DateOnly today)
    {
        var changes = new List<string>(now.Problems);
        if (trouble is not null) changes.Insert(0, trouble);
        if (now.IsUnread) return changes;
        if (approval is null)
        {
            if (trouble is null) changes.Add("This material has not been approved.");
            return changes;
        }

        // Only a clock set back past the last signature shows. See the limits at the top.
        if (today < approval.LastSignedOn()) changes.Add("This computer's date is earlier than the approval. Check the date.");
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
        now.Hashes.Keys.Union(approval.Files.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Where(path => !IsUnchanged(path, now, approval));

    static bool IsUnchanged(string path, Snapshot now, Approval? approval) =>
        now.Hashes.TryGetValue(path, out var current) && approval is not null
        && approval.Files.TryGetValue(path, out var approved) && current == approved;

    static int MinimumAnswersToRead(Snapshot now, AskSettings settings, Approval? approval)
    {
        const int afterBigChanges = 73, afterSmallEdits = 45;
        if (now.IsUnread || approval is null || ChangedSettings(settings, approval.Settings).Any()) return afterBigChanges;

        var changed = ChangedFiles(now, approval).ToList();
        return changed.Count > 0 && changed.All(path =>
            path == ReferFile || path.StartsWith(ExplanationsFolder, StringComparison.Ordinal) || path.StartsWith(NoticesFolder, StringComparison.Ordinal))
            ? afterSmallEdits : afterBigChanges;
    }

    // ---- The approval record

    /// <summary>In practice, a practice approval or a real one will do: the one that fits the files, then the later review date.</summary>
    /// <param name="trouble">Why a record that is there does not count.</param>
    static Approval? FindApproval(string folder, Snapshot now, bool practice, Stopwatch waiting, out string? trouble)
    {
        var real = ReadApproval(folder, practice: false, waiting, out trouble);
        if (!practice) return real;
        var forPractice = ReadApproval(folder, practice: true, waiting, out var practiceTrouble);
        trouble = practiceTrouble ?? (forPractice is null ? trouble : null);
        return new[] { forPractice, real }.OfType<Approval>()
            .OrderByDescending(approval => approval.Fingerprint == now.Fingerprint)
            .ThenByDescending(approval => approval.CurrentReviewBy())
            .FirstOrDefault();
    }

    static string RecordPath(string folder, bool practice) => Path.Combine(folder, practice ? PracticeApprovalFile : ApprovalFile);

    /// <summary>The record as it is before anything is decided, so that Write can tell if someone else changed it since. Empty if there is none.</summary>
    static byte[] CurrentRecord(string folder, bool practice, Stopwatch waiting)
    {
        var file = RecordPath(folder, practice);
        if (!Path.Exists(file)) return [];
        if (TryRead(file, waiting, out var content, out var whyNot)) return content;
        throw new ApprovalRefusedException([$"{NotSaved} The record of the last approval could not be read. {whyNot}"]);
    }

    static Approval? ReadApproval(string folder, bool practice, Stopwatch waiting, out string? trouble)
    {
        trouble = null;
        var file = RecordPath(folder, practice);
        if (!Path.Exists(file)) return null;
        var waitingForRecord = new Stopwatch(); // its own, or a load that already waited for a page would not look twice
        while (true)
        {
            if (!TryRead(file, waiting, out var content, out var whyNot))
            {
                trouble = $"The record of the last approval could not be read. {whyNot}";
                return null;
            }

            try
            {
                var approval = JsonSerializer.Deserialize<Approval>(content, Json);
                // A practice record renamed to look real still says it is practice.
                if (approval is not null
                    && approval.Practice == practice
                    && approval.Fingerprint == FingerprintOf(approval.Files, approval.Settings)
                    && approval.IsInOrder())
                    return approval;
                break;
            }
            catch (JsonException)
            {
                // Someone may be approving right now, with the record half written, so look again.
                waitingForRecord.Start();
                if (!WaitALittle(waitingForRecord, PatienceWithRecord)) break;
            }
        }
        trouble = "The record of the last approval is damaged, so it does not count.";
        return null;
    }

    const string NotSaved = "The approval was not saved and does not count.";
    internal const long PlaceOfLock = 1L << 62;

    /// <summary>
    /// Writes the record in place. A new file moved here from elsewhere would keep the access rights of the place it came
    /// from, and the residents' Windows account might then not be able to read it.
    /// One writer at a time, in this program or another: the lock is on a byte far past the end, so it keeps no reader out.
    /// </summary>
    /// <param name="expected">The record this approval was decided on. If it is no longer that, someone else was first.</param>
    static void Write(string folder, Approval approval, byte[] expected, Stopwatch waiting)
    {
        if (OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Files cannot be locked in part there.");
        var path = RecordPath(folder, approval.Practice);
        var content = JsonSerializer.SerializeToUtf8Bytes(approval, Json);
        while (true)
        {
            try
            {
                using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, SharedWithAll);
                file.Lock(PlaceOfLock, 1);
                try
                {
                    var before = new byte[file.Length];
                    file.ReadExactly(before);
                    if (!before.AsSpan().SequenceEqual(expected))
                        throw new ApprovalRefusedException([$"{NotSaved} Someone else approved at the same moment. Look at the page again before you decide."]);
                    try
                    {
                        Replace(file, content);
                    }
                    catch (IOException)
                    {
                        Replace(file, before); // for example a full disk: keep the last approval if at all possible
                        throw;
                    }
                }
                finally
                {
                    file.Unlock(PlaceOfLock, 1);
                }
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (error is IOException && WaitALittle(waiting)) continue;
                throw new ApprovalRefusedException([error is IOException
                    ? $"{NotSaved} Close other programs that use the material folder, check that the disk is not full, and try again."
                    : $"{NotSaved} This Windows account is not allowed to change the record, or the record is marked read-only."]);
            }
        }
    }

    static void Replace(FileStream file, byte[] content)
    {
        file.Position = 0;
        file.Write(content);
        file.SetLength(content.Length);
        file.Flush(flushToDisk: true);
    }

    // ---- Reading the folder

    /// <summary>Keeps nobody out. A starting helper that could not open a file would take staff for residents.</summary>
    const FileShare SharedWithAll = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>False if this account may not read the file, or it still cannot be read when the patience for this load has run out.</summary>
    static bool TryRead(string path, Stopwatch waiting, out byte[] content, out string whyNot)
    {
        whyNot = "";
        while (true)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, SharedWithAll);
                using var copy = new MemoryStream();
                file.CopyTo(copy);
                content = copy.ToArray();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (error is IOException && WaitALittle(waiting)) continue;
                whyNot = WhyNot(error);
                content = [];
                return false;
            }
        }
    }

    static string WhyNot(Exception error) => error is IOException
        ? "Another program may be using it. Try again."
        : "This Windows account is not allowed to read it. Ask the person who looks after this computer.";

    static bool WaitALittle(Stopwatch waiting, TimeSpan? limit = null)
    {
        if (waiting.Elapsed > (limit ?? Patience)) return false;
        Thread.Sleep(30);
        return true;
    }

    static Snapshot Read(string folder, AskSettings settings, Stopwatch waiting)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var (problems, unread) = (new List<string>(), new List<string>());

        if (string.IsNullOrWhiteSpace(settings.AnswerModel)) problems.Add("The model that answers is not set.");
        if (string.IsNullOrWhiteSpace(settings.ReviewerModel)) problems.Add("The model that reviews is not set.");
        if (string.IsNullOrWhiteSpace(settings.RulesVersion)) problems.Add("The rules version is not set.");

        try
        {
            foreach (var (path, file, isLink) in FilesIn(new DirectoryInfo(folder), ""))
            {
                if (isLink)
                {
                    hashes[path] = "link";
                    problems.Add($"A link to somewhere else, which was not followed. Put the real one here: {(path == "" ? "the material folder" : path)}");
                }
                else if (!NotMaterial.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    ReadFile(file, path, waiting, hashes, texts, problems, unread);
                }
            }
        }
        catch (Exception error) when (error is DirectoryNotFoundException or ArgumentException)
        {
            problems.Add("The material folder is missing.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // What is in it is not known, so its files must not be reported as removed.
            unread.Add($"The material folder, or a folder in it, could not be opened. {WhyNot(error)}");
        }

        problems.AddRange(NameProblems(hashes.Keys));
        foreach (var needed in new[] { DocumentsFolder, ExplanationsFolder, NoticesFolder })
            if (!hashes.Keys.Any(path => path.StartsWith(needed, StringComparison.Ordinal))) problems.Add($"Missing: {needed} has no files.");

        var infos = ReadVersions(texts, problems);
        var topics = ReadTopics(texts, problems);
        var files = texts.Select(entry => entry.Key.StartsWith(DocumentsFolder, StringComparison.Ordinal)
            ? ReadDocument(entry.Key, entry.Value, infos, problems)
            : new MaterialFile(entry.Key, entry.Value, SendToClaude: false, UnchangedSinceApproval: false, Info: null)).ToList();

        return new Snapshot(hashes, FingerprintOf(hashes, settings), unread.Count > 0 ? unread : problems, unread.Count > 0, files, topics);
    }

    /// <summary>
    /// Every file, hidden ones too, and every link, which is named but never followed. A folder that cannot be opened is
    /// an error rather than a gap.
    /// </summary>
    static IEnumerable<(string Path, string File, bool IsLink)> FilesIn(DirectoryInfo folder, string path)
    {
        if (IsLink(folder))
        {
            yield return (path, folder.FullName, true);
            yield break;
        }

        var everything = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };
        foreach (var entry in folder.EnumerateFileSystemInfos("*", everything))
        {
            var entryPath = path == "" ? entry.Name : $"{path}/{entry.Name}";
            if (entry is DirectoryInfo inner)
            {
                foreach (var found in FilesIn(inner, entryPath)) yield return found;
            }
            else if (!AccessCheckFile().IsMatch(entry.Name))
            {
                yield return (entryPath, entry.FullName, IsLink(entry));
            }
        }
    }

    /// <summary>.NET gives a folder that does not exist every attribute at once, as -1.</summary>
    static bool IsLink(FileSystemInfo entry) =>
        (int)entry.Attributes != -1 && entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    internal static IEnumerable<string> NameProblems(IEnumerable<string> paths)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Where(path => path != ""))
        {
            if (!path.Split('/').All(PlainName().IsMatch))
                yield return $"File and folder names may only have the letters A to Z, digits, dots, hyphens and underscores. Rename: {path}";
            if (!seen.TryAdd(path, path))
                yield return $"Two names differ only in capital letters. Rename one: {seen[path]} and {path}";
        }
    }

    static void ReadFile(string file, string path, Stopwatch waiting,
        SortedDictionary<string, string> hashes, SortedDictionary<string, string> texts, List<string> problems, List<string> unread)
    {
        if (!TryRead(file, waiting, out var content, out var whyNot))
        {
            hashes[path] = "unreadable";
            unread.Add($"Could not be read: {path}. {whyNot}");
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

        if (send && Path.GetFileNameWithoutExtension(path).EndsWith(NotSent, StringComparison.OrdinalIgnoreCase))
        {
            send = false;
            problems.Add($"A file whose name ends in {NotSent} can never be marked \"yes\": {path}");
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
