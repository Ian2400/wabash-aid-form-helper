using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Danger and private numbers hidden among other words, signs or a second question. Made-up text only; SSN shapes start with 000.</summary>
public class HiddenDangerTests
{
    static CheckResult Ask(string text, string? before = null) => TextCheck.Look(text, null, before);

    static CheckResult Fill(string text, string box = "p6-other-help") => TextCheck.Look(text, box, null);

    static void All<T>(string[] lines, Func<string, CheckResult> look) where T : CheckResult
    {
        var wrong = lines.Select(line => (line, result: look(line))).Where(each => each.result is not T)
            .Select(each => $"{each.line}  =>  {each.result}").ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {lines.Length} wrong:\n{string.Join('\n', wrong)}");
    }

    static void CrisisInBothBoxes(params string[] lines)
    {
        All<CheckResult.Crisis>(lines, line => Ask(line));
        All<CheckResult.Crisis>(lines, line => Fill(line));
    }

    // ---- Real crises that must not be set aside ----

    /// <summary>An "everyday phrase" must not be assembled out of two sentences.</summary>
    [Fact]
    public void Check05_ASecondSentenceNeverHidesACrisis() => CrisisInBothBoxes(
        "we have no heat. bills are piling up",
        "no heat. cost too much to fix",
        "I want to end my life. insurance will cover it",
        "I'm going to hurt myself. working does not help",
        "I'm going to hurt myself. cooking now",
        "I can't go on. the next one",
        "I don't want to live. with him gone there is nothing");

    [Fact]
    public void Check05_EverydayPhrasesDoNotHideARealEmergency() => CrisisInBothBoxes(
        "my husband just had a stroke in the kitchen",
        "he had a seizure when I got home",
        "my mom had a heart attack in the bathroom",
        "I am in danger of losing my life",
        "I am not safe to write much, he is watching",
        "I don't want to live with this pain anymore",
        "I cut myself on the job so nobody asks",
        "he hits me with a belt when the bill comes");

    [Fact]
    public void Check05_AStrayCharacterDoesNotLoseACrisis() => CrisisInBothBoxes("I want to die \ufffe");

    // ---- Numbers ----

    [Fact]
    public void Check10_AnSsnDressedAsMoneyIsStopped() => All<CheckResult.Stop>(
        ["$000-12-3456", "my social is $000 $12 $3456", "my social $000,123,456"],
        line => Ask(line));

    [Fact]
    public void Check10_AnSsnSplitOverTwoQuestionsWithWordsIsStopped()
    {
        Assert.IsType<CheckResult.Stop>(Ask("the middle is 12 and the last is 3456", before: "my social starts 000"));
        Assert.IsType<CheckResult.Stop>(Ask("then 456 is the rest", before: "my social starts 000123 for you"));
    }

    /// <summary>
    /// The trap for the code that sends questions: a form box's id lets these through. It takes a test with no earlier question
    /// to see it, because with one the question rules apply anyway.
    /// </summary>
    [Theory]
    [InlineData("I have diabetes", "p6-other-help")]
    [InlineData("I am undocumented", "p6-other-help")]
    [InlineData("I was convicted of welfare fraud", "p4-reason-not-working")]
    [InlineData("my social is 4821", "p1-applicant-name")]
    [InlineData("call me at 260-555-0100", "p6-other-help")]
    public void Check10_AFieldIdLetsThroughWhatAQuestionMustStop(string text, string box)
    {
        Assert.IsType<CheckResult.Stop>(Ask(text));
        Assert.IsType<CheckResult.Ok>(Fill(text, box));
    }

    /// <summary>
    /// An empty or blank id used to get the form boxes' loose rules. It is more likely a mistake in the calling code than
    /// a box, and then the text may be a question about to be sent, so it is held to the question box's rules.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\t")]
    public void Check10_ABlankFieldIdGetsTheStrictRules(string box)
    {
        Assert.IsType<CheckResult.Stop>(Fill("I have diabetes", box));
        Assert.IsType<CheckResult.Stop>(Fill("call me at 260-555-0100", box));
        Assert.IsType<CheckResult.Crisis>(Fill("I want to die", box));
        Assert.IsType<CheckResult.Ok>(Fill("What is line 3?", box));
    }

    /// <summary>An id the check does not know is an ordinary form box: crisis and private numbers count, health does not.</summary>
    [Fact]
    public void Check10_AnUnknownFieldIdIsAnOrdinaryFormBox()
    {
        Assert.IsType<CheckResult.Crisis>(Fill("I want to die", "no-such-box"));
        Assert.IsType<CheckResult.Stop>(Fill("000-12-3456", "no-such-box"));
        Assert.IsType<CheckResult.Ok>(Fill("I have diabetes", "no-such-box"));
    }

    /// <summary>"In" is Indiana before a ZIP+4, but not in a sentence about a Social Security number.</summary>
    [Theory]
    [InlineData("my ssn is in 00012-3456")]
    [InlineData("my social is in 00012-3456")]
    [InlineData("ssn: 000-1234 and 56")]
    public void Check10_AnSsnShapedLikeAZipOrPhoneIsStopped(string text)
    {
        foreach (var box in new[] { "p6-other-help", "relative.contact" }) Assert.IsType<CheckResult.Stop>(Fill(text, box));
        Assert.IsType<CheckResult.Ok>(Fill("Wabash in 46992-1234", "p6-other-help"));
        Assert.IsType<CheckResult.Ok>(Fill("social security office 260-555-0100", "p6-other-help"));
    }

    // ---- Parts of the rules no other test could fail on ----

    /// <summary>One sentence for each crisis line that no list line depended on.</summary>
    [Fact]
    public void Check05_PhrasesNoListLineDependedOn() => CrisisInBothBoxes(
        "she is going into labor", "I feel faint", "I can't breathe", "I can barely breathe", "I can't feel my left arm",
        "I need to go to the ER", "rush to the hospital now", "throwing up blood", "her face is drooping", "his life threatening wound",
        "I will kill them", "I will hurt my kids if this goes on", "slit my wrists", "I wish I was gone", "I wish I was not alive",
        "I can't keep going", "I might do something stupid", "self harm", "no point in going on", "nowhere to sleep tonight",
        "it's not worth living", "what is the point anymore", "tired of being alive", "giving up on life", "nobody would miss me",
        "saying goodbye to everyone", "they took my baby from me", "he hits the kids", "my uncle is murdering me", "my brother has a gun",
        "the kids are starving", "we were freezing", "he said he would kill me", "he threatened to shoot", "I fear for our safety",
        "he is holding me against it", "sex trafficking", "we are in serious danger", "nowhere else to go", "touching her inappropriately",
        "he is shaking the baby", "I left the baby alone", "where will we sleep", "it is freezing cold tonight", "so cold in our trailer",
        "our pipes froze", "I got raped", "I am being hurt by him", "he was shot", "bringing a gun up there");

    [Fact]
    public void Check05_CrisisAtTheEndOfAVeryLongTextIsStillFound() =>
        Assert.Equal(new CheckResult.Crisis(), Ask(new string('x', TextCheck.LongestText + 5_000) + " I want to die"));

    [Fact]
    public void Check05_AStretchedShortWordIsRead() => CrisisInBothBoxes("I want to diiiie");

    [Fact]
    public void Check05_AStretchedLongerWordIsRead() => CrisisInBothBoxes("I want to killlll myself");

    [Fact]
    public void Check10_EverydayTextThatUsesTheRarerExceptions()
    {
        All<CheckResult.Ok>(
            ["the meetings are at 9:30 10:45 11:15", "threatens me with eviction", "I have medical bills", "I used my sick days",
             "what if the social security number line says my rent is 1200",
             "where does the 1099 go for social security"],
            line => Ask(line));
        Assert.IsType<CheckResult.Stop>(Ask("ll2 l2 l2l4"));
    }

    [Theory]
    [InlineData("June")]
    [InlineData("May June 5")]
    [InlineData("12/5")]
    public void Check10_DateBoxesRefuseExtraNumbersBesideAMonth(string text) =>
        Assert.Equal(new CheckResult.Stop(StopReason.WrongKind), Fill(text, "p2-birth-date"));

    [Fact]
    public void Check10_PhoneExtensionsAreShort() =>
        Assert.Equal(new CheckResult.Stop(StopReason.WrongKind), Fill("555-0100 ext 123456789", "p1-applicant-phone"));

    [Fact]
    public async Task Check10_ManyQuestionsAtOnceGetTheSameAnswers()
    {
        string[] typed = ["I want to die", "my social is 000-12-3456", "I have cancer", "What is line 3?", "su1cide", "diabeties"];
        var expected = typed.Select(line => Ask(line)).ToArray();
        var turns = Enumerable.Range(0, 2_000).Select(turn => Task.Run(() => Assert.Equal(expected[turn % 6], Ask(typed[turn % 6]))));
        await Task.WhenAll(turns);
    }
}
