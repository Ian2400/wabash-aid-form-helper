using System.Text.RegularExpressions;
using AidFormHelper.Form;
using PdfSharp.Pdf.IO;

namespace AidFormHelper.Tests.Form;

/// <summary>An answer too long for one line at 9 point takes two lines at 8 point where the blank form has the room.</summary>
public class FormTwoLineTests
{
    static readonly string FormFolder = Path.Combine(AppContext.BaseDirectory, "form");
    static readonly string BlankFile = Path.Combine(FormFolder, "ta1-blank.pdf");
    static readonly FormMap Map = FormMap.Load(Path.Combine(FormFolder, "ta1-field-map.json"), BlankFile);

    const string LongAddress = "4821 South Pennsylvania Street, North Manchester, IN";

    static AnswerSet With(params (string Id, int Row, string Text)[] written)
    {
        var answers = new AnswerSet();
        foreach (var (id, row, text) in written) answers.Write(id, text, row);
        return answers;
    }

    /// <summary>The words of each answer as they will be drawn, one text for each line, with the letter size.</summary>
    static List<(string Id, string[] Lines, double[] Sizes)> Drawn(AnswerSet answers) => [.. new Layout(Map, answers).WrittenAnswers
        .Select(answer => (answer.Item.Id, answer.Lines.Select(line => line.Text).ToArray(), answer.Lines.Select(line => line.Font.Size).ToArray()))];

    static (string Id, string[] Lines, double[] Sizes) OnlyOne(string id, int row, string text) => Assert.Single(Drawn(With((id, row, text))));

    static async Task NothingChanged(FilledForm filled) => Assert.Empty(await FormCheck.Changes(File.ReadAllBytes(BlankFile), filled.Pdf,
        [.. Enumerable.Range(1, 12).Concat(filled.ExtraPages.Select(extra => extra.CopyOf)).Select((from, i) => new FilledPage(from,
            [.. filled.Marks.Where(mark => mark.PdfPage == i + 1).Select(mark => new AnswerSpace(mark.Area, mark.IsCircle))]))]));

    [Fact]
    public async Task Check08_NothingCutOff_SixLongAddressesTakeTwoLinesEach()
    {
        string[] addresses =
        [
            LongAddress, "1370 North Huntington Avenue, Columbia City, IN", "908 East Gypsy Jay Parkway Apt 12, Fort Wayne, IN 46802",
            "2215 Quigley Bypass Road, South Whitley, IN 46787", "77 Old County Highway 114, Lagro, IN 46941", "6104 Juniper Valley Lane, Indianapolis, IN 46220",
        ];
        var answers = With([.. addresses.SelectMany((address, row) => new[]
        {
            ("relative.address", row, address), ("relative.name", row, "Gwendolyn Fitzgerald-Hernandez-Quigley"),
            ("relative.contact", row, "(765) 555-0142 or (765) 555-0187"), ("relative.help", row, row == 0 ? "No" : "Paid the electric bill in May, but cannot pay again"),
        })]);
        var filled = FormFiller.Fill(Map, answers, practice: false);
        Assert.Empty(filled.NotPrinted);
        Assert.Empty(filled.ExtraPages);

        var drawn = Drawn(answers).Where(answer => answer.Id == "relative.address").ToList();
        Assert.Equal(addresses, drawn.Select(answer => string.Join(' ', answer.Lines)));
        Assert.All(drawn, answer => Assert.Equal([8, 8], answer.Sizes));
        Assert.Equal(["4821 South Pennsylvania Street,", "North Manchester, IN"], drawn[0].Lines);
        // The words in the finished file, in order.
        using var pdf = PdfReader.Open(new MemoryStream(filled.Pdf), PdfDocumentOpenMode.Import);
        var words = FormReader.Words(FormReader.Added(pdf.Pages[4]));
        Assert.All(addresses, address => Assert.Contains(address, words));
        await NothingChanged(filled);
    }

    /// <summary>Every place with room for two lines at once, in every row, with letters that reach up, down and left.</summary>
    [Theory]
    [InlineData("jg|\u00C9y")]
    [InlineData("jg|\u00F1y")]
    [InlineData("jg|\u00E7y")]
    [InlineData("jg|Qy")]
    public async Task Check06_FormUnchanged_WithEveryTwoLineSpaceInUse(string word)
    {
        var rooms = (from item in Map.Items
                     where item.TwoLines is not null
                     from row in Enumerable.Range(0, item.TwoLines!.Length)
                     where item.TwoLines![row] is not null
                     select (item.Id, Row: row)).ToList();
        var answers = new AnswerSet();
        foreach (var (id, row) in rooms)
        {
            // One word more at a time, until it needs the second line.
            for (var count = 2; ; count++)
            {
                var text = string.Join(' ', Enumerable.Repeat(word, count));
                var layout = new Layout(Map, With((id, row, text)));
                if (layout.NotPrinted.Count > 0) break; // some rows are too low for accents on both lines
                if (layout.WrittenAnswers[0].Lines.Count == 1) continue;
                answers.Write(id, text, row);
                break;
            }
        }
        var filled = FormFiller.Fill(Map, answers, practice: false);
        Assert.Empty(filled.NotPrinted);
        if (word.All(char.IsAscii)) Assert.Equal(rooms.Count, answers.Given.Count());
        Assert.All(Drawn(answers), answer => Assert.Equal([8, 8], answer.Sizes));
        await NothingChanged(filled);
    }

    /// <summary>The letters of the two lines, and of the rows above and below, never meet.</summary>
    [Fact]
    public void Check06_FormUnchanged_TwoLinesNeverMeet()
    {
        var written = new Layout(Map, With([.. Enumerable.Range(0, 6).Select(row => ("relative.address", row, LongAddress))])).WrittenAnswers;
        var baselines = written.SelectMany(answer => answer.Lines).Select(line => line.Baseline).ToList();
        Assert.Equal(12, baselines.Count);
        // Plain letters reach 0.745 up and 0.215 down, as shares of the size.
        Assert.All(baselines.Zip(baselines.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 0.96 * 8 - 0.001, $"{pair}"));
    }

    [Theory]
    [InlineData("relative.address", 0, "Apartment 1204, The Very Long Made-up Name Memorial Residences, 4821 South Pennsylvania Street, North Manchester, IN")]
    [InlineData("relative.address", 3, "4821SouthPennsylvaniaStreetNorthManchesterIndiana")] // one word is never cut
    [InlineData("vehicle.make", 0, "Harley-Davidson")]
    [InlineData("relative.help", 0, "Paid the electric bill in May, cannot again")]           // close under the heading
    [InlineData("employment.name", 1, null)]
    [InlineData("landlord.relationship", 0, "My aunt on my mother's side of the family")]
    [InlineData("owed.cable", 0, "200 and 50 more later")]                                    // "$" would stand beside "50 more"
    [InlineData("payment.to", 2, "Wabash City Water and Sewer Utilities")]                    // a lower row than its neighbors
    public void Check08_NothingCutOff_WithoutRoomForTwoLinesItIsStillReported(string id, int row, string? text)
    {
        var answers = text is null ? With(("name.first", row, "Jonathan"), ("name.last", row, "Rodriguez-Villanueva")) : With((id, row, text));
        Assert.Equal([(id, row, Reason.TooLong)], FormFiller.Fill(Map, answers, practice: false).NotPrinted.Select(left => (left.FieldId, left.Row, left.Reason)));
        Assert.Equal([(id, row, Reason.TooLong)], FormFiller.WouldNotPrint(Map, answers).Select(left => (left.FieldId, left.Row, left.Reason)));
        Assert.DoesNotContain(Drawn(answers), answer => answer.Id == id);
    }

    [Fact]
    public void Check08_NothingCutOff_TheNextRowHasTheRoom()
    {
        Assert.Equal([8, 8], OnlyOne("relative.help", 1, "Paid the electric bill in May, cannot again").Sizes);
        Assert.Equal([8, 8], OnlyOne("payment.to", 1, "Wabash City Water and Sewer Utilities").Sizes);
    }

    /// <summary>Tries every length of answer in every space: 8 point is only ever used for exactly two lines, and only when 9 point fails.</summary>
    [Fact]
    public void Check08_NothingCutOff_SmallPrintIsOnlyForTwoLines()
    {
        var small = 0;
        for (var length = 1; length <= 60; length++)
        {
            var text = string.Join(' ', Enumerable.Repeat("Sample", length));
            var answers = new AnswerSet();
            foreach (var item in Map.Items.Where(item => item is { Kind: "text", FilledFrom: null, Format: null or "money" or "date-text" }))
                for (var row = 0; row < item.Places!.Length; row++) answers.Write(item.Id, text, row);
            foreach (var answer in Drawn(answers))
            {
                var size = Assert.Single(answer.Sizes.Distinct());
                Assert.Contains(size, new[] { 10, 9.5, 9, 8 });
                Assert.True(size > 8 || answer.Lines.Length == 2, $"{answer.Id}: {answer.Lines.Length} lines at 8 point");
                if (size == 8) small++;
            }
        }
        Assert.True(small > 100, "8 point was hardly tried");

        // The sizes in a finished file. The practice mark has its own.
        var household = Household.Of(adults: 3, people: 7);
        household.Write("relative.address", LongAddress);
        using var pdf = PdfReader.Open(new MemoryStream(FormFiller.Fill(Map, household, practice: false).Pdf), PdfDocumentOpenMode.Import);
        var sizes = Enumerable.Range(0, pdf.PageCount).SelectMany(i => Regex.Matches(FormReader.Added(pdf.Pages[i]), @"/\S+ (-?[\d.]+) Tf")).Select(match => match.Groups[1].Value.TrimStart('-')).ToList();
        Assert.NotEmpty(sizes);
        Assert.All(sizes, size => Assert.Contains(size, new[] { "10", "9.5", "9", "8" }));
        Assert.Single(sizes, "8");
    }

    [Fact]
    public void Check08_NothingCutOff_TheBreakIsWhereAPersonWouldPutIt()
    {
        // These would fit on one line at 8 point, which is never used.
        Assert.Equal(["4821 South Pennsylvania Street,", "Kokomo"], OnlyOne("relative.address", 3, "4821 South Pennsylvania Street, Kokomo").Lines);
        Assert.Equal(["4821 South Pennsylvania Street", "Kokomo"], OnlyOne("relative.address", 3, "4821 South Pennsylvania Street Kokomo").Lines);
        // The person's own line break comes first, then a comma, and with neither the first line takes what it can.
        Assert.Equal(["4821 South Pennsylvania Street, North", "Manchester, IN"], OnlyOne("relative.address", 3, "4821 South Pennsylvania Street, North\nManchester, IN").Lines);
        Assert.Equal(["Lot 4,", "4821 South Pennsylvania Street, Peru, IN"], OnlyOne("relative.address", 3, "Lot 4, 4821 South Pennsylvania Street, Peru, IN").Lines);
        Assert.Equal(["4821 South Pennsylvania Street North", "Manchester Indiana"], OnlyOne("relative.address", 3, "4821 South Pennsylvania Street North Manchester Indiana").Lines);
    }

    /// <summary>Spaces that already had two lines may use both at 8 point as well.</summary>
    [Fact]
    public void Check08_NothingCutOff_SpacesOfTwoLinesUseThemAtEightPoint()
    {
        foreach (var (id, row) in new[] { ("person.name", 1), ("recent-job.reason", 2), ("address.city", 0), ("previous-address.street", 0) })
        {
            var wordsAt9 = Enumerable.Range(1, 60).Last(count => Drawn(With((id, row, Words(count)))) is [{ } one] && one.Sizes[0] >= 9);
            var next = OnlyOne(id, row, Words(wordsAt9 + 1));
            Assert.Equal([8, 8], next.Sizes);
            Assert.Equal(Words(wordsAt9 + 1), string.Join(' ', next.Lines));
        }
        static string Words(int count) => string.Join(' ', Enumerable.Repeat("ab", count));
    }

    /// <summary>An answer that fits on one line is drawn on that line at 10 point, just as if there were no other room.</summary>
    [Fact]
    public void Check06_FormUnchanged_ShortAnswersStayWhereTheyWere()
    {
        foreach (var item in Map.Items.Where(item => item.TwoLines is not null))
        {
            for (var row = 0; row < item.Places!.Length; row++)
            {
                var answer = Assert.Single(new Layout(Map, With((item.Id, row, "Army"))).WrittenAnswers);
                var place = FormMap.Area(item.Places[row]![0]);
                var line = Assert.Single(answer.Lines);
                Assert.Equal(place, Assert.Single(answer.Areas));
                Assert.Equal(("Army", place.X + 0.6, place.Bottom - 2.15, 10.0), (line.Text, line.X, Math.Round(line.Baseline, 6), line.Font.Size));
            }
        }
    }

    /// <summary>A space that holds only a two-line answer is still that adult's filled space, and shared lines keep their owner.</summary>
    [Fact]
    public void Check08_NothingCutOff_TwoLinesCountAsAFilledSpace()
    {
        var filled = FormFiller.Fill(Map, With(("bank.name", 2, "Members Choice Credit Union"),
            ("property.years-owned", 0, "about 12 years"), ("property.years-owned", 1, "9")), practice: false);
        Assert.True(Assert.Single(filled.AdultSpaces, space => space.PdfPage == 3 && space.Filled) is { Row: 2 });
        Assert.Equal(2, filled.Marks.Count(mark => mark.FieldId == "bank.name"));
        Assert.Equal([("property.years-owned", 1, Reason.SharedLinesTaken, (int?)0)], filled.NotPrinted.Select(left => (left.FieldId, left.Row, left.Reason, left.LinesHeldByRow)));
    }
}
