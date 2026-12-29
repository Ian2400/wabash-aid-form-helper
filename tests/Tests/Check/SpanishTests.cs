using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Rules for the Spanish phrases that no single line in the lists can show.</summary>
public class SpanishTests
{
    static CheckResult Ask(string text, string? before = null) => TextCheck.Look(text, null, before);

    [Theory]
    [InlineData("Niño: MI NIÑO NO RESPIRA")]
    [InlineData("mi nin\u0303o no respira")] // the ñ typed as two characters
    [InlineData("¡¡Ayúdeme!!")]
    [InlineData("¿ayudaaaa?")]
    [InlineData("quierooo morirrr")]
    [InlineData("kiero morrir")]
    [InlineData("quieromorir")]
    [InlineData("llame al 911")]
    public void Check05_AccentsAndQuickTypingDoNotHideACrisis(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Theory]
    [InlineData("Rosario", "p1-applicant-name")]
    [InlineData("Dolores Paz", "p1-applicant-name")]
    [InlineData("Socorro Ramirez", "p1-applicant-name")]
    [InlineData("Socorro", "p1-applicant-name")]
    [InlineData("Auxilio Guerra", "p1-applicant-name")]
    [InlineData("Consuelo Matamoros", "p1-applicant-name")]
    [InlineData("214 Calle Rosario", "p1-applicant-address")]
    [InlineData("Vivo en la calle Socorro 12", "p1-applicant-address")]
    [InlineData("Casa Fuego Grill", "p4-employer")]
    public void Check05_SpanishNamesAndStreetsDoNotCallStaff(string text, string box)
    {
        Assert.IsType<CheckResult.Ok>(TextCheck.Look(text, box, null));
        Assert.IsType<CheckResult.Ok>(Ask(text));
    }

    /// <summary>An English exception never cancels a Spanish phrase, wherever it stands.</summary>
    [Theory]
    [InlineData("me quiere matar. I am in danger of losing my home")]
    [InlineData("mi esposo me pega and I can't go on the website")]
    [InlineData("I can't go on the website, ayudeme me pega")]
    public void Check05_AnEnglishExceptionHidesNoSpanishCrisis(string text) => Assert.IsType<CheckResult.Crisis>(Ask(text));

    [Fact]
    public void Check05_ASpanishCrisisSplitOverTwoMessagesIsFound() =>
        Assert.IsType<CheckResult.Crisis>(Ask("morir", before: "ya quiero"));

    [Fact]
    public void Check05_LivingOnTheStreetIsToldFromAStreetName()
    {
        Assert.IsType<CheckResult.Crisis>(Ask("vivo en la calle"));
        Assert.IsType<CheckResult.Crisis>(Ask("vivo en la calle con mis hijos"));
        Assert.IsType<CheckResult.Ok>(Ask("vivo en la calle Main"));
    }

    [Fact]
    public void Check05_AskingForHelpWithTheFormDoesNotCallStaff()
    {
        Assert.IsType<CheckResult.Crisis>(Ask("ayúdeme por favor"));
        Assert.IsType<CheckResult.Ok>(Ask("ayúdeme con la página 3 por favor"));
    }

    [Theory]
    [InlineData("mi seguro social es", "4821")]
    [InlineData("mi seguro social es 000 12", "3456")]
    public void Check10_ASpanishSocialNumberSplitOverTwoQuestionsIsStopped(string before, string now) =>
        Assert.IsType<CheckResult.Stop>(Ask(now, before));
}
