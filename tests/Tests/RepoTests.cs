using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AidFormHelper.Tests;

/// <summary>
/// The code is public, and a mistake may be impossible to take back. These tests look through every
/// tracked file and everything ever committed. README.md lists what they cannot catch.
/// </summary>
public class RepoTests
{
    static readonly (string Kind, Regex Pattern)[] Forbidden =
    [
        ("key", new(@"sk-ant-[\w-]{10,}|gh[pousr]_\w{20,}|github_pat_\w{20,}|AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY")),
        ("key", new(@"(?i)(api[_-]?key|secret|password|token)[""']?\s*[:=]\s*[""'](?<item>[^""'\s]{12,})[""']")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:[\\/]{1,2}Users[\\/]|(?<![\w.])(/[a-z])?/(Users|home)/\w")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:\\{1,2}[\w .()-]{2,}\\")),
        ("local path", new(@"(?i)https?://[^\s""'<>]*?/(Users|home)/\w")),
        ("local path", new(@"(?i)(?<![a-z])[a-z]:/[\w .()-]{2,}/")),
        ("local path", new(@"(?i)(?<![\w.])/(mnt|cygdrive)/[a-z]/\w")),
        ("key", new(@"(?<![\w-])(sk-(proj-)?[A-Za-z0-9_]{24,}|sk_live_\w{20,}|AIza[\w-]{35}|xox[abposr]-[\w-]{10,}|ASIA[0-9A-Z]{16})")),
        ("SSN-shaped number", new(@"(?<![\d.-])(?!000)\d{3}\.\d{2}\.\d{4}(?![\d-]|\.\d)")),
        ("email address", new(@"(?i)(?<![\w.%+-])[\w.%+-]+@[a-z0-9-]+(\.[a-z0-9-]+)*\.[a-z]{2,}")),
        ("SSN-shaped number", new(@"(?<![\d-])(?!000)\d{3}([- ])\d{2}\1\d{4}(?![\d-])")),
    ];

    static readonly Regex KeptOut = new(
        @"(?i)^specs/|^docs/decisions/|(^|/)(calibration-draft\.md|go-live-record\.json|secrets\.json|\.env|[^/]+\.key)$");

    /// <summary>Addresses that belong to no one: made for hiding real ones, or reserved for examples (RFC 2606).</summary>
    static readonly Regex NobodysAddress = new(
        @"(?i)^([\w.+-]+@users\.noreply\.github\.com|noreply@(github|anthropic)\.com|.+@([a-z0-9-]+\.)*(example\.(com|net|org)|[a-z0-9-]+\.(example|test|invalid)))$");

    /// <summary>Everything else that may appear is listed one exact item at a time in public-items.txt.</summary>
    static readonly (string Kind, string Item)[] PublicItems =
        [.. File.ReadLines(Path.Combine(FindRepository(), "tests", "Tests", "public-items.txt"))
            .Where(line => line.Contains('|') && !line.StartsWith('#'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(entry => (entry[0], entry[1]))];

    static IEnumerable<string> KindsIn(string text, (string Kind, string Item)[] allowed) =>
        from rule in Forbidden
        from match in rule.Pattern.Matches(text)
        where !(rule.Kind == "email address" && NobodysAddress.IsMatch(match.Value))
        where !allowed.Any(entry => entry.Kind == rule.Kind && IsExactly(entry.Item, text, match, isPath: rule.Kind == "local path"))
        group match by rule.Kind into kind
        select kind.Key;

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
    public void Check16_PublicRepoClean() => Assert.Empty(Search(FindRepository()));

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
        Assert.Contains(Search(repository.Folder), found => found == $"{kind}: {file}"); // before any commit

        repository.Commit("second");
        repository.Git("rm", "-q", file);
        repository.Commit("third");
        Assert.Contains(Search(repository.Folder), found => found.StartsWith($"{kind}: {file} (in history")); // after deletion
    }

    [Theory]
    [InlineData("Write to ta@wabashtownship79.in.gov or trustee@wabashtownship79.in.gov.")]
    [InlineData("someone@example.org, someone@office.example.com, someone@township.test")]
    [InlineData(@"Print copies wait in C:\Windows\System32\spool\PRINTERS, or ""C:\\Windows\\System32\\spool\\PRINTERS\\"".")]
    [InlineData("C:/Program Files/dotnet and C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe")]
    [InlineData("var apiKey = \"ANTHROPIC_API_KEY\";")]
    [InlineData("000-12-3456, 765-555-0100, 01-20-2026")]
    public void Check16_PublicRepoClean_LetsOrdinaryTextPass(string text)
    {
        using var repository = new TemporaryRepository();
        repository.Write("notes.txt", text);
        repository.Git("add", "-A");
        repository.Commit("first");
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
    public void Check16_PublicRepoClean_CatchesWindowsTextAndCommitDetails()
    {
        using var repository = new TemporaryRepository();
        repository.Write("wide.txt", Unlisted, Encoding.Unicode);
        repository.Git("add", "-A");
        repository.Commit("Reported by " + Unlisted);

        var found = Search(repository.Folder);
        Assert.Contains("email address: wide.txt", found);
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
            repository.Write(item + ".txt", "fine");
            repository.Git("add", "-A");
            repository.Commit("second");
            repository.Git("rm", "-q", item + ".txt");
            repository.Commit("third");
        }
        else repository.Git(where, item);

        var found = Search(repository.Folder);
        Assert.Contains(found, place => place.StartsWith("email address: the name of"));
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

        void Look(byte[] content, string place)
        {
            // Dropping zero bytes makes Windows' two-byte text readable as well.
            var text = Encoding.Latin1.GetString(content).Replace("\0", "");
            found.AddRange(KindsIn(text, allowed).Select(kind => $"{kind}: {place}"));
        }

        if (Lines(Git(repository, null, "rev-parse", "--is-shallow-repository"))[0] != "false")
            found.Add("this copy holds only part of the history, so it cannot be searched in full");

        var tracked = Encoding.UTF8.GetString(Git(repository, null, "ls-files", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (var path in tracked)
        {
            if (KeptOut.IsMatch(path)) found.Add($"kept-out file: {path}");
            var file = Path.Combine(repository, path);
            if (File.Exists(file)) Look(File.ReadAllBytes(file), path);
        }

        var everPath = Lines(Git(repository, null, "-c", "core.quotepath=off", "log", "--all", "-m", "--root", "--name-only", "--format="));
        found.AddRange(everPath.Distinct().Where(path => KeptOut.IsMatch(path)).Select(path => $"kept-out file: {path} (in history)"));

        // Names are published too: files past and present, branches and tags.
        var refs = Lines(Git(repository, null, "for-each-ref", "--format=%(refname:short)"));
        foreach (var name in tracked.Concat(everPath).Concat(refs))
            found.AddRange(KindsIn(name, allowed).Select(kind => $"{kind}: the name of a file, branch or tag"));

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
            if (allowed.Contains(("old version", header[0]))) continue; // the id is made from the content, so it fits nothing else
            if (header[1] == "blob") Look(content, $"{names[header[0]]} (in history, {header[0][..8]})");
            else if (header[1] != "tree") Look(content, $"{header[1]} {header[0][..8]}");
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
