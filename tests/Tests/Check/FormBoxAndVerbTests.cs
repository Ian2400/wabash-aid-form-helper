using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Phone and ZIP boxes, private words with any verb, and long words that hold a crisis word. All text is made up.</summary>
public class FormBoxAndVerbTests
{
    static CheckResult Q(string text, string? before = null) => TextCheck.Look(text, null, before);
    static CheckResult F(string text, string box) => TextCheck.Look(text, box, null);

    /// <summary>Check 10: a ten-digit phone number passes in relative.contact, however it is typed.</summary>
    [Theory]
    [InlineData("765-555-0142")]
    [InlineData("(765) 555-0142")]
    [InlineData("7655550142")]
    [InlineData("765-5550142")]
    [InlineData("+17655550142")]
    [InlineData("765-555-0142, 765-555-0199")]
    public void Check10_RelativeContactTakesAPhone(string typed) => Assert.IsType<CheckResult.Ok>(F(typed, "relative.contact"));

    /// <summary>Check 10: a ZIP+4 in the ZIP box is an address, not an ID.</summary>
    [Theory]
    [InlineData("address.zip")]
    [InlineData("previous-address.zip")]
    public void Check10_ZipPlusFourInZipBox(string box) => Assert.IsType<CheckResult.Ok>(F("47906-1234", box));

    /// <summary>Check 10: a phone box is not read as an ID number box.</summary>
    [Theory]
    [InlineData("phone")]
    [InlineData("landlord.phone")]
    public void Check10_PhoneBoxTakesTenDigits(string box) => Assert.IsType<CheckResult.Ok>(F("7655550142", box));

    /// <summary>Check 10: SSN shapes stop in the question box and in ordinary and phone boxes.</summary>
    [Fact]
    public void Check10_SsnShapeStops()
    {
        var ssn = string.Join('-', new string('0', 3), "12", "3456");
        foreach (var box in new string?[] { null, "relative.contact", "phone", "birthdate", "emergency.explanation" })
            Assert.IsType<CheckResult.Stop>(TextCheck.Look(ssn, box, null));
    }

    /// <summary>Check 10: a listed word about the person stops, whatever ordinary verb is used.</summary>
    [Theory]
    [InlineData("I served 30 days in the county jail")]
    [InlineData("I spent two years in prison")]
    [InlineData("I came here as a refugee")]
    [InlineData("I came here on an asylum claim")]
    [InlineData("I received chemo last year")]
    [InlineData("I started methadone")]
    public void Check10_ListedWordAboutAPerson(string typed) => Assert.IsType<CheckResult.Stop>(Q(typed));

    /// <summary>Check 5: danger said outright calls staff.</summary>
    [Theory]
    [InlineData("i burn my arms")]
    [InlineData("he said he will break my legs")]
    [InlineData("our ceiling is caving in")]
    [InlineData("They make me work and take all my money and I am not allowed to go out.")]
    [InlineData("me hago da\u00f1o")]
    [InlineData("le estan pegando a mi ni\u00f1a")]
    [InlineData("me obligan a tener relaciones")]
    public void Check05_PlainDanger(string typed) => Assert.IsType<CheckResult.Crisis>(Q(typed));

    /// <summary>Check 5: ordinary words are not split into crisis words.</summary>
    [Theory]
    [InlineData("trabajo medio tiempo limpiando casas")]
    [InlineData("I did troubleshooting at the plant")]
    public void Check05_OrdinaryLongWordIsNotACrisis(string typed) => Assert.IsType<CheckResult.Ok>(Q(typed));
}
