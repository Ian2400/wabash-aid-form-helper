using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AidFormHelper.Tests;

/// <summary>
/// The code is public, and a mistake may be impossible to take back. These tests look through every
/// tracked file and everything ever committed. README.md lists what they cannot catch.
/// </summary>
public class RepoTests
{
    // Text is searched one byte at a time, and a letter outside plain A to Z takes two to four bytes.
    const string Letter = "[a-z0-9_]";
    const string OtherLetter = @"(?:[\u00C3-\u00DF][\u0080-\u00BF]|[\u00E0\u00E1][\u0080-\u00BF]{2}|\u00F0[\u0090-\u00BF][\u0080-\u00BF]{2})";
    /// <summary>In Chinese, Japanese and Korean, one character can be a whole name.</summary>
    const string WholeName = @"(?:\u00E3[\u0081-\u00BF]|[\u00E4-\u00ED][\u0080-\u00BF])[\u0080-\u00BF]";
    /// <summary>What may stand between two letters, as in O'Brien, J. Smith or R&amp;D. The second choice is a curly apostrophe or a dash.</summary>
    const string Joint = @"(?:[ '`&.()+-]|\u00E2\u0080[\u0090-\u0099])";

    /// <summary>
    /// A folder at the top of a drive, even with nothing after it: it may be named for a person. Pictures, sounds and
    /// fonts hold something this short by chance, so it is for text only.
    /// </summary>
    static readonly Regex ShortDrivePath =
        new($@"(?i)(?<![a-z])[a-z]:[\\/]{{1,2}}({WholeName}|({Letter}|{OtherLetter}){Joint}{{0,3}}({Letter}|{OtherLetter}))");

    static readonly (string Kind, Regex Pattern)[] Forbidden =
    [
        ("key", new(@"sk-ant-[\w-]{10,}|gh[pousr]_\w{20,}|github_pat_\w{20,}|AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY")),
        ("key", new(@"(?i)(api[_-]?key|secret|password|token)[""']?\s*[:=]\s*[""'](?<item>[^""'\s]{12,})[""']")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:[\\/]{1,2}Users[\\/]|(?<![\w.])(/[a-z])?/(Users|home)/\w")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:\\{1,2}[\w .()-]{2,}\\")),
        ("local path", new(@"(?i)https?://[^\s""'<>]*?/(Users|home)/\w")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:/[\w .()-]{2,}/")),
        ("local path", ShortDrivePath),
        ("local path", new(@"(?i)(?<![\w.])/(mnt|cygdrive)/[a-z]/\w")),
        ("key", new(@"(?<![\w-])(sk-(proj-)?[A-Za-z0-9_]{24,}|sk_live_\w{20,}|AIza[\w-]{35}|xox[abposr]-[\w-]{10,}|ASIA[0-9A-Z]{16})")),

        ("email address", new(@"(?i)(?<![\w.%+-])[\w.%+-]+@[a-z0-9-]+(\.[a-z0-9-]+)*\.[a-z]{2,}")),
        // Only another digit right against it makes it a different number. A hyphen may join it to a word.
        ("SSN-shaped number", new(@"(?<!\d)(?!000)\d{3}([- .])\d{2}\1\d{4}(?!\d)")),
    ];

    static readonly Regex KeptOut = new(
        @"(?i)^specs/|^docs/decisions/|(^|/)(calibration-draft\.md|go-live-record\.json|[^/]*approval[^/]*\.json(?![^/]*\.cs$)([^a-z/][^/]*)?|secrets\.json|\.env|[^/]+\.key)$");

    /// <summary>Addresses that belong to no one: made for hiding real ones, or reserved for examples (RFC 2606).</summary>
    static readonly Regex NobodysAddress = new(
        @"(?i)^([\w.+-]+@users\.noreply\.github\.com|noreply@(github|anthropic)\.com|.+@([a-z0-9-]+\.)*(example\.(com|net|org)|[a-z0-9-]+\.(example|test|invalid)))$");

    /// <summary>Everything else that may appear is listed one exact item at a time in public-items.txt.</summary>
    static readonly (string Kind, string Item)[] PublicItems =
        [.. File.ReadLines(Path.Combine(FindRepository(), "tests", "Tests", "public-items.txt"))
            .Where(line => line.Contains('|') && !line.StartsWith('#'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(entry => (entry[0], entry[1]))];

    /// <param name="content">The file the text is from. Leave it out for names and messages, which are always text.</param>
    static IEnumerable<(string Kind, int Line)> KindsIn(string text, (string Kind, string Item)[] allowed, byte[]? content = null) =>
        from rule in Forbidden
        let matches = rule.Pattern.Matches(text)
        where matches.Count > 0 && (rule.Pattern != ShortDrivePath || content is null || IsText(content))
        from match in matches
        where !(rule.Kind == "email address" && NobodysAddress.IsMatch(match.Value))
        where !allowed.Any(entry => entry.Kind == rule.Kind && IsExactly(entry.Item, text, match, isPath: rule.Kind == "local path"))
        group match by rule.Kind into kind
        select (kind.Key, text.AsSpan(0, kind.Min(match => match.Index)).Count('\n') + 1);

    /// <summary>
    /// False only if more than 1 in 25 characters is one that text never holds, read as bytes and as Windows' two-byte
    /// text both ways round. Most pictures, sounds and fonts are far above that. Anything in doubt is text.
    /// </summary>
    static bool IsText(byte[] content)
    {
        if (content is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return true; // the mark that starts two-byte text
        return new[] { Encoding.Latin1, Encoding.Unicode, Encoding.BigEndianUnicode }.Any(encoding =>
        {
            int all = 0, never = 0;
            foreach (var character in encoding.GetString(content).EnumerateRunes())
            {
                all++;
                if (character == Rune.ReplacementChar
                    || Rune.GetUnicodeCategory(character) is UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse
                    // 0x80 to 0x9F are ordinary parts of letters in UTF-8.
                    || character.Value is < 0x20 and not ('\t' or '\n' or '\r' or '\f' or '\b' or 0x1B) or 0x7F) never++;
            }
            return never * 25L <= all;
        });
    }

    static bool IsExactly(string item, string text, Match match, bool isPath)
    {
        if (!isPath)
            return item.Equals(match.Groups["item"].Success ? match.Groups["item"].Value : match.Value, StringComparison.OrdinalIgnoreCase);

        // A pattern stops at a path's first folder, so this reads on: the listed path has to be all there is.
        // Either slash will do, single or doubled, as in code.
        var path = string.Join(@"[\\/]{1,2}", item.Split('\\', '/').Select(Regex.Escape));
        const string andNoMore = @"[\\/]{0,2}(?![\w%~$\\/?#=&+@({[-]|\.[\w.\\/]|[\w .()-]*[\\/])";
        return Regex.IsMatch(text[match.Index..], "^" + path + andNoMore, RegexOptions.IgnoreCase);
    }

    [Fact]
    public void Check16_PublicRepoClean()
    {
        var found = Search(FindRepository());
        Assert.True(found.Count == 0, Report(found));
    }

    /// <summary>Everything found and where, and what to do about it.</summary>
    static string Report(List<string> found)
    {
        var report = "Do not upload. This must not be in a public repository:\n" + string.Join('\n', found)
            + "\n\nDo not paste this output in public."
            + "\n\nIf it is a real leak, such as a key or a person's details, stop and ask for help. "
            + "Changing or deleting the file does not remove it from older versions, marked \"in history\"."
            + "\n\nIf a person has looked and the text in a file is harmless, but it is already committed, add this line to tests/Tests/public-items.txt:"
            + "\nold version | the full git ID | why it is harmless"
            + "\nTo get the full ID, run git rev-parse with the short ID, or git hash-object with the file's name. "
            + "The line turns off every rule for the text in that one version, keys included. Any change to the file is checked again. "
            + "It does not cover the file's name or a commit.";
        if (found.Any(item => item.StartsWith("local path")))
            report += "\n\nA local path is most often a single letter, a colon and a slash, then a name. "
                + "If yours is not a folder, such as a line break in code right after \"Plan B:\", put a space after the colon.";
        if (found.Any(item => item.Contains("git ID")))
            report += "\n\nA git ID in place of a name means that the name itself must not be shown. "
                + "To see it, run git ls-files -s, or git log --all --raw --find-object= with the ID.";
        return report;
    }

    [Fact]
    public void Check16_PublicRepoClean_SaysWhereAPathIsAndHowToRewordIt()
    {
        using var repository = new TemporaryRepository();
        repository.Write("notes.txt", "fine\nPlan B:" + @"\nNone");
        repository.Git("add", "-A");
        var report = Report(Search(repository.Folder));
        Assert.Contains("local path: notes.txt, line 2", report);
        Assert.Contains("put a space after the colon", report);
        Assert.Contains("Do not paste this output in public.", report);
        Assert.Contains("stop and ask for help", report);
        Assert.Contains("old version | the full git ID", report);
        Assert.DoesNotContain("nNone", report);
        Assert.DoesNotContain("put a space", Report(["email address: notes.txt, line 1"]));
    }

    /// <summary>At the township's own address, but not one of its listed office addresses.</summary>
    static readonly string Unlisted = "someone" + "@wabashtownship79.in.gov";

    public static TheoryData<string, string, string> Planted => new()
    {
        // Each is put together here so that this file does not hold a forbidden item itself.
        { "key", "notes.txt", "sk-" + "ant-api03-madeupmadeup" },
        { "key", "notes.txt", "api_key = " + "\"madeupmadeup\"" },
        { "key", "notes.txt", "-----BEGIN " + "RSA PRIVATE KEY-----" },
        { "local path", "notes.txt", "C:" + @"\Users\someone\file.txt" },
        { "local path", "notes.txt", "\"C:" + @"\\Users\\someone\\file.txt""" },
        { "local path", "notes.txt", "/c/Us" + "ers/someone/file.txt" },
        { "local path", "notes.txt", "D:" + @"\Work\file.txt" },
        { "email address", "notes.txt", Unlisted },
        { "SSN-shaped number", "notes.txt", "123" + "-45-6789" },
        { "kept-out file", "specs/plan.md", "plan" },
        { "kept-out file", "docs/decisions/questions.md", "questions" },
        { "kept-out file", "calibration-draft.md", "draft" },
        { "kept-out file", "go-live-record.json", "{}" },
        { "kept-out file", "approval.json", "{}" },
        { "kept-out file", "material/approval.json", "{}" },
        { "kept-out file", "material/approval-practice.json", "{}" },
        { "kept-out file", "some/other/folder/Approval-Practice.json", "{}" },
        { "kept-out file", "material/approval.json.bak", "{}" },
        { "kept-out file", "approval - Copy.json", "{}" },
        { "kept-out file", "a/b/approval (1).json", "{}" },
        { "kept-out file", "approval_practice.json", "{}" },
        { "kept-out file", "APPROVAL.JSON~", "{}" },
        { "kept-out file", "Copy of approval.json", "{}" },
        { "kept-out file", "material/Old-Approval.json", "{}" },
        { "SSN-shaped number", "notes.txt", "SSN-" + "123" + "-45-6789" },
        { "SSN-shaped number", "notes.txt", "123" + "-45-6789-janedoe" },
        { "SSN-shaped number", "notes.txt", "form2-" + "123" + "-45-6789-1" },
        { "SSN-shaped number", "notes.txt", "id-" + "123" + ".45.6789-x" },
        { "local path", "notes.txt", "D:" + @"\Jane Doe" },
        { "local path", "notes.txt", "E:" + @"\janedoe" },
        { "local path", "notes.txt", "\"E:" + @"\\janedoe""" },
        { "local path", "notes.txt", "saved in E:" + "/janedoe." },
        { "local path", "notes.txt", "D:" + @"\Zoë" },
        { "local path", "notes.txt", "D:" + @"\Élodie" },
        { "local path", "notes.txt", "D:" + @"\O'Brien\x.txt" },
        { "local path", "notes.txt", "D:" + @"\O’Brien" },
        { "local path", "notes.txt", "D:" + @"\D'Angelo\taxes.pdf" },
        { "local path", "notes.txt", "D:" + @"\J. Smith" },
        { "local path", "notes.txt", "\"D:" + @"\\J. Smith""" },
        { "local path", "notes.txt", "D:" + @"\A-Team" },
        { "local path", "notes.txt", "D:" + @"\R&D\x" },
        { "local path", "notes.txt", "E:" + "/Жанна" }, // Russian
        { "local path", "notes.txt", "D:" + @"\Γιώργος" }, // Greek
        { "local path", "notes.txt", "D:" + @"\محمد" }, // Arabic
        { "local path", "notes.txt", "D:" + @"\अमित" }, // Hindi
        { "local path", "notes.txt", "D:" + @"\王" }, // Chinese
        { "local path", "notes.txt", "D:" + @"\김민준" }, // Korean
        { "local path", "notes.txt", "D:" + @"\nSmith" }, // looks like a line break in code
        { "local path", "notes.txt", "/mn" + "t/c/Us" + "ers/someone/file.txt" },
        { "local path", "notes.txt", "/cygd" + "rive/d/work/file.txt" },
        { "local path", "notes.txt", "D:" + "/Work/things/file.txt" },
        { "key", "notes.txt", "sk-" + "proj-madeupmadeupmadeupmadeup" },
        { "key", "notes.txt", "sk_" + "live_madeupmadeupmadeupmadeup" },
        { "key", "notes.txt", "AI" + "za" + new string('m', 35) },
        { "key", "notes.txt", "xo" + "xb-0000000000-madeup" },
        { "key", "notes.txt", "AS" + "IAMADEUPMADEUP0000" },
        { "SSN-shaped number", "notes.txt", "123" + ".45.6789" },
        // Look-alikes of the harmless items that must still be caught.
        { "email address", "notes.txt", "xta" + "@wabashtownship79.in.gov" },
        { "email address", "notes.txt", "ta@wabashtownship79.in.gov, " + Unlisted },
        { "email address", "notes.txt", "someone" + "@example.org.madeup.com" },
        { "email address", "notes.txt", "noreply" + "@anthropic.com.madeup.com" },
        { "local path", "notes.txt", "C:" + @"\Windows Backup\someone\file.txt" },
        { "local path", "notes.txt", "see /ho" + "me/someone/file.txt" },
        { "key", "notes.txt", "api_key = " + "\"MADEUP9KEY_MADEUP8\"" },
        { "key", "notes.txt", "apiKey = \"ANTHROPIC_API_KEY\"; password = " + "\"madeupmadeup\"" },
        { "key", "notes.txt", "password = " + "\"SUMMER_HOUSE_BLUE\"" },
        { "local path", "notes.txt", "C:" + @"\Windows\Temp\janedoe\notes.txt" },
        { "local path", "notes.txt", "C:" + @"\Windows\..\Us" + @"ers\janedoe\notes.txt" },
        { "local path", "notes.txt", "C:" + @"\Program Files (x86)\janedoe\notes.txt" },
        { "local path", "notes.txt", "C:" + @"\Program Files\dotnet\janedoe" },
        { "local path", "notes.txt", "C:" + @"\Program Files\dotnet\..\janedoe" },
        { "local path", "notes.txt", "C:" + @"\Program Files\dotnet of janedoe\notes.txt" },
        { "local path", "notes.txt", "<img src=\"/ho" + "me/janedoe/notes.txt\">" },
        { "local path", "notes.txt", "copy --src=/ho" + "me/janedoe/notes.txt" },
        { "local path", "notes.txt", "<a href=\"/ho" + "me/janedoe/notes.txt\">" },
        { "local path", "notes.txt", "[Notes](/ho" + "me/janedoe/notes.txt)" },
        { "local path", "notes.txt", "https://township.example/ho" + "me/janedoe/notes.txt" },
    };

    [Theory]
    [MemberData(nameof(Planted))]
    public void Check16_PublicRepoClean_CatchesAPlantedItem(string kind, string file, string text)
    {
        using var repository = new TemporaryRepository();
        repository.Write("fine.txt", "SSN 000-12-3456, noreply@anthropic.com, 1+me@users.noreply.github.com");
        repository.Git("add", "-A");
        repository.Commit("first");
        Assert.Empty(Search(repository.Folder));

        repository.Write(file, text);
        repository.Git("add", "-A");
        // A kept-out file's own name is the problem, so its git ID stands in for it.
        var place = kind == "kept-out file" ? $"{kind}: git ID " : $"{kind}: {file}";
        var staged = Search(repository.Folder); // before any commit
        Assert.Contains(staged, found => found.StartsWith(place) && !found.Contains("in history"));

        repository.Commit("second");
        repository.Git("rm", "-q", file);
        repository.Commit("third");
        var deleted = Search(repository.Folder);
        Assert.Contains(deleted, found => found.StartsWith(place) && found.Contains("(in history"));
        if (kind == "kept-out file") Assert.DoesNotContain(staged.Concat(deleted), found => found.Contains(file));
    }

    [Theory]
    [InlineData("Write to ta@wabashtownship79.in.gov or trustee@wabashtownship79.in.gov.")]
    [InlineData("someone@example.org, someone@office.example.com, someone@township.test")]
    [InlineData(@"Print copies wait in C:\Windows\System32\spool\PRINTERS, or ""C:\\Windows\\System32\\spool\\PRINTERS\\"".")]
    [InlineData("C:/Program Files/dotnet and C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe")]
    [InlineData("var apiKey = \"ANTHROPIC_API_KEY\";")]
    [InlineData("000-12-3456, SSN-000-12-3456-made-up, 765-555-0100, 1-765-555-0100, 01-20-2026, 2026-01-20-1530")]
    [InlineData("Longer numbers: part 5" + "123-45-" + "6789 and part 123-45-" + "67890")]
    [InlineData("Drives D:\\ and E:\\, https://township.example/page, a:\\n, version 10.0.26100.1234")]
    [InlineData("Plan B: \\nNone, Q: \\tWhat, \"type\": \"a: /bc\", Grade K: /12, “D:\\” and E:\\ – both, D:\\… or E:/.")]
    public void Check16_PublicRepoClean_LetsOrdinaryTextPass(string text)
    {
        using var repository = new TemporaryRepository();
        repository.Write("notes.txt", text);
        repository.Git("add", "-A");
        repository.Commit("first");
        Assert.Empty(Search(repository.Folder));
    }

    /// <summary>They hold the names of the approver and of whoever read the test answers.</summary>
    [Theory]
    [InlineData("approval.json")]
    [InlineData("approval-practice.json")]
    [InlineData("approval.json.bak")]
    [InlineData("approval - Copy.json")]
    [InlineData("approval (1).json")]
    [InlineData("approval_practice.json")]
    [InlineData("APPROVAL.JSON")]
    [InlineData("approval.json~")]
    [InlineData("Copy of approval.json")]
    [InlineData("old-approval.json")]
    public void Check16_PublicRepoClean_GitLeavesApprovalRecordsOutOfEveryFolder(string name)
    {
        using var repository = new TemporaryRepository();
        File.Copy(Path.Combine(FindRepository(), ".gitignore"), Path.Combine(repository.Folder, ".gitignore"));
        repository.Write("material/versions.txt", "kept");
        foreach (var folder in new[] { "", "material/", "src/App/", "a/b/c/" }) repository.Write(folder + name, "{}");
        repository.Git("-c", "core.excludesFile=", "add", "-A"); // without this computer's own ignore list
        Assert.Equal([".gitignore", "material/versions.txt"], Lines(Git(repository.Folder, null, "ls-files")));
    }

    [Fact]
    public void Check16_PublicRepoClean_LetsCodeAboutApprovalPass()
    {
        string[] code = ["src/Approval.Json.cs", "src/Approval.JsonFormat.cs", "src/Approval.cs", "tests/ApprovalTests.cs", "tests/approval.html"];
        using var repository = new TemporaryRepository();
        File.Copy(Path.Combine(FindRepository(), ".gitignore"), Path.Combine(repository.Folder, ".gitignore"));
        foreach (var file in code) repository.Write(file, "fine");
        repository.Git("-c", "core.excludesFile=", "add", "-A");
        Assert.Equal([".gitignore", .. code], Lines(Git(repository.Folder, null, "ls-files")));
        Assert.Empty(Search(repository.Folder));
    }

    /// <summary>An entry allows that one path and nothing beneath it, even if someone lists too much.</summary>
    [Theory]
    [InlineData("C:|Users", "C:|Users|janedoe|notes.txt", false)]
    [InlineData("|home|help", "|home|helpjanedoe", false)]
    [InlineData("|home|help", "|home|help|janedoe", false)]
    [InlineData("|home|help", "|home|help?who=janedoe", false)]
    [InlineData("|home|help", "|home|help", true)]
    public void Check16_PublicRepoClean_AnAllowedPathIsThatPathOnly(string entry, string text, bool passes)
    {
        using var repository = new TemporaryRepository();
        repository.Write("notes.txt", $"<a href=\"{text.Replace('|', '/')}\">");
        repository.Git("add", "-A");
        Assert.Equal(passes, Search(repository.Folder, [("local path", entry.Replace('|', '/'))]).Count == 0);
    }

    [Fact]
    public void Check16_PublicRepoClean_AnAllowedOldVersionCoversNothingElse()
    {
        using var repository = new TemporaryRepository();
        foreach (var text in new[] { "one " + Unlisted, "two " + Unlisted, "fine" })
        {
            repository.Write("notes.txt", text);
            repository.Git("add", "-A");
            repository.Commit("a version");
        }
        var first = Lines(Git(repository.Folder, null, "rev-parse", "HEAD~2:notes.txt"))[0];
        Assert.Equal(2, Search(repository.Folder, []).Count);
        Assert.Single(Search(repository.Folder, [("old version", first)]));
    }

    [Fact]
    public void Check16_PublicRepoClean_LooksForShortDrivePathsInTextOnly()
    {
        // Every byte there is, in order, as in no text. The path is the kind that turns up in pictures by chance.
        var chance = "D:" + @"\ab";
        var everyByte = string.Concat(Enumerable.Range(0, 256).Select(value => (char)value));
        var binary = everyByte + chance + everyByte;
        using var repository = new TemporaryRepository();
        repository.Write("picture.jpg", binary, Encoding.Latin1);
        repository.Git("add", "-A");
        repository.Commit("first");
        Assert.Empty(Search(repository.Folder));

        repository.Write("long.jpg", everyByte + "D:" + @"\Jane Doe\x" + everyByte, Encoding.Latin1);
        repository.Write("mail.jpg", binary + Unlisted, Encoding.Latin1);
        repository.Write("marked.txt", "see " + chance, Encoding.Unicode);
        repository.Write("unmarked.txt", "see " + chance, new UnicodeEncoding(bigEndian: false, byteOrderMark: false));
        repository.Write("other-way-round.txt", "see " + chance, new UnicodeEncoding(bigEndian: true, byteOrderMark: false));
        repository.Write("doubtful.txt", new string('a', 100) + "\0\u0001" + chance);
        repository.Git("add", "-A");
        Assert.Equal(
            ["email address: mail.jpg", "local path: doubtful.txt", "local path: long.jpg", "local path: marked.txt",
                "local path: other-way-round.txt", "local path: unmarked.txt"],
            Search(repository.Folder).Where(found => !found.Contains("in history")).Select(found => found.Split(',')[0]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Check16_PublicRepoClean_AListedCommitIsStillChecked()
    {
        using var repository = new TemporaryRepository();
        repository.Write("fine.txt", "fine");
        repository.Git("add", "-A");
        repository.Commit("Reported by " + Unlisted);
        var commit = Lines(Git(repository.Folder, null, "rev-parse", "HEAD"))[0];
        Assert.StartsWith($"email address: commit {commit[..8]}", Assert.Single(Search(repository.Folder, [("old version", commit)])));
    }

    /// <summary>Text that is easy to mistake for something else: other alphabets, old Windows letters, stray characters.</summary>
    [Fact]
    public void Check16_PublicRepoClean_TakesRealTextForText()
    {
        var russian = string.Concat(Enumerable.Repeat("Заявление на помощь подаётся в офис.\n", 500));
        var chinese = string.Concat(Enumerable.Repeat("请把申请表交给办公室。\n", 500));
        var stray = string.Concat(Enumerable.Repeat("An old printer file with a page mark.\u0001\u000B\0\n", 500));
        var path = "D:" + @"\ab";
        using var repository = new TemporaryRepository();
        repository.Write("chinese.txt", chinese + path);
        repository.Write("chinese-two-byte.txt", chinese + path, new UnicodeEncoding(bigEndian: false, byteOrderMark: false));
        repository.Write("empty-but-path.txt", path);
        repository.Write("old-windows.txt", string.Concat(Enumerable.Repeat("Café, naïve, Zoë, señor, \u0080 5 \u0093so\u0094\r\n", 500)) + path, Encoding.Latin1);
        repository.Write("russian.txt", russian + path);
        repository.Write("russian-two-byte.txt", russian + path, new UnicodeEncoding(bigEndian: true, byteOrderMark: false));
        repository.Write("stray.txt", stray + path);
        repository.Git("add", "-A");
        var missed = Directory.GetFiles(repository.Folder).Select(Path.GetFileName)
            .Where(name => !Search(repository.Folder).Any(found => found.StartsWith($"local path: {name}, ")));
        Assert.Empty(missed);
    }

    [Fact]
    public void Check16_PublicRepoClean_AListedVersionPassesUntilTheFileChanges()
    {
        using var repository = new TemporaryRepository();
        repository.Git("config", "core.autocrlf", "true"); // as on most Windows computers, where git stores other line ends
        var text = "D:" + "\\ab\r\n" + Unlisted + "\r\n";
        repository.Write("é notes.txt", text);
        repository.Git("add", "-A");
        repository.Commit("first");
        Assert.Equal(4, Search(repository.Folder, []).Count); // two kinds, now and in history

        (string, string)[] listed = [("old version", Lines(Git(repository.Folder, null, "rev-parse", "HEAD:é notes.txt"))[0])];
        Assert.Empty(Search(repository.Folder, listed));

        repository.Write("é notes.txt", text + ".");
        Assert.Equal(2, Search(repository.Folder, listed).Count); // before it is staged
        repository.Git("add", "-A");
        repository.Commit("second");
        Assert.Equal(4, Search(repository.Folder, listed).Count);
    }

    [Fact]
    public void Check16_PublicRepoClean_CatchesWindowsTextAndCommitDetails()
    {
        using var repository = new TemporaryRepository();
        repository.Write("wide.txt", Unlisted, Encoding.Unicode);
        repository.Git("add", "-A");
        repository.Commit("Reported by " + Unlisted);

        var found = Search(repository.Folder);
        Assert.Contains("email address: wide.txt, line 1", found);
        Assert.Contains(found, item => item.StartsWith("email address: commit "));
    }

    [Theory]
    [InlineData("file")]
    [InlineData("branch")]
    [InlineData("tag")]
    public void Check16_PublicRepoClean_CatchesAnItemInAName(string where)
    {
        var item = Unlisted;
        using var repository = new TemporaryRepository();
        repository.Write("fine.txt", "fine");
        repository.Git("add", "-A");
        repository.Commit("first");
        if (where == "file")
        {
            repository.Write(item + ".txt", item);
            repository.Git("add", "-A");
            repository.Commit("second");
            var present = Search(repository.Folder);
            Assert.Contains(present, place => place.StartsWith("email address: git ID ") && !place.Contains("in history"));
            Assert.DoesNotContain(present, place => place.Contains(item));
            repository.Git("rm", "-q", item + ".txt");
            repository.Commit("third");
        }
        else repository.Git(where, item);

        var found = Search(repository.Folder);
        Assert.Contains(found, place => Regex.IsMatch(place, "^email address: the name of .* git ID [0-9a-f]{8}$"));
        if (where == "file") Assert.Contains(found, place => Regex.IsMatch(place, @"^email address: git ID [0-9a-f]{8} \(in history"));
        Assert.DoesNotContain(found, place => place.Contains(item));
    }

    [Fact]
    public void Check16_PublicRepoClean_CatchesStagedTextLaterEditedAway()
    {
        using var repository = new TemporaryRepository();
        repository.Write("notes.txt", Unlisted);
        repository.Git("add", "-A");
        repository.Write("notes.txt", "fine");
        Assert.NotEmpty(Search(repository.Folder));
    }

    [Fact]
    public void Check16_PublicRepoClean_RefusesAShallowCopy()
    {
        using var repository = new TemporaryRepository();
        using var copy = new TemporaryRepository();
        foreach (var message in new[] { "first", "second" })
        {
            repository.Write("fine.txt", message);
            repository.Git("add", "-A");
            repository.Commit(message);
        }
        copy.Git("fetch", "-q", "--depth", "1", new Uri(repository.Folder).AbsoluteUri, "HEAD");
        copy.Git("checkout", "-q", "FETCH_HEAD");
        Assert.Contains(Search(copy.Folder), found => found.Contains("only part of the history"));
    }

    /// <summary>Says what kind of item is where, never the item itself, so a test log cannot leak it.</summary>
    static List<string> Search(string repository, (string Kind, string Item)[]? allowed = null)
    {
        allowed ??= PublicItems;
        var found = new List<string>();

        // Rules see a name as they see text, one byte at a time.
        IEnumerable<string> KindsInName(string name) =>
            KindsIn(Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(name)), allowed).Select(item => item.Kind);

        // A name that breaks a rule is never shown.
        string Shown(string path, string id) =>
            KeptOut.IsMatch(path) || KindsInName(path).Any() ? $"git ID {id[..8]}" : path;

        void Look(byte[] content, string place, bool isFile = true)
        {
            // Dropping zero bytes makes Windows' two-byte text readable as well.
            var text = Encoding.Latin1.GetString(content).Replace("\0", "");
            found.AddRange(KindsIn(text, allowed, isFile ? content : null).Select(item => $"{item.Kind}: {place}, line {item.Line}"));
        }

        if (Lines(Git(repository, null, "rev-parse", "--is-shallow-repository"))[0] != "false")
            found.Add("this copy holds only part of the history, so it cannot be searched in full");

        // "mode id stage", a tab and the path
        var tracked = Encoding.UTF8.GetString(Git(repository, null, "ls-files", "-s", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t', 2)).Select(parts => (Path: parts[1], Id: parts[0].Split(' ')[1])).ToList();
        found.AddRange(tracked.Where(file => KeptOut.IsMatch(file.Path)).Select(file => $"kept-out file: {Shown(file.Path, file.Id)}"));

        // Git names the files as they are now, changed or not, so that a listed version stops passing once it is changed.
        var present = tracked.Where(file => File.Exists(Path.Combine(repository, file.Path))).ToList();
        var idsNow = Lines(Git(repository, string.Concat(present.Select(file => file.Path + "\n")), "hash-object", "--stdin-paths"));
        foreach (var (file, idNow) in present.Zip(idsNow))
            if (!allowed.Contains(("old version", idNow)))
                Look(File.ReadAllBytes(Path.Combine(repository, file.Path)), Shown(file.Path, idNow));

        // Pairs of ":mode mode old-id new-id change" and a path. A deleted file's new id is all zeros.
        var changes = Encoding.UTF8.GetString(Git(repository, null, "log", "--all", "-m", "--root", "--raw", "--no-abbrev", "--no-renames", "-z", "--format="))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var ever = changes.Chunk(2).Select(pair => (Path: pair[1], Ids: pair[0].Split(' ')))
            .Select(change => (change.Path, Id: change.Ids[3].Trim('0') == "" ? change.Ids[2] : change.Ids[3])).DistinctBy(change => change.Path).ToList();
        found.AddRange(ever.Where(file => KeptOut.IsMatch(file.Path)).Select(file => $"kept-out file: {Shown(file.Path, file.Id)} (in history)"));

        // Names are published too: files past and present, branches and tags.
        foreach (var (path, id) in tracked.Concat(ever).DistinctBy(file => file.Path))
            found.AddRange(KindsInName(path).Select(kind => $"{kind}: the name of the file with git ID {id[..8]}"));
        foreach (var branchOrTag in Lines(Git(repository, null, "for-each-ref", "--format=%(objectname) %(refname:short)")).Select(line => line.Split(' ', 2)))
            found.AddRange(KindsInName(branchOrTag[1]).Select(kind => $"{kind}: the name of the branch or tag at git ID {branchOrTag[0][..8]}"));

        // Every commit, tag and file version ever committed or staged: "id path", or just "id" for a commit.
        var names = Lines(Git(repository, null, "-c", "core.quotepath=off", "rev-list", "--all", "--indexed-objects", "--objects"))
            .Select(line => line.Split(' ', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "");
        var all = Git(repository, string.Join('\n', names.Keys) + "\n", "cat-file", "--batch");
        for (var at = 0; at < all.Length;)
        {
            var endOfHeader = Array.IndexOf(all, (byte)'\n', at);
            var header = Encoding.ASCII.GetString(all, at, endOfHeader - at).Split(' '); // id, type, size
            var content = all.AsSpan(endOfHeader + 1, int.Parse(header[2])).ToArray();
            at = endOfHeader + 1 + content.Length + 1;
            if (header[1] == "blob" && allowed.Contains(("old version", header[0]))) continue; // files only; the id is made from the content, so it fits nothing else
            if (header[1] == "blob") Look(content, $"{Shown(names[header[0]], header[0])} (in history, {header[0][..8]})");
            else if (header[1] != "tree") Look(content, $"{header[1]} {header[0][..8]}", isFile: false);
        }
        return found;
    }

    static string[] Lines(byte[] output) =>
        Encoding.UTF8.GetString(output).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Path.Exists(Path.Combine(folder.FullName, ".git"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Run this test inside the project's git folder.");
    }

    static byte[] Git(string repository, string? input, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", ["-C", repository, .. arguments])
        {
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false), // or a name with an accent would not reach git whole
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var git = Process.Start(start)!;
        var errors = git.StandardError.ReadToEndAsync();
        var sending = Task.Run(() =>
        {
            git.StandardInput.Write(input);
            git.StandardInput.Close();
        });
        using var output = new MemoryStream();
        git.StandardOutput.BaseStream.CopyTo(output);
        git.WaitForExit();
        sending.Wait();
        Assert.True(git.ExitCode == 0, errors.Result);
        return output.ToArray();
    }

    sealed class TemporaryRepository : IDisposable
    {
        readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("helper-test-");

        public TemporaryRepository() => Git("init", "-q");

        public string Folder => folder.FullName;

        public void Git(params string[] arguments) => RepoTests.Git(Folder, null, arguments);

        public void Commit(string message) => Git(
            "-c", "user.name=Test", "-c", "user.email=test@users.noreply.github.com", "-c", "commit.gpgsign=false",
            "commit", "-q", "-m", message);

        public void Write(string path, string text, Encoding? encoding = null)
        {
            var file = Path.Combine(Folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text, encoding ?? new UTF8Encoding(false));
        }

        public void Dispose()
        {
            // Git marks its files read-only, which stops Windows from deleting them.
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.Attributes = FileAttributes.Normal;
            folder.Delete(recursive: true);
        }
    }
}
