using System.Diagnostics;
using System.Text;
using AidFormHelper.Material;

namespace AidFormHelper.Tests.Material;

/// <summary>Approval of the material, tried on a small made-up folder. Nothing here is the township's.</summary>
public sealed class ApprovalTests : IDisposable
{
    static readonly AskSettings Settings = new("model-a", "model-r", "rules-1");
    static readonly DateOnly Today = new(2030, 6, 1);
    static readonly DateOnly ReviewBy = new(2030, 12, 31);

    readonly string folder = Directory.CreateTempSubdirectory("material-").FullName;

    public ApprovalTests() => WriteSample(folder);

    public void Dispose()
    {
        // git marks its own files read-only, and Windows will not delete those.
        foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(folder, recursive: true);
    }

    static void WriteSample(string folder)
    {
        void Add(string path, string text)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
        Add("documents/rules.txt", "Send to Claude: yes\n\nBring a made-up paper.\nThen wait.\n");
        Add("documents/table.txt", "Send to Claude: no\n\nMade-up limit: 12 beans\n");
        Add("versions.txt", "# a note\nrules.txt | Made-up rules | 1 | 2030-01-02 | nowhere\ntable.txt | Made-up table | 1 | 2030-01-02 | nowhere\n");
        Add("refer-to-staff.txt", "Hours | hours; open | Two papers disagree.\n");
        Add("explanations/name.txt", "Write your name.\n");
        Add("explanations/address.txt", "Write where you live.\n");
        Add("notices/opening.txt", "This is a computer.\n");
    }

    string At(string path) => Path.Combine(folder, path);

    MaterialSet Load(bool practice = false, AskSettings? settings = null, DateOnly? today = null) =>
        MaterialStore.Load(folder, settings ?? Settings, practice, today ?? Today);

    TestReport GoodReport() => new(Load().Fingerprint, true, true, 73, 73, "Made-up Reader", Practice: false);

    void Approve(TestReport? report = null, bool practice = false, string approver = "Made-up Approver", DateOnly? reviewBy = null, AskSettings? settings = null) =>
        MaterialStore.Approve(folder, settings ?? Settings, report ?? GoodReport(), approver, reviewBy ?? ReviewBy, practice, Today);

    static IReadOnlyList<string> Changes(MaterialSet material) => Assert.IsType<MaterialState.Pending>(material.State).Changes;

    [Fact]
    public void Check19_OnlyApprovedMaterial()
    {
        Assert.Equal(["This material has not been approved."], Changes(Load()));
        Assert.Null(Load().ExplanationFor("name"));

        Approve();

        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
        Assert.False(Load().PracticeOnly);
        Assert.Equal("Write your name.\n", Load().ExplanationFor("name"));
        // The public Load uses today's date. These approvals start in 2030, so it must not accept them early.
        Assert.Contains("date", Assert.Single(Changes(MaterialStore.Load(folder, Settings))));
    }

    public static TheoryData<string, string> EveryKindOfChange => new()
    {
        { "edit documents/rules.txt", "Changed: documents/rules.txt" },
        { "edit documents/table.txt", "Changed: documents/table.txt" },
        { "edit versions.txt", "Changed: versions.txt" },
        { "edit refer-to-staff.txt", "Changed: refer-to-staff.txt" },
        { "edit explanations/name.txt", "Changed: explanations/name.txt" },
        { "edit notices/opening.txt", "Changed: notices/opening.txt" },
        { "remove documents/table.txt", "Removed: documents/table.txt" },
        { "remove versions.txt", "Removed: versions.txt" },
        { "remove refer-to-staff.txt", "Removed: refer-to-staff.txt" },
        { "remove explanations/name.txt", "Removed: explanations/name.txt" },
        { "add documents/extra.txt", "New: documents/extra.txt" },
        { "add notices/deep/extra.txt", "New: notices/deep/extra.txt" },
        { "add stray.pdf", "New: stray.pdf" },
        { "hide explanations/hidden.txt", "New: explanations/hidden.txt" },
        { "rename explanations/name.txt", "New: explanations/name.txt.moved.txt" },
        { "case explanations/name.txt", "New: explanations/NAME.TXT" },
        { "empty explanations/name.txt", "Changed: explanations/name.txt" },
        { "garble explanations/name.txt", "Changed: explanations/name.txt" },
    };

    [Theory, MemberData(nameof(EveryKindOfChange))]
    public void Check19_AnyChangedFileTurnsQuestionsOff(string change, string reported)
    {
        Approve();
        var before = Load().Fingerprint;

        var (verb, path) = (change.Split(' ')[0], At(change.Split(' ')[1]));
        switch (verb)
        {
            case "edit": File.AppendAllText(path, "."); break;
            case "remove": File.Delete(path); break;
            case "rename": File.Move(path, path + ".moved.txt"); break;
            case "case": File.Move(path, Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).ToUpperInvariant())); break;
            case "empty": File.WriteAllText(path, ""); break;
            case "garble": File.WriteAllBytes(path, [0x57, 0xED, 0x20]); break; // the older Windows way to save an accented i
            default:
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "Something new.");
                if (verb == "hide") File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.System);
                break;
        }

        Assert.NotEqual(before, Load().Fingerprint);
        Assert.Contains(reported, Changes(Load()));
    }

    [Theory]
    [InlineData("model-b", "model-r", "rules-1")]
    [InlineData("model-a", "model-s", "rules-1")]
    [InlineData("model-a", "model-r", "rules-2")]
    [InlineData("model-", "amodel-r", "rules-1")]
    [InlineData("", "model-r", "rules-1")]
    public void Check19_AnyChangedModelOrRuleTurnsQuestionsOff(string answer, string reviewer, string rules)
    {
        Approve();
        var changed = Load(settings: new(answer, reviewer, rules));
        Assert.NotEqual(Load().Fingerprint, changed.Fingerprint);
        Assert.NotEmpty(Changes(changed));
        Assert.Equal(73, changed.MinimumAnswersToRead);
    }

    [Fact]
    public void Check19_TextCannotMoveBetweenFilesUnnoticed()
    {
        // Joined end to end, these two sets of files would read the same.
        var before = Load().Fingerprint;
        File.WriteAllText(At("explanations/name.txt"), "Write your name.\nWrite where");
        File.WriteAllText(At("explanations/address.txt"), " you live.\n");
        Assert.NotEqual(before, Load().Fingerprint);
    }

    [Fact]
    public void Check19_PastTheReviewDateIsNotApproved()
    {
        Approve();
        Assert.IsType<MaterialState.Approved>(Load(today: ReviewBy).State);
        Assert.Equal(new MaterialState.PastReviewDate(ReviewBy), Load(today: ReviewBy.AddDays(1)).State);
        Assert.NotNull(Load(today: ReviewBy.AddDays(1)).ExplanationFor("name")); // unchanged ones still work
        // Turning the clock back does not bring an approval back.
        Assert.NotEmpty(Changes(Load(today: Today.AddDays(-1))));

        // Changed as well as late: the change is what has to be dealt with first.
        File.AppendAllText(At("documents/rules.txt"), ".");
        Assert.NotEmpty(Changes(Load(today: ReviewBy.AddDays(1))));
    }

    public static TheoryData<string, string> BadReports => new()
    {
        { "other files", "different files" },
        { "a failed group", "Not every group" },
        { "a missed planted answer", "planted" },
        { "nothing to read", "At least 73" },
        { "one answer unread", "Only 72 of 73" },
        { "a flagged answer unread", "Only 73 of 74" },
        { "no reader", "person who read" },
        { "practice", "practice" },
        { "no approver", "person approving" },
        { "a date of today", "review-by" },
    };

    [Theory, MemberData(nameof(BadReports))]
    public void Check19_BadApprovalsAreRefused(string bad, string reason)
    {
        var good = GoodReport();
        var refused = Assert.Throws<ApprovalRefusedException>(() => Approve(
            bad switch
            {
                "other files" => good with { Fingerprint = new string('0', 64) },
                "a failed group" => good with { AllGroupsPassed = false },
                "a missed planted answer" => good with { PlantedAnswersCaught = false },
                "nothing to read" => good with { AnswersToRead = 0, AnswersRead = 0 },
                "one answer unread" => good with { AnswersRead = 72 },
                "a flagged answer unread" => good with { AnswersToRead = 74 },
                "no reader" => good with { ReaderName = " " },
                "practice" => good with { Practice = true },
                _ => good,
            },
            approver: bad == "no approver" ? " " : "Made-up Approver",
            reviewBy: bad == "a date of today" ? Today : ReviewBy));

        Assert.Contains(reason, Assert.Single(refused.Reasons));
        Assert.NotEmpty(Changes(Load()));
        Assert.False(File.Exists(At(MaterialStore.ApprovalFile)));
    }

    [Fact]
    public void Check19_AReportForAnotherModelOrAnEarlierVersionIsRefused()
    {
        var report = GoodReport();
        Assert.Throws<ApprovalRefusedException>(() => Approve(report, settings: Settings with { ReviewerModel = "model-s" }));
        File.AppendAllText(At("documents/rules.txt"), "."); // changed between the test and the approval
        Assert.Throws<ApprovalRefusedException>(() => Approve(report));
    }

    [Theory]
    [InlineData("documents/unlisted.txt", "Send to Claude: yes\n\nText.\n", "Not listed")]
    [InlineData("documents/rules.txt", "No marker.\n\nText.\n", "first line")]
    [InlineData("documents/rules.txt", "send to claude: YES\n\nText.\n", "first line")]
    [InlineData("documents/rules.txt", "Send to Claude: yes\n\n\n", "first line")]
    [InlineData("versions.txt", "rules.txt | Made-up rules | 1 | 2030-01-02 | nowhere\n", "Not listed")]
    [InlineData("versions.txt", "rules.txt | Made-up rules | 1 | January 2 | nowhere\n", "2026-01-31")]
    [InlineData("refer-to-staff.txt", "# only a note\n", "lists nothing")]
    [InlineData("refer-to-staff.txt", "Hours | ; | Two papers disagree.\n", "expected 3 parts")]
    [InlineData("scan.pdf", "not really", "Not a text file")]
    public void Check19_DamagedMaterialCannotBeApproved(string path, string text, string problem)
    {
        File.WriteAllText(At(path), text);
        Assert.Contains(Changes(Load()), change => change.Contains(problem));
        var refused = Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport()));
        Assert.Contains(refused.Reasons, reason => reason.Contains(problem));
    }

    [Theory]
    [InlineData("documents")]
    [InlineData("explanations")]
    [InlineData("notices")]
    [InlineData("")]
    public void Check19_AMissingFolderIsNeverApproved(string missing)
    {
        Approve();
        var target = missing == "" ? folder : At(missing);
        Directory.Delete(target, recursive: true);
        try
        {
            Assert.NotEmpty(Changes(Load()));
            Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport()));
        }
        finally
        {
            Directory.CreateDirectory(folder);
        }
    }

    [Fact]
    public void Check19_AFileThatCannotBeReadIsNeverApproved()
    {
        Approve();
        using var held = new FileStream(At("documents/rules.txt"), FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Contains("Cannot be read: documents/rules.txt", Changes(Load()));
        Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport()));
    }

    [Fact]
    public void Check19_ADamagedApprovalRecordApprovesNothing()
    {
        Approve();
        var record = At(MaterialStore.ApprovalFile);
        var good = File.ReadAllText(record);
        var changed = Load().Fingerprint;

        foreach (var bad in new[]
        {
            "", "null", "{}", "[]", good[..^20],
            good.Replace("Made-up Approver", " "),
            good.Replace("\"ReviewBy\"", "\"Other\""),
            good.Replace(changed, new string('0', 64)),
            good.Replace("model-a", "model-b"),
            good.Replace("\"Practice\": false", "\"Practice\": true"),
        })
        {
            Assert.NotEqual(good, bad);
            File.WriteAllText(record, bad);
            Assert.Contains("damaged", Changes(Load())[0]);
            Assert.Null(Load().ExplanationFor("name"));
        }
    }

    [Fact]
    public void Check19_PracticeApprovalNeverWorksInLiveMode()
    {
        Approve(GoodReport() with { Practice = true }, practice: true);

        Assert.IsType<MaterialState.Approved>(Load(practice: true).State);
        Assert.True(Load(practice: true).PracticeOnly);
        Assert.NotEmpty(Changes(Load()));
        Assert.Null(Load().ExplanationFor("name"));

        // Renaming the practice record does not make it real.
        File.Copy(At(MaterialStore.PracticeApprovalFile), At(MaterialStore.ApprovalFile));
        Assert.NotEmpty(Changes(Load()));
    }

    [Fact]
    public void Check19_PracticeLeavesARealApprovalAlone()
    {
        Approve();
        var real = File.ReadAllText(At(MaterialStore.ApprovalFile));
        Approve(GoodReport() with { Practice = true }, practice: true);
        MaterialStore.Redate(folder, Settings, "Someone", ReviewBy.AddYears(1), practice: true, Today);

        Assert.Equal(real, File.ReadAllText(At(MaterialStore.ApprovalFile)));
        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
        Assert.Equal(new MaterialState.Approved(ReviewBy.AddYears(1)), Load(practice: true).State);
    }

    [Fact]
    public void Check19_ChangedExplanationsAreHeldBackAndOthersStillWork()
    {
        Approve();
        File.AppendAllText(At("explanations/name.txt"), "And more.");
        File.WriteAllText(At("explanations/new.txt"), "New.");

        Assert.Null(Load().ExplanationFor("name"));
        Assert.Null(Load().ExplanationFor("new"));
        Assert.Null(Load().ExplanationFor("missing"));
        Assert.Null(Load().ExplanationFor("../notices/opening"));
        Assert.Equal("Write where you live.\n", Load().ExplanationFor("address"));
    }

    [Theory]
    [InlineData("explanations/name.txt", 45)]
    [InlineData("notices/opening.txt", 45)]
    [InlineData("refer-to-staff.txt", 45)]
    [InlineData("documents/rules.txt", 73)]
    [InlineData("versions.txt", 73)]
    public void Check19_BigChangesNeedMoreReading(string changed, int needed)
    {
        Assert.Equal(73, Load().MinimumAnswersToRead); // never approved
        Approve();
        File.AppendAllText(At(changed), "\n# more\n");
        Assert.Equal(needed, Load().MinimumAnswersToRead);

        var tooFew = GoodReport() with { AnswersToRead = needed - 1, AnswersRead = needed - 1 };
        Assert.Throws<ApprovalRefusedException>(() => Approve(tooFew));
        Approve(GoodReport() with { AnswersToRead = needed, AnswersRead = needed });
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    [Fact]
    public void Check20_UnchangedMaterialCanGetANewDateWithoutTests()
    {
        var later = ReviewBy.AddYears(1);
        void Redate(DateOnly today) => MaterialStore.Redate(folder, Settings, "Made-up Approver", later, practice: false, today);

        Assert.Throws<ApprovalRefusedException>(() => Redate(Today)); // never approved
        Approve();
        Redate(ReviewBy.AddDays(5));
        Assert.Equal(new MaterialState.Approved(later), Load(today: ReviewBy.AddDays(5)).State);

        File.AppendAllText(At("documents/rules.txt"), ".");
        Assert.Throws<ApprovalRefusedException>(() => Redate(ReviewBy.AddDays(6)));
    }

    [Fact]
    public void Check19_PagesMarkedDoNotSendAreNeverOfferedToClaude()
    {
        var page = Assert.Single(Load().PagesForClaude);
        Assert.Equal("documents/rules.txt", page.Path);
        Assert.Equal("Bring a made-up paper.\nThen wait.", page.Text);
        Assert.Equal("Made-up rules", page.Info!.Title);

        // A page with no marker, or one that is spelled differently, is held back too.
        File.WriteAllText(At("documents/rules.txt"), "Send to Claude: Yes\n\nBring a made-up paper.\n");
        Assert.Empty(Load().PagesForClaude);
    }

    [Fact]
    public void Check19_UnchangedMaterialStillNeedsTheFullReading()
    {
        Approve();
        Assert.Equal(73, Load().MinimumAnswersToRead);
        Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport() with { AnswersToRead = 45, AnswersRead = 45 }));
    }

    [Fact]
    public void Check19_APracticeNewDateNeverChangesTheRealApproval()
    {
        Approve(); // no practice record yet, so the real one is what practice starts from
        var real = File.ReadAllText(At(MaterialStore.ApprovalFile));

        MaterialStore.Redate(folder, Settings, "Someone", ReviewBy.AddYears(1), practice: true, Today);

        Assert.Equal(real, File.ReadAllText(At(MaterialStore.ApprovalFile)));
        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
    }

    [Fact]
    public void Check19_PracticeUsesTheRecordThatFitsTheFilesAndReportsADamagedOne()
    {
        Approve(GoodReport() with { Practice = true }, practice: true, reviewBy: ReviewBy.AddYears(1));
        File.AppendAllText(At("documents/rules.txt"), ".");
        Approve();

        Assert.Equal(new MaterialState.Approved(ReviewBy), Load(practice: true).State);
        Assert.False(Load(practice: true).PracticeOnly);

        File.WriteAllText(At(MaterialStore.PracticeApprovalFile), "junk");
        Assert.Contains("damaged", Changes(Load(practice: true))[0]);
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    [Fact]
    public void Check19_OnlyTheExactMarkerSendsAPageAndAByteOrderMarkDoesNotHideIt()
    {
        File.WriteAllText(At("documents/rules.txt"), "Send to Claude: yes, later\n\nText.\n");
        Assert.Empty(Load().PagesForClaude);
        Assert.Contains(Changes(Load()), change => change.Contains("first line"));

        File.WriteAllText(At("documents/rules.txt"), "Send to Claude: yes\n\nText.\n", new UTF8Encoding(true)); // as Notepad may save it
        Assert.Equal("Text.", Assert.Single(Load().PagesForClaude).Text);
        Assert.Equal(["This material has not been approved."], Changes(Load()));
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-8 with a zero byte")]
    public void Check19_APageWithControlCharactersIsNeverOffered(string saved)
    {
        const string text = "Send to Claude: yes\n\nText.\n";
        File.WriteAllBytes(At("documents/rules.txt"), saved == "utf-16"
            ? [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)]
            : Encoding.UTF8.GetBytes(text + "\0"));

        Assert.Empty(Load().PagesForClaude);
        Assert.Contains(Changes(Load()), change => change.Contains("damaged"));
    }

    [Fact]
    public void Check19_AStrayCarriageReturnIsAChange()
    {
        var before = Load().Fingerprint;
        File.WriteAllText(At("explanations/name.txt"), "Write your\r name.\n");
        Assert.NotEqual(before, Load().Fingerprint);
    }

    [Theory]
    [InlineData("rules.txt | Made-up rules | 1 | 2030-01-02 | nowhere\n", "listed twice")]
    [InlineData("gone.txt | Made-up page | 1 | 2030-01-02 | nowhere\n", "missing or damaged")]
    public void Check19_AWrongVersionListCannotBeApproved(string line, string problem)
    {
        File.AppendAllText(At("versions.txt"), line);
        Assert.Contains(Changes(Load()), change => change.Contains(problem));
        Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport()));
    }

    [Fact]
    public void Check19_MaterialWithNoModelNamedCannotBeApproved()
    {
        var none = Settings with { AnswerModel = "" };
        var report = new TestReport(Load(settings: none).Fingerprint, true, true, 73, 73, "Made-up Reader", Practice: false);

        var refused = Assert.Throws<ApprovalRefusedException>(() => Approve(report, settings: none));

        Assert.Contains("not set", Assert.Single(refused.Reasons));
    }

    [Theory]
    [InlineData("caf\u00e9.txt", "cafe\u0301.txt")] // one accented letter, written two ways
    [InlineData("name.txt", "na\u00adme.txt")] // with a soft hyphen, which cannot be seen
    public void Check19_AnAcceptedApprovalCountsEvenWithLookalikeFileNames(string one, string other)
    {
        File.WriteAllText(At("explanations/" + one), "One.\n");
        File.WriteAllText(At("explanations/" + other), "Two.\n");

        Approve();

        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
    }

    [Fact]
    public void Check19_ASecondHelperStartingDoesNotTurnQuestionsOff()
    {
        Approve();
        // What Helper.CanChange holds for a moment while it starts: a trial file, and each file opened for writing.
        using var trial = new FileStream(At("documents/.access-check-made-up"), FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        using var opened = new FileStream(At("documents/rules.txt"), FileMode.Open, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
    }

    [Fact]
    public void Check19_LineEndingsDoNotChangeTheFingerprintButWordsDo()
    {
        var path = At("documents/rules.txt");
        var text = File.ReadAllText(path);
        var before = Load().Fingerprint;

        File.WriteAllText(path, text.Replace("\n", "\r\n"));
        Assert.Equal(before, Load().Fingerprint);
        Assert.Equal("Bring a made-up paper.\nThen wait.", Load().PagesForClaude.Single().Text);

        foreach (var other in new[] { text.Replace("\n", "\r"), text.Replace("\n", "\n\n"), text + " ", "\uFEFF" + text })
        {
            File.WriteAllText(path, other, new UTF8Encoding(false));
            Assert.NotEqual(before, Load().Fingerprint);
        }
    }

    [Fact]
    public void Check19_AGitCopyOnAnotherComputerHasTheSameFingerprint()
    {
        var before = Load().Fingerprint;
        Git(folder, "init", "-q");
        Git(folder, "-c", "core.autocrlf=false", "add", ".");
        Git(folder, "-c", "user.name=Made-up", "-c", "user.email=made-up@example.com", "commit", "-qm", "sample");

        var copies = Directory.CreateTempSubdirectory("material-copies-").FullName;
        try
        {
            foreach (var setting in new[] { "true", "false" })
            {
                var copy = Path.Combine(copies, setting);
                Git(copies, "clone", "-q", "-c", $"core.autocrlf={setting}", folder, copy);
                Assert.Equal(setting == "true", File.ReadAllText(Path.Combine(copy, "versions.txt")).Contains('\r'));
                foreach (var file in Directory.GetFiles(Path.Combine(copy, ".git"), "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(Path.Combine(copy, ".git"), recursive: true);
                Assert.Equal(before, MaterialStore.Load(copy, Settings, false, Today).Fingerprint);
            }
        }
        finally
        {
            foreach (var file in Directory.GetFiles(copies, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(copies, recursive: true);
        }
    }

    static void Git(string at, params string[] arguments)
    {
        using var git = Process.Start(new ProcessStartInfo("git", ["-C", at, .. arguments]) { RedirectStandardError = true })!;
        var errors = git.StandardError.ReadToEnd();
        git.WaitForExit();
        Assert.True(git.ExitCode == 0, errors);
    }
}
