using System.Diagnostics;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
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
        // A clock set back to before the approval is noticed. One set back to a day after it is not: that is a known limit.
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
        { "a date 13 months and a day ahead", "at most 13 months" },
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
            reviewBy: bad == "a date of today" ? Today : bad.Contains("13") ? Today.AddMonths(13).AddDays(1) : ReviewBy));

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

    [Theory]
    [InlineData("documents/rules.txt")]
    [InlineData("versions.txt")]
    [InlineData(MaterialStore.ApprovalFile)]
    public void Check19_AFileThatStaysInUseIsNotApprovedAndNotCalledDamaged(string path)
    {
        Approve();
        using (new FileStream(At(path), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var reason = Assert.Single(Changes(Load()));
            Assert.Contains("Try again", reason);
            Assert.DoesNotContain("damaged", reason);
            Assert.Contains("ry again", Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport())).Message);
        }
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    [Theory]
    [InlineData("documents/rules.txt")]
    [InlineData(MaterialStore.ApprovalFile)]
    public void Check19_AFileThisAccountMayNotReadSaysSo(string path)
    {
        Approve();
        var file = new FileInfo(At(path));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
        var rights = file.GetAccessControl();
        rights.AddAccessRule(rule);
        file.SetAccessControl(rights);
        try
        {
            var reason = Assert.Single(Changes(Load()));
            Assert.Contains("not allowed to read", reason);
            Assert.DoesNotContain("ry again", reason);
        }
        finally
        {
            rights.RemoveAccessRule(rule);
            file.SetAccessControl(rights);
        }
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    [Theory]
    [InlineData("documents")]
    [InlineData("")]
    public void Check19_AFolderThisAccountMayNotOpenIsNotReportedAsRemovedFiles(string path)
    {
        Approve();
        var closed = new DirectoryInfo(At(path));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var rights = closed.GetAccessControl();
        rights.AddAccessRule(rule);
        closed.SetAccessControl(rights);
        try
        {
            var reason = Assert.Single(Changes(Load()));
            Assert.Contains("could not be opened", reason);
            Assert.Contains("not allowed", reason);
            Assert.Null(Load().ExplanationFor("name"));
            Assert.Throws<ApprovalRefusedException>(() => Approve(GoodReport()));
        }
        finally
        {
            rights.RemoveAccessRule(rule);
            closed.SetAccessControl(rights);
        }
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    /// <summary>Two people press the button together, many times. Returns how many of the presses were saved.</summary>
    static int AtTheSameMoment(int rounds, Action<string> sign, Action afterEach)
    {
        // Names of different lengths, because a short record over a long one is what left damage behind.
        string[] names = ["Al", "Somebody With A Much Longer Made-up Name"];
        var saved = 0;
        for (var round = 0; round < rounds; round++)
        {
            using var together = new Barrier(names.Length);
            var savedNow = 0;
            Parallel.ForEach(names, new ParallelOptions { MaxDegreeOfParallelism = names.Length }, name =>
            {
                together.SignalAndWait();
                try
                {
                    sign(name);
                    Interlocked.Increment(ref savedNow);
                }
                catch (ApprovalRefusedException refused)
                {
                    Assert.Contains("not saved", refused.Message);
                }
            });
            Assert.InRange(savedNow, 1, 2);
            saved += savedNow;
            afterEach();
        }
        return saved;
    }

    [Fact]
    public void Check19_TwoApprovalsAtTheSameMomentLeaveOneGoodRecord()
    {
        const int rounds = 50;
        var saved = AtTheSameMoment(rounds, name => Approve(approver: name), () =>
        {
            Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
            File.Delete(At(MaterialStore.ApprovalFile)); // start again from no record
        });
        Assert.True(saved < 2 * rounds, "never two at the same moment, so this proved nothing");
    }

    [Fact]
    public async Task Check20_NewDatesAtTheSameMomentAreNeverLostAndLoadingStillWorks()
    {
        const int rounds = 30;
        Approve();
        using var stop = new CancellationTokenSource();
        var loading = Task.Run(() =>
        {
            var loads = 0;
            for (; !stop.IsCancellationRequested; loads++) Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
            return loads;
        }, TestContext.Current.CancellationToken);

        var saved = AtTheSameMoment(rounds, name => MaterialStore.Redate(folder, Settings, name, ReviewBy, practice: false, Today), () => { });
        await stop.CancelAsync();

        Assert.True(await loading > 10);
        // Every date that was reported as saved is in the record, and no other.
        Assert.Equal(saved, File.ReadAllText(At(MaterialStore.ApprovalFile)).Split("\"SignedOn\"").Length - 1);
        Assert.True(saved < 2 * rounds, "never two at the same moment, so this proved nothing");
    }

    [Fact]
    public void Check19_WhileSomeoneElseIsSavingAnApprovalIsRefusedAndLoadingWorks()
    {
        Approve();
        using var other = new FileStream(At(MaterialStore.ApprovalFile), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        if (!OperatingSystem.IsMacOS()) other.Lock(MaterialStore.PlaceOfLock, 1);

        Assert.Contains("not saved", Assert.Throws<ApprovalRefusedException>(() => Approve(approver: "Someone Else")).Message);
        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
        Assert.True(CanChange(folder), "staff were taken for residents");
    }

    [Fact]
    public void Check19_AFileInUseForAMomentIsWaitedFor()
    {
        Approve();
        var held = new FileStream(At("documents/rules.txt"), FileMode.Open, FileAccess.Read, FileShare.None);
        using var letGo = new Timer(_ => held.Dispose(), null, 200, Timeout.Infinite);
        Assert.IsType<MaterialState.Approved>(Load().State);
    }

    [Fact]
    public void Check19_AnApprovalThatCannotBeSavedIsRefusedAndTheLastOneStays()
    {
        Approve();
        var record = At(MaterialStore.ApprovalFile);
        var before = File.ReadAllText(record);
        File.SetAttributes(record, FileAttributes.ReadOnly);

        Assert.Contains("not saved and does not count", Assert.Throws<ApprovalRefusedException>(() => Approve(approver: "Someone Else")).Message);
        Assert.Contains("not saved and does not count", Assert.Throws<ApprovalRefusedException>(
            () => MaterialStore.Redate(folder, Settings, "Someone Else", ReviewBy, practice: false, Today)).Message);

        Assert.Equal(before, File.ReadAllText(record));
        Assert.IsType<MaterialState.Approved>(Load().State);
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
            good.Replace("2030-12-31", "2031-07-02"), // more than 13 months after the approval
            good.Replace("2030-12-31", "9999-12-31"),
            good.Replace("2030-06-01", "9999-12-30"),
            good.Replace("\"NewDates\": []", "\"NewDates\": [null]"),
            good.Replace("\"NewDates\": []", "\"NewDates\": [{\"ApproverName\":\"A\",\"SignedOn\":\"2030-05-01\",\"ReviewBy\":\"2030-12-31\"}]"),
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // no practice record yet, so the real one is what practice starts from
    public void Check19_PracticeLeavesARealApprovalAlone(bool approvedInPracticeToo)
    {
        Approve();
        var real = File.ReadAllText(At(MaterialStore.ApprovalFile));
        if (approvedInPracticeToo) Approve(GoodReport() with { Practice = true }, practice: true);
        MaterialStore.Redate(folder, Settings, "Someone", Today.AddMonths(13), practice: true, Today);

        Assert.Equal(real, File.ReadAllText(At(MaterialStore.ApprovalFile)));
        Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
        Assert.Equal(new MaterialState.Approved(Today.AddMonths(13)), Load(practice: true).State);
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
        var approved = File.ReadAllText(At(MaterialStore.ApprovalFile));
        Assert.Throws<ApprovalRefusedException>(() => Redate(ReviewBy.AddMonths(-2))); // later would be over 13 months ahead
        Redate(ReviewBy.AddDays(5));

        // The day of the tests and the first signature stay, with the new date beside them.
        var record = File.ReadAllText(At(MaterialStore.ApprovalFile));
        Assert.Equal(approved[..approved.IndexOf("\"NewDates\"")], record[..record.IndexOf("\"NewDates\"")]);
        Assert.Contains("\"SignedOn\": \"2031-01-05\"", record);
        Assert.NotEmpty(Changes(Load(today: ReviewBy.AddDays(4)))); // a clock set back past the new signature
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
    public void Check19_PracticeUsesTheRecordThatFitsTheFilesAndReportsADamagedOne()
    {
        Approve(GoodReport() with { Practice = true }, practice: true, reviewBy: Today.AddMonths(13));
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
    [InlineData("explanations/caf\u00e9.txt")]
    [InlineData("explanations/na\u00adme.txt")] // with a soft hyphen, which cannot be seen
    [InlineData("explanations/n\u0430me.txt")] // with a Cyrillic a
    [InlineData("explanations/my name.txt")]
    [InlineData("explanations/old papers/name.txt")]
    public void Check19_ANameThatCouldPassForAnotherIsRefused(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), "One.\n");
        Assert.Contains(Changes(Load()), change => change.Contains("Rename") && change.Contains(path));
        Assert.Contains(Assert.Throws<ApprovalRefusedException>(() => Approve()).Reasons, reason => reason.Contains(path));
    }

    [Fact]
    public void Check19_NamesThatDifferOnlyInCapitalsAreRefused()
    {
        // Windows rarely allows two such files, so this asks the rule itself.
        Assert.Contains("capital", Assert.Single(MaterialStore.NameProblems(["notices/a.txt", "notices/b.txt", "Notices/A.txt"])));
        Assert.Empty(MaterialStore.NameProblems(["notices/a.txt", "documents/a.txt", "A-1_b.txt"]));
    }

    [Theory]
    [InlineData("documents/more")]
    [InlineData("notices")]
    [InlineData("")]
    public void Check19_LinksAreRefusedAndNotFollowed(string path)
    {
        Approve();
        var elsewhere = Directory.CreateTempSubdirectory("material-elsewhere-").FullName;
        var link = path == "" ? folder + "-link" : At(path);
        try
        {
            File.WriteAllText(Path.Combine(elsewhere, "opening.txt"), "This is a computer.\n");
            if (path == "notices") Directory.Delete(link, recursive: true);
            Junction(link, path == "" ? folder : elsewhere);

            var material = MaterialStore.Load(path == "" ? link : folder, Settings, false, Today);

            Assert.Contains(Changes(material), change => change.Contains("not followed"));
            Assert.DoesNotContain(material.Files, file => file.Path.StartsWith(path + "/") || path == "");
        }
        finally
        {
            Directory.Delete(link); // the link only
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    /// <summary>A junction needs no special rights, unlike other links.</summary>
    static void Junction(string link, string target)
    {
        using var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { RedirectStandardOutput = true })!;
        made.StandardOutput.ReadToEnd();
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }

    [Fact]
    public void Check19_AFileNamedNotSentCannotBeMarkedYes()
    {
        File.WriteAllText(At("documents/table-Not-Sent.txt"), "Send to Claude: yes\n\nText.\n");
        File.AppendAllText(At("versions.txt"), "table-Not-Sent.txt | Made-up page | 1 | 2030-01-02 | nowhere\n");
        Assert.DoesNotContain(Load().PagesForClaude, page => page.Path.Contains("table"));
        Assert.Contains(Changes(Load()), change => change.Contains("never be marked"));
        Assert.Contains("never be marked", Assert.Single(Assert.Throws<ApprovalRefusedException>(() => Approve()).Reasons));
    }

    [Fact]
    public void Check19_NotesInTheHeldBackLogNeedNoNewTestsButMovingAPassageDoes()
    {
        File.WriteAllText(At(MaterialStore.HeldBackFile), "Feedback:\n");
        Approve();
        File.WriteAllText(At(MaterialStore.HeldBackFile), "Feedback: staff would like this one\n");
        Assert.IsType<MaterialState.Approved>(Load().State);
        Assert.DoesNotContain(Load().Files, file => file.Path.Contains("held-back"));

        File.WriteAllText(At("documents/table.txt"), "Send to Claude: no\n\nNothing left.\n");
        File.AppendAllText(At("documents/rules.txt"), "Made-up limit: 12 beans\n");
        Assert.Equal(["Changed: documents/rules.txt", "Changed: documents/table.txt"], Changes(Load()));
        Assert.Equal(73, Load().MinimumAnswersToRead);
    }

    static bool CanChange(string folder) =>
        (bool)typeof(Helper).GetMethod("CanChange", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [folder])!;

    [Fact]
    public void Check19_ASecondHelperStartingDoesNotTurnQuestionsOff()
    {
        Approve();
        // What Helper.CanChange holds for a moment while it starts: a trial file, and each file opened for writing.
        using (new FileStream(At($"documents/.access-check-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose))
        using (new FileStream(At("documents/rules.txt"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);

        // Only that exact pattern is ignored.
        File.WriteAllText(At("documents/.access-check-made-up"), "Text.");
        Assert.Contains("New: documents/.access-check-made-up", Changes(Load()));
    }

    [Fact]
    public async Task Check19_LoadingAndAStartingHelperNeverGetInEachOthersWay()
    {
        Approve();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var starting = Task.Run(() =>
        {
            var tries = 0;
            for (; !stop.IsCancellationRequested; tries++) Assert.True(CanChange(folder), "staff were taken for residents");
            return tries;
        }, TestContext.Current.CancellationToken);
        var loads = 0;
        for (; !stop.IsCancellationRequested; loads++)
        {
            Assert.Equal(new MaterialState.Approved(ReviewBy), Load().State);
            if (loads % 10 == 0) MaterialStore.Redate(folder, Settings, "Made-up Approver", ReviewBy, practice: false, Today);
        }
        Assert.True(await starting > 10 && loads > 10);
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
