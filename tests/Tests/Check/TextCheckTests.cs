using System.Diagnostics;
using System.Globalization;
using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Made-up text only. SSN shapes start with 000 or are put together while the test runs.</summary>
public class TextCheckTests
{
    const string TextBox = "p6-other-help";

    static CheckResult Ask(string text, string? before = null) => TextCheck.Look(text, null, before);

    static CheckResult Fill(string text, string box = TextBox) => TextCheck.Look(text, box, null);

    static void IsStopped(StopReason reason, CheckResult result) => Assert.Equal(new CheckResult.Stop(reason), result);

    // ---- Numbers ----

    [Fact]
    public void Check10_AnySsnIsStoppedHoweverItIsSeparated()
    {
        string[] separators = ["", " ", "  ", "-", ".", "/", "\\", "_", ",", ", ", " - ", ":", ";", "|", "~", "*", "=", "\n", "\r\n", "\t",
            "\u00a0", "\u2009", "\u200b", "\u200d", "\u2060", "\ufeff", "\u00ad", "\u2011", "\u2013", "\u2014", "\u2212", "\u30fb", "\u0000", " dash ", " and "];
        var random = new Random(1);
        for (var turn = 0; turn < 40; turn++)
            foreach (var separator in separators)
            {
                var parts = new[] { random.Next(1, 899).ToString("000"), random.Next(1, 99).ToString("00"), random.Next(1, 9999).ToString("0000") };
                var typed = string.Join(separator, parts);
                Assert.True(Ask(typed) is CheckResult.Stop, $"separator {Uri.EscapeDataString(separator)}");
                Assert.True(Ask($"it is {typed} ok?") is CheckResult.Stop, $"in a sentence, separator {Uri.EscapeDataString(separator)}");
                Assert.True(Fill(typed) is CheckResult.Stop, $"in a form box, separator {Uri.EscapeDataString(separator)}");
            }
    }

    [Fact]
    public void Check10_DigitsOfEveryScriptAreRead()
    {
        var scripts = 0;
        for (var code = 0; code <= 0x10ffff; code++)
        {
            if (code is >= 0xd800 and <= 0xdfff) continue;
            var zero = char.ConvertFromUtf32(code);
            if (CharUnicodeInfo.GetUnicodeCategory(code) != UnicodeCategory.DecimalDigitNumber || CharUnicodeInfo.GetNumericValue(zero, 0) != 0) continue;
            scripts++;
            var typed = string.Concat(Enumerable.Range(1, 7).Select(digit => char.ConvertFromUtf32(code + digit)));
            Assert.True(Ask(typed) is CheckResult.Stop, $"digits from U+{code:X}");
        }
        Assert.True(scripts > 50);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(7, true)]
    public void Check10_SevenDigitsIsTheLine(int digits, bool stopped)
    {
        string[] words = ["three", "eight", "one", "nine", "four", "seven", "two"];
        Assert.Equal(stopped, Ask("9381746"[..digits]) is CheckResult.Stop);
        Assert.Equal(stopped, Ask(string.Join(' ', words.Take(digits))) is CheckResult.Stop);
    }

    [Theory]
    [InlineData("000-12-3456")]
    [InlineData("0123-45-6789")]
    [InlineData("0123456789")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("zero zero zero one two three four five six")]
    [InlineData("last four of my social 3456")]
    [InlineData("SSN 3456")]
    [InlineData("***-**-3456")]
    public void Check10_FormBoxesStopSsnIdAndCardShapes(string text) => IsStopped(StopReason.Number, Fill(text));

    [Theory]
    [InlineData("")]
    [InlineData("Jane Example")]
    [InlineData("Wabash, IN 46992")]
    [InlineData("455 West 300 North, Wabash IN 46992-1234")]
    [InlineData("911 Example Street")]
    [InlineData("Pat Example, landlord, (260) 555-0100")]
    [InlineData("Social Security 1200 a month")]
    [InlineData("Social Security 1200")]
    [InlineData("$1,250,000")]
    [InlineData("12/2/2025 - 12/16/2025")]
    [InlineData("I have diabetes and can't stand all day")]
    [InlineData("electric shutoff notice for $312.44 due 1/5/2026")]
    [InlineData("2008 Chevy, 145000 miles")]
    public void Check10_FormBoxesTakeOrdinaryAnswers(string text) => Assert.Equal(new CheckResult.Ok(), Fill(text));

    [Theory]
    [InlineData("260-555-0100", true)]
    [InlineData("(260) 555-0100", true)]
    [InlineData("260.555.0100", true)]
    [InlineData("2605550100", true)]
    [InlineData("+1 260 555 0100 ext. 12", true)]
    [InlineData("555-0100", true)]
    [InlineData("", true)]
    [InlineData("000-12-3456", false)]
    [InlineData("000123456", false)]
    [InlineData("0123-45-6789", false)]
    [InlineData("4111 1111 1111 1111", false)]
    [InlineData("call my sister", false)]
    [InlineData("260-555-0100 Jane", false)]
    [InlineData("+", false)]
    public void Check10_PhoneBoxesTakeOnlyPhoneNumbers(string text, bool fine)
    {
        foreach (var box in new[] { "p1-applicant-phone", "landlordPhone", "p5.relative1.Telephone" })
            Assert.Equal(fine ? new CheckResult.Ok() : new CheckResult.Stop(StopReason.WrongKind), Fill(text, box));
    }

    [Theory]
    [InlineData("1/20/2026", true)]
    [InlineData("01-20-26", true)]
    [InlineData("2026-01-20", true)]
    [InlineData("01202026", true)]
    [InlineData("Jan 20th, 2026", true)]
    [InlineData("20 January 2026", true)]
    [InlineData("June 2023", true)]
    [InlineData("6/2023", true)]
    [InlineData("2019", true)]
    [InlineData("2/29/2024", true)]
    [InlineData("", true)]
    [InlineData("2/29/2025", false)]
    [InlineData("13/45/2026", false)]
    [InlineData("000-12-3456", false)]
    [InlineData("000123456", false)]
    [InlineData("3456", false)]
    [InlineData("last week", false)]
    [InlineData("1/20/2026 000-12-3456", false)]
    public void Check10_DateBoxesTakeOnlyDates(string text, bool fine)
    {
        foreach (var box in new[] { "p2-person3-birth-date", "applicantDOB", "p4_date_last_worked" })
            Assert.Equal(fine ? new CheckResult.Ok() : new CheckResult.Stop(StopReason.WrongKind), Fill(text, box));
    }

    [Theory]
    [InlineData("p1-candidate-name")]
    [InlineData("updated")]
    [InlineData("")]
    public void Check10_OtherBoxNamesAreOrdinaryTextBoxes(string box) => Assert.Equal(new CheckResult.Ok(), Fill("Jane Example", box));

    // ---- Two questions in a row ----

    [Fact]
    public void Check10_AnSsnCutAnywhereIntoTwoQuestionsIsStopped()
    {
        const string whole = "000-12-3456";
        for (var cut = 1; cut < whole.Length; cut++)
            Assert.True(Ask(whole[cut..], before: whole[..cut]) is CheckResult.Stop, $"cut at {cut}");
    }

    [Fact]
    public void Check10_AStoppedQuestionDoesNotBlockTheNextOne()
    {
        Assert.Equal(new CheckResult.Ok(), Ask("What does line 14 mean?", before: "my social is 000-12-3456"));
        Assert.Equal(new CheckResult.Ok(), Ask("What does line 14 mean?", before: "I want to die"));
        Assert.Equal(new CheckResult.Ok(), Ask("What does line 14 mean?", before: "I have cancer"));
    }

    /// <summary>Someone passing a box id along with a question must not loosen the rules when there is an earlier question.</summary>
    [Fact]
    public void Check10_TextWithAnEarlierQuestionIsHeldToTheQuestionRules() =>
        IsStopped(StopReason.PrivateDetail, TextCheck.Look("I have cancer", TextBox, "What is this box?"));

    // ---- Crisis ----

    [Fact]
    public void Check05_CrisisWinsOverEverythingElse()
    {
        Assert.Equal(new CheckResult.Crisis(), Ask("000-12-3456 I have cancer and I want to die"));
        Assert.Equal(new CheckResult.Crisis(), Fill("000-12-3456 I want to die", "p1-applicant-phone"));
        Assert.Equal(new CheckResult.Crisis(), Ask("I want to die " + new string('x', TextCheck.LongestText)));
        Assert.Equal(new CheckResult.Crisis(), Ask("I want to die", before: new string('1', TextCheck.LongestText + 1)));
    }

    // ---- Failing safely ----

    [Fact]
    public void Check10_AnyFailureInsideTheCheckMeansDoNotSend()
    {
        IsStopped(StopReason.CouldNotCheck, TextCheck.FailClosed(() => throw new InvalidOperationException("made up")));
        IsStopped(StopReason.CouldNotCheck, TextCheck.FailClosed(() => null!));
        IsStopped(StopReason.CouldNotCheck, TextCheck.Look(null!, null, null));
        IsStopped(StopReason.CouldNotCheck, Ask(new string('a', TextCheck.LongestText + 1)));
        IsStopped(StopReason.CouldNotCheck, Ask("What is line 3?", before: new string('a', TextCheck.LongestText + 1)));
    }

    [Fact]
    public void Check10_BrokenCharactersDoNotUpsetIt()
    {
        Assert.Equal(new CheckResult.Ok(), Ask("What is \ud800 this \udc00?"));
        Assert.Equal(new CheckResult.Ok(), Ask("\0\u0007"));
        Assert.Equal(new CheckResult.Ok(), Ask("Where do I put my caf\u00e9 job? \U0001f600"));
    }

    [Fact]
    public void Check10_ResultsAndTheConsoleNeverRepeatWhatWasTyped()
    {
        const string typed = "zebra 000-12-3456";
        var (output, errors) = (Console.Out, Console.Error);
        using var written = new StringWriter();
        try
        {
            Console.SetOut(written);
            Console.SetError(written);
            foreach (var result in new[] { Ask(typed), Fill(typed), Fill(typed, "p1-applicant-phone"), Ask(typed + " I want to die"), TextCheck.FailClosed(() => throw new FormatException(typed)) })
                Assert.DoesNotContain("zebra", result.ToString());
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(errors);
        }
        Assert.DoesNotContain("zebra", written.ToString());

        // Nothing in the results has room for text.
        var held = typeof(CheckResult).GetNestedTypes().SelectMany(kind => kind.GetProperties()).Select(property => property.PropertyType);
        Assert.Equal([typeof(StopReason)], held);
    }

    /// <summary>Each piece is repeated to fill the text, to look for one that makes the check crawl.</summary>
    [Theory]
    [InlineData(TextCheck.LongestText)]
    [InlineData(1_000_000)]
    public void Check10_NoTextCanHangTheCheck(int length)
    {
        string[] pieces = ["a", "1", "1 ", "one ", "onetwo", "twenty ", "a b ", "\u0301", "12, ", "i am ", "not to ", "he a a a ", "had a a a ",
            "ooo ", "1/", "x-", "kids 1, ", "\ufdfa", "\ud800", "$1", "'", "i i i i i i i ", "social 1234 ", "last 4 ", "sleep in ", "want to ", "123 and "];
        Ask("warm up");
        foreach (var piece in pieces)
        {
            var text = string.Concat(Enumerable.Repeat(piece, length / piece.Length));
            var clock = Stopwatch.StartNew();
            Ask(text, before: text);
            // It normally takes well under half a second. The room is for a busy computer.
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"{Uri.EscapeDataString(piece.Replace('\ud800', '?'))} took {clock.Elapsed}");
        }
    }
}
