using System.Diagnostics;
using System.Text;
using AidFormHelper.Form;

namespace AidFormHelper.Tests.Form;

/// <summary>What the filler tells staff and the screen: what is left to write by hand, whose space is whose, and what is missing.</summary>
public class FormReportTests
{
    static readonly string FormFolder = Path.Combine(AppContext.BaseDirectory, "form");
    static readonly FormMap Map = FormMap.Load(Path.Combine(FormFolder, "ta1-field-map.json"), Path.Combine(FormFolder, "ta1-blank.pdf"));

    static FilledForm Fill(AnswerSet answers) => FormFiller.Fill(Map, answers, practice: false);

    static AnswerSet With(params (string Id, int Row, string Text)[] written)
    {
        var answers = new AnswerSet();
        foreach (var (id, row, text) in written) answers.Write(id, text, row);
        return answers;
    }

    static List<string> Words(FilledForm filled)
    {
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(filled.Pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        return [.. Enumerable.Range(0, pdf.PageCount).Select(i => FormReader.Words(FormReader.Added(pdf.Pages[i])))];
    }

    // ---- Dates

    [Fact]
    public void Check08_NothingCutOff_AFullDateFitsInEveryDateSpace()
    {
        string[] asText = ["recent-job.ended", "second-job.ended", "military.enlisted", "military.discharged", "debt.purchased", "debt.last-paid"];
        var fields = Map.Fields.Where(field => field.Format is "date" or "date-text" || asText.Contains(field.Id)).ToList();
        Assert.Equal(2 + 12 + 5 + 6, fields.Count);
        foreach (var date in new[] { "12/20/2026", "12-28-2088", "2026-12-20" })
        {
            var answers = new AnswerSet();
            foreach (var field in fields)
                for (var row = 0; row < (field.MaxRows is { } rows ? 2 * rows : 1); row++) answers.Write(field.Id, date, row);
            Assert.Empty(Fill(answers).NotPrinted);
        }
    }

    [Theory]
    [InlineData("31/12/1985", false)]
    [InlineData("85-05-04", false)]
    [InlineData("0/99/0000", false)]
    [InlineData("2/29/2025", false)]
    [InlineData("1985-13-01", false)]
    [InlineData("2/29/2024", true)]
    [InlineData("12/31/85", true)]
    [InlineData("1985-05-04", true)]
    public void Check08_NothingCutOff_ADateThatDoesNotExistIsReported(string date, bool prints)
    {
        foreach (var field in Map.Fields.Where(field => field.Format is "date" or "date-text"))
        {
            var filled = FormFiller.WouldNotPrint(Map, With((field.Id, 0, date)));
            Assert.Equal(prints ? [] : [(field.Id, Reason.WrongShape)], filled.Select(left => (left.FieldId, left.Reason)));
        }
    }

    [Fact]
    public void Check08_NothingCutOff_DatePartsAreNeverReordered()
    {
        Assert.Contains("5 4 1985", Words(Fill(With(("birthdate", 0, "5/4/1985"))))[0]);
        Assert.Contains("05 04 1985", Words(Fill(With(("birthdate", 0, "1985-05-04"))))[0]);
        Assert.Contains("June 2023", Words(Fill(With(("rent.move-in-date", 0, "June 2023"))))[3]);
    }

    // ---- Odd characters

    /// <summary>Tries every character there is. Each is printed or reported, and none may stop the form.</summary>
    [Fact]
    public void Check08_NothingCutOff_NoCharacterStopsTheForm()
    {
        var printable = new List<string>();
        for (var code = 1; code <= 0x10FFFF; code++)
        {
            if (code is > 0x323AF and < 0xE0000 or > 0xE01FF and < 0x10FFF0) continue; // nothing is assigned there
            var letter = code is >= 0xD800 and <= 0xDFFF ? ((char)code).ToString() : char.ConvertFromUtf32(code);
            var tidy = Lettering.Tidy($"a{letter}");
            if (tidy is not null && Lettering.CanPrint(tidy)) printable.Add(letter);
        }
        Assert.InRange(printable.Count, 500, 10_000);

        var answers = new AnswerSet();
        foreach (var (some, i) in printable.Chunk(6).Select((some, i) => (some, i)))
            answers.Write(new[] { "payment.to", "debt.creditor", "relative.name" }[i % 3], string.Join(' ', some.Select(letter => $"a{letter}")), i / 3);
        Assert.All(Fill(answers).NotPrinted, left => Assert.Equal(Reason.TooLong, left.Reason));
    }

    [Theory]
    [InlineData("Te\uFFFEsty")]
    [InlineData("Te\uFFFFsty")]
    [InlineData("Te\uFDD0sty")]
    [InlineData("Te\U0001FFFEsty")]
    [InlineData("Te\uD83Dsty")]
    [InlineData("Te\u200Dsty")] // the joiners can change how letters look
    [InlineData("Te\u200Csty")]
    [InlineData("Te\u202Esty")] // turns the rest of the line around
    public void Check08_NothingCutOff_ACharacterThatIsNotALetterIsReportedAndTheRestPrints(string name)
    {
        var filled = Fill(With(("name.last", 0, name), ("name.first", 0, "Sample")));
        Assert.Equal([("name.last", Reason.LetterNotAvailable)], filled.NotPrinted.Select(left => (left.FieldId, left.Reason)));
        Assert.Contains("Sample", Words(filled)[0]);
    }

    [Theory]
    [InlineData("\uFEFFSam\u00ADple\u200B")]
    [InlineData("\u202A\u200ESample\u200F\u202C")]
    [InlineData("\u2068Sam\u2060ple\u2069")]
    public void Check08_NothingCutOff_HiddenCharactersFromPastingAreDropped(string pasted)
    {
        var filled = Fill(With(("name.last", 0, pasted), ("phone", 0, "\u202D(765) 555-0142\u202C"), ("name.first", 0, "\u200B")));
        Assert.Empty(filled.NotPrinted);
        Assert.Equal("765 555 0142 Sample", Words(filled)[0]);
    }

    [Fact]
    public void Check08_NothingCutOff_ALoneDollarSignIsReported()
    {
        foreach (var field in Map.Fields.Where(field => field.Format == "money"))
            Assert.Equal([Reason.WrongShape], Fill(With((field.Id, 0, "$"))).NotPrinted.Select(left => left.Reason));
    }

    // ---- What staff finish by hand

    [Theory]
    [InlineData("relative.address", 7, "relative 8", "second line", 13)]
    [InlineData("debt.creditor", 8, "debt 9", "ninth line", 5)]
    [InlineData("payment.to", 14, "payment 15", "right side, second line", 6)]
    [InlineData("payment.to", 28, "payment 29", "left side, third line", 13)]
    [InlineData("person.name", 7, "household member 8", "second line", 13)]
    [InlineData("vehicle.make", 2, "vehicle 3", "third line", 3)]
    [InlineData("bank.name", 0, "adult 1", "Applicant space", 3)]
    [InlineData("bank.name", 4, "adult 5", "second Other Adult space", 14)]
    [InlineData("request", 0, null, null, 6)]
    public void Check08_NothingCutOff_StaffAreToldWhereAMissingAnswerGoes(string item, int row, string? called, string? place, int page)
    {
        const string longName = "Secretname";
        var filled = Fill(With((item, row, string.Join(' ', Enumerable.Repeat(longName, 60)))));
        var left = Assert.Single(filled.NotPrinted);
        Assert.Equal((item, row, called, place, page), (left.FieldId, left.Row, left.RowName, left.Place, left.PdfPage));
        Assert.DoesNotContain(longName, $"{left} {string.Join(' ', filled.ExtraPages)} {string.Join(' ', filled.AdultSpaces)} {string.Join(' ', filled.Gaps)}");
    }

    [Fact]
    public void Check08_NothingCutOff_ARepeatedNameSaysWhereItComesFrom()
    {
        var filled = Fill(With(("name.first", 1, "Maximiliana-Josephine"), ("name.last", 1, "Featherstonehaugh-Sample")));
        Assert.Equal([("income-status.name", 3), ("employment.name", 4)], filled.NotPrinted.Select(left => (left.FieldId, left.PdfPage)));
        foreach (var left in filled.NotPrinted)
        {
            Assert.Equal(["name.first", "name.last"], left.FilledFrom);
            Assert.Equal(["name.first", "name.last"], Map.Find(left.FieldId)!.FilledFrom);
            Assert.Equal(("adult 2", "first Other Adult space"), (left.RowName, left.Place));
        }
        Assert.Equal(["income-status.name", "employment.name"], Map.RepeatedNames.Select(field => field.Id));
        Assert.DoesNotContain(Map.Fields, field => field.FilledFrom.Count > 0);
        Assert.Null(Map.Find("no-such-item"));
    }

    [Fact]
    public void Check08_NothingCutOff_StaffAreToldWhoIsInEachAdultSpace()
    {
        var answers = With(("name.last", 0, "One"), ("name.last", 1, "Two"), ("bank.name", 1, "Bank"), ("bank.name", 3, "Bank"));
        answers.Choose("property", "No", 1);
        answers.Adults = 5;
        var filled = Fill(answers);

        Assert.Equal([1, 3, 4, 7, 8, 9, 13, 14, 15, 16, 17, 18], filled.AdultSpaces.Select(space => space.PdfPage).Distinct());
        Assert.All(filled.AdultSpaces.GroupBy(space => space.PdfPage), page => Assert.Equal(["Applicant", "first Other Adult", "second Other Adult"], page.Select(space => space.Space)));
        (int?, string?, bool)[] On(int page) => [.. filled.AdultSpaces.Where(space => space.PdfPage == page).Select(space => (space.Row, space.Name, space.Filled))];
        Assert.Equal([(0, "One", true), (1, "Two", true), (2, null, false)], On(1));
        Assert.Equal([(0, "One", false), (1, "Two", true), (2, null, false)], On(3)); // the name and the bank
        Assert.Equal([(0, "One", false), (1, "Two", true), (2, null, false)], On(4));
        Assert.Equal([(0, "One", false), (1, "Two", false), (2, null, false)], On(7));
        Assert.Equal([(null, null, false), (3, null, true), (4, null, false)], On(14)); // page 3 again
        Assert.Equal([(null, null, false), (3, null, false), (4, null, false)], On(18)); // page 9 again, to sign
        Assert.Contains("(adult 4 gave no name, adult 5 gave no answers)", filled.ExtraPages[0].Purpose);
        Assert.Equal(["adult 3", "adult 5"], filled.Gaps.Select(gap => gap.RowName));
    }

    /// <summary>Any one answer makes that adult's space on that page a filled one, and no other space.</summary>
    [Fact]
    public void Check08_NothingCutOff_OneAnswerIsEnoughToCallASpaceFilled()
    {
        foreach (var item in Map.Items.Where(item => item is { Block: "adult", FilledFrom: null }))
        {
            var answers = new AnswerSet { Adults = 5 };
            if (item.Kind == "text") answers.Write(item.Id, item.Format switch { "date" => "1/1/2020", _ => "1" }, 4);
            else answers.Choose(item.Id, item.Choices!.Keys.First(), 4);
            var filled = Fill(answers);
            var said = Assert.Single(filled.AdultSpaces, space => space.Filled && space.CopyOf == item.Page);
            Assert.Equal((4, "second Other Adult"), (said.Row, said.Space));
        }
    }

    [Fact]
    public void Check08_NothingCutOff_AnAdultWithNoAnswersStillGetsPagesToSign()
    {
        var answers = With(("name.last", 0, "One"));
        answers.Adults = 4;
        var filled = Fill(answers);
        Assert.Equal([1, 3, 4, 7, 8, 9], filled.ExtraPages.Select(extra => extra.CopyOf));
        Assert.All(filled.ExtraPages, extra => Assert.EndsWith("adult 4 (adult 4 gave no answers)", extra.Purpose));
        Assert.Equal(["adult 2", "adult 3", "adult 4"], filled.Gaps.Select(gap => gap.RowName));
    }

    /// <summary>Page 3 has room for two lines above the line for a name, just under the heading. Page 4 has room for one.</summary>
    [Fact]
    public async Task Check08_NothingCutOff_ALongNameUsesTwoLinesOnPage3()
    {
        var filled = Fill(With(
            ("name.first", 1, "Jonathan"), ("name.last", 1, "Rodriguez-Villanueva"), ("name.first", 2, "Guadalupe"), ("name.last", 2, "Rodr\u00EDguez-Villanueva"),
            ("name.first", 3, "Alexander"), ("name.last", 3, "Fitzgerald-Hernandez"), ("name.first", 4, "Stephanie"), ("name.last", 4, "Schwarzenberger")));
        Assert.All(filled.NotPrinted, left => Assert.Equal("employment.name", left.FieldId));
        Assert.Equal(4, filled.Marks.Where(mark => mark.PdfPage == 3 && mark.FieldId == "income-status.name").Count()); // two lines for each of two names
        Assert.Empty(await FormCheck.Changes(File.ReadAllBytes(Path.Combine(FormFolder, "ta1-blank.pdf")), filled.Pdf,
            [.. Enumerable.Range(1, 12).Concat(filled.ExtraPages.Select(extra => extra.CopyOf)).Select((from, i) => new FilledPage(from,
                [.. filled.Marks.Where(mark => mark.PdfPage == i + 1).Select(mark => new AnswerSpace(mark.Area))]))]));
    }

    // ---- Lines that adults share

    [Fact]
    public void Check08_NothingCutOff_SharedLinesGoOnTheAnsweringAdultsPage()
    {
        var filled = Fill(With(("property.address", 1, "Second"), ("property.address", 4, "Fifth"), ("employment-status.explanation", 6, "Seventh")));
        Assert.Empty(filled.NotPrinted);
        var words = Words(filled);
        int PageOf(int from, int copy) => filled.ExtraPages.Where(extra => extra.CopyOf == from).ElementAt(copy - 1).PdfPage;
        Assert.Equal("Second", words[3]);
        Assert.Equal("Fifth", words[PageOf(4, 1) - 1]);
        Assert.Equal("Seventh", words[PageOf(3, 2) - 1]);
        Assert.Equal(["employment-status.explanation", "property.address", "property.mortgage-company", "property.mortgage-payment", "property.years-owned", "property.market-value"],
            Map.Fields.Where(field => field.Shared).Select(field => field.Id));
    }

    [Fact]
    public void Check08_NothingCutOff_TwoAdultsOnTheSameSharedLinesAreNeverMixed()
    {
        // Adult 2 gave no mortgage company. Adult 3's must not print beside adult 2's address.
        var filled = Fill(With(("property.address", 1, "Second"), ("property.address", 2, "Third"), ("property.mortgage-company", 2, "Lender"),
            ("employment-status.explanation", 2, "Quit")));
        Assert.Equal([("property.address", "adult 3"), ("property.mortgage-company", "adult 3")], filled.NotPrinted.Select(left => (left.FieldId, left.RowName)));
        Assert.All(filled.NotPrinted, left => Assert.Equal((Reason.SharedLinesTaken, 4, "lines shared by all adults on the page"), (left.Reason, left.PdfPage, left.Place)));
        Assert.Equal(("Second", "Quit"), (Words(filled)[3], Words(filled)[2]));
    }

    [Fact]
    public void Check08_NothingCutOff_StaffAreToldWhoseAnswersHoldTheSharedLines()
    {
        // Three adults are on page 4. Adult 1 answered other questions, so adult 2 holds the lines, not the first adult on the page.
        var filled = Fill(With(("name.last", 0, "One"), ("property.address", 1, "Second"), ("property.address", 2, "Third"),
            ("property.years-owned", 2, "9"), ("request", 0, string.Join(' ', Enumerable.Repeat("endless", 200)))));
        Assert.Equal("Second", Words(filled)[3]);
        Assert.Equal([("property.address", 2, Reason.SharedLinesTaken, (int?)1), ("property.years-owned", 2, Reason.SharedLinesTaken, 1), ("request", 0, Reason.TooLong, null)],
            filled.NotPrinted.Select(left => (left.FieldId, left.Row, left.Reason, left.LinesHeldByRow)));
    }

    [Fact]
    public void Check08_NothingCutOff_TheScreenIsToldWhichAnswersAreBeingPushedOff()
    {
        var answers = With(("property.address", 1, "Second"), ("employment-status.explanation", 1, "Quit"));
        Assert.Empty(FormFiller.WouldNotPrint(Map, answers));

        answers.Write("property.years-owned", "9", 0); // adult 1 begins to type
        Assert.Equal([("property.address", 1, (int?)0)],
            FormFiller.WouldNotPrint(Map, answers, "property.years-owned", 0).Select(left => (left.FieldId, left.Row, left.LinesHeldByRow)));

        // Only for lines in the same group, and only for the adult who holds them.
        answers.Write("employment-status.explanation", "Fired", 0);
        Assert.Equal(["property.address"], FormFiller.WouldNotPrint(Map, answers, "property.years-owned", 0).Select(left => left.FieldId));
        Assert.Empty(FormFiller.WouldNotPrint(Map, answers, "employment-status.laid-off-date", 0));
        Assert.Empty(FormFiller.WouldNotPrint(Map, answers, "property.years-owned", 2));
    }

    // ---- Gaps

    [Fact]
    public void Check08_NothingCutOff_GapsAreReportedAndNobodyIsRenumbered()
    {
        var filled = Fill(With(("debt.creditor", 0, "First"), ("debt.creditor", 2, "Third"), ("payment.to", 59, "Sixtieth"), ("name.last", 5, "Sixth")));
        Assert.Empty(filled.NotPrinted);
        Assert.Equal(["adult 1", "adult 2", "adult 3", "adult 4", "adult 5"], filled.Gaps.Where(gap => gap.RowName.StartsWith("adult")).Select(gap => gap.RowName));
        Assert.Equal(["debt 2"], filled.Gaps.Where(gap => gap.RowName.StartsWith("debt")).Select(gap => gap.RowName));
        Assert.Equal(59, filled.Gaps.Count(gap => gap.RowName.StartsWith("payment")));
        Assert.Equal(["Page 6 again, for payment 60"], filled.ExtraPages.Where(extra => extra.CopyOf == 6).Select(extra => extra.Purpose));
        Assert.Equal(["Page 1 again, for adults 4 to 5 (adult 4 gave no answers, adult 5 gave no answers)", "Page 1 again, for adult 6 (Sixth)"],
            filled.ExtraPages.Where(extra => extra.CopyOf == 1).Select(extra => extra.Purpose));
        Assert.Empty(Fill(Household.Of(3, 4)).Gaps);
        Assert.Empty(Fill(new AnswerSet()).Gaps);
    }

    // ---- The screen

    [Fact]
    public void Check08_NothingCutOff_TheScreenIsToldTheSameAsTheForm()
    {
        var answers = Household.Of(adults: 5, people: 9, vehicles: 4, relatives: 7, debts: 12, payments: 30);
        answers.Write("name.first", "Maximiliana-Josephine", 1);
        answers.Write("name.last", "Featherstonehaugh-Sample", 1);
        answers.Write("request", string.Join(' ', Enumerable.Repeat("endless", 200)));
        var filled = Fill(answers);
        Assert.Equal(filled.NotPrinted.Select(Told), FormFiller.WouldNotPrint(Map, answers).Select(Told));
        Assert.Equal(["income-status.name", "employment.name"], FormFiller.WouldNotPrint(Map, answers, "name.last", 1).Select(left => left.FieldId));
        Assert.Empty(FormFiller.WouldNotPrint(Map, answers, "name.last", 0));
        Assert.Single(FormFiller.WouldNotPrint(Map, answers, "request"));

        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) FormFiller.WouldNotPrint(Map, answers, "request");
        Assert.True(watch.ElapsedMilliseconds / 20 < 100, $"took {watch.ElapsedMilliseconds / 20} ms, too slow to run at each pause in typing");

        static string Told(NotPrinted left) => $"{left with { FilledFrom = [] }}";
    }

    [Fact]
    public void Check06_FormUnchanged_ThePracticeMarkIsAlsoKnownToTheProgram()
    {
        Assert.True(FormFiller.Fill(Map, new AnswerSet(), practice: true).IsPractice);
        Assert.False(FormFiller.Fill(Map, new AnswerSet(), practice: false).IsPractice);
    }
}
