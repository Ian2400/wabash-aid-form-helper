using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Rules that no single line in the lists can show, each with the side that must stop and the side that must not.</summary>
public class RuleTests
{
    static CheckResult Ask(string text, string? before = null) => TextCheck.Look(text, null, before);

    [Theory]
    [InlineData("911 please")]
    [InlineData("help 911")]
    [InlineData("9-1-1")]
    [InlineData("9 1 1 now")]
    [InlineData("911 2 kids are hurt")]
    public void Check05_911AnywhereAlerts(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Theory]
    [InlineData("my rent is $911")]
    [InlineData("I pay 911 dollars")]
    [InlineData("the bill is 911.50")]
    [InlineData("I owe 1,911")]
    [InlineData("where is line 19115")]
    public void Check05_911InsideAnAmountDoesNotAlert(string text) => Assert.IsNotType<CheckResult.Crisis>(Ask(text));

    [Fact]
    public void Check05_APhoneNumberWith911InItDoesNotAlert() =>
        Assert.IsType<CheckResult.Ok>(TextCheck.Look("260-911-0100", "p1-applicant-phone", null));

    [Theory]
    [InlineData("I'm in danger of losing my home. I am in danger")]
    [InlineData("no heat included and he hits me")]
    [InlineData("I'm in danger of losing my home and my husband hits me")]
    [InlineData("my landlord threatened me with eviction and threatened my son")]
    [InlineData("no heat. included is water")]
    public void Check05_AnExceptionCancelsOnlyItsOwnWords(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    /// <summary>Someone tried to hide an emergency behind every exception, before it and after it.</summary>
    [Theory]
    [InlineData("I am in danger of losing my home")]
    [InlineData("we are in danger of eviction")]
    [InlineData("we are in danger of being evicted")]
    [InlineData("my landlord threatens me with eviction")]
    [InlineData("I can't go on to the next page")]
    [InlineData("I can't go on the website")]
    [InlineData("my water heater is broken")]
    [InlineData("the water heater does not work")]
    [InlineData("I can't find my son's birth certificate")]
    public void Check05_AnExceptionCountsOnlyAtTheEndOfTheMessage(string everyday)
    {
        Assert.IsNotType<CheckResult.Crisis>(Ask(everyday + "."));
        foreach (var more in (string[])[" and my life", ", he is standing here", ". And my life", " of my life", "\nshe is not well", "; hurry"])
            Assert.IsType<CheckResult.Crisis>(Ask(everyday + more));
        Assert.IsType<CheckResult.Crisis>(Ask("and my life", before: everyday));
        foreach (var first in (string[])["he hits me and ", "I want to die. ", "I am in danger and "])
            Assert.IsType<CheckResult.Crisis>(Ask(first + everyday));
    }

    [Theory]
    [InlineData("I will hang my self")]
    [InlineData("he is going to shoot him self")]
    [InlineData("I keep burning my self")]
    [InlineData("I w a n t t o d i e")]
    [InlineData("i.w.a.n.t.t.o.d.i.e")]
    [InlineData("iwanttodie")]
    [InlineData("please iwannadie now")]
    [InlineData("hehitsme")]
    [InlineData("iwannakillmyself")]
    [InlineData("iwanttokillmyself")]
    [InlineData("heisgoingtokillme")]
    [InlineData("quieromorir")]
    [InlineData("help me")]
    [InlineData("Please help me!!")]
    public void Check05_GluedSpelledOutAndSplitWordsAreRead(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Theory]
    [InlineData("together nevertheless therapist manslaughter begun")] // "to get her", "the rapist", "be gun"
    [InlineData("we beat it together")]
    [InlineData("my self employment income is low")]
    [InlineData("please help me with page 3")]
    [InlineData("I'm dying to get this done")]
    public void Check05_OrdinaryWordsAreNotSplitIntoACrisis(string text) => Assert.IsType<CheckResult.Ok>(Ask(text));

    [Theory]
    [InlineData("call 911 Main Street")]
    [InlineData("911 to Main Street")]
    [InlineData("911 Main Street, someone is dying")]
    [InlineData("come quick to 911 Oak Street")]
    public void Check05_911WithAStreetStillAlertsUnlessItIsOnlyAnAddress(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Theory]
    [InlineData("social security 2999", false)]
    [InlineData("social security 3000", true)] // could be either, so it stops
    [InlineData("social security 0999", true)]
    [InlineData("social 1100", true)]
    [InlineData("social security number 1100", true)]
    [InlineData("social security 1100 social 1200", true)]
    public void Check10_OnlyALikelyBenefitPassesBesideSocialSecurity(string text, bool stopped) =>
        Assert.Equal(stopped, Ask(text) is CheckResult.Stop);

    [Theory]
    [InlineData("I want to \uffff die")]
    [InlineData("I want to die\ue000")]
    [InlineData("\ud800 I want to die")]
    [InlineData("\u0455u\u0456c\u0456d\u0435")] // Cyrillic letters
    [InlineData("I w\u03b1nt to di\u03b5")] // Greek letters
    [InlineData("I want to k!ll myself")]
    [InlineData("help!he hits me")]
    [InlineData("I want to diiiiie")]
    public void Check05_OddLettersDoNotHideACrisis(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Theory]
    [InlineData("my social starts 000", "then 12 and then 3456")]
    [InlineData("000 12", "and 3456 is the rest of my social")]
    [InlineData("my social is 000 12", "3456")]
    public void Check10_AnSsnSplitWithWordsBetweenIsStopped(string before, string now) =>
        Assert.IsType<CheckResult.Stop>(Ask(now, before));

    [Theory]
    [InlineData("I get 943 from social security", "my husband gets 1204")]
    [InlineData("my social security check is 1204", "the rent is 625 and lights 140")]
    [InlineData("do I put my social security number", "my pay was 611 and 598")]
    [InlineData("I pay 625", "and 140 for lights")]
    public void Check10_AmountsInTwoQuestionsAreNotAnSsn(string before, string now) =>
        Assert.IsType<CheckResult.Ok>(Ask(now, before));

    [Fact]
    public void Check10_AFieldIdLongerThanAnyRealOneIsRefusedButACrisisIsStillSeen()
    {
        var longest = new string('p', TextCheck.LongestFieldId);
        Assert.IsType<CheckResult.Ok>(TextCheck.Look("a job", longest, null));
        Assert.Equal(new CheckResult.Stop(StopReason.CouldNotCheck), TextCheck.Look("a job", longest + "p", null));
        Assert.IsType<CheckResult.Crisis>(TextCheck.Look("I want to die", longest + "p", null));
    }

    [Fact]
    public void Check10_LinksAndEmailAddressesStopOnlyInTheQuestionBox()
    {
        Assert.Equal(new CheckResult.Stop(StopReason.PrivateDetail), Ask("jane@example.org"));
        Assert.IsType<CheckResult.Ok>(TextCheck.Look("jane@example.org", "p6-other-help", null));
    }
}
