using System.Text.RegularExpressions;
using AidFormHelper.Form;
using PdfSharp.Drawing;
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

    /// <summary>With dots a quarter of the size FormCheck uses: all new ink is in its own space, and none is on or against print.</summary>
    static async Task InkStaysInItsSpace(FilledForm filled, int page)
    {
        const int dots = 8;
        var blank = await FormReader.LookAt(File.ReadAllBytes(BlankFile), page, dots);
        var after = await FormReader.LookAt(filled.Pdf, page, dots);
        var room = new bool[blank.Width * blank.Height];
        foreach (var area in filled.Marks.Where(mark => mark.PdfPage == page).Select(mark => mark.Area))
            for (var y = (int)(area.Y * dots); y <= area.Bottom * dots; y++) // Windows puts the soft edge of a tail one dot low
                Array.Fill(room, true, y * blank.Width + (int)(area.X * dots), (int)Math.Ceiling(area.Width * dots));

        var (outside, touching) = (0, 0);
        for (var dot = 0; dot < room.Length; dot++)
        {
            if (Math.Abs(after.Shades[dot * 4] - blank.Shades[dot * 4]) <= 2) continue;
            if (!room[dot]) outside++;
            if (new[] { -1, 0, 1 }.Any(down => new[] { -1, 0, 1 }.Any(right => blank.IsPrinted(dot + down * blank.Width + right)))) touching++;
        }
        Assert.True((outside, touching) == (0, 0), $"page {page}: {outside} dots outside, {touching} against print");
    }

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

    static List<(string Id, int Row, XRect Room)> Rooms => [.. from item in Map.Items
                                                                where item.TwoLines is not null
                                                                from row in Enumerable.Range(0, item.TwoLines!.Length)
                                                                where item.TwoLines![row] is not null
                                                                select (item.Id, row, FormMap.Area(item.TwoLines![row]!))];

    /// <summary>
    /// Every place with room for two lines at once, in every row, with letters that reach up, down and left. The same tall
    /// letters are on both lines, so the lowest rows refuse some, and the count says how many of the 186 take them.
    /// </summary>
    [Theory]
    [InlineData("jg|Qy", 186)]
    [InlineData("jg|\u00F1y", 186)]
    [InlineData("jg|\u00E9y", 186)]
    [InlineData("jg|\u00E7y", 71)] // the tail reaches lower
    [InlineData("jg|\u00C9y", 10)] // a tall capital on both lines
    public async Task Check06_FormUnchanged_WithEveryTwoLineSpaceInUse(string word, int fits)
    {
        Assert.Equal(186, Rooms.Count);
        var answers = new AnswerSet();
        foreach (var (id, row, _) in Rooms)
        {
            // One word more at a time, until it needs the second line.
            for (var count = 2; ; count++)
            {
                var text = string.Join(' ', Enumerable.Repeat(word, count));
                var layout = new Layout(Map, With((id, row, text)));
                if (layout.NotPrinted.Count > 0) break;
                if (layout.WrittenAnswers[0].Lines.Count == 1) continue;
                answers.Write(id, text, row);
                break;
            }
        }
        Assert.Equal(fits, answers.Given.Count());
        var filled = FormFiller.Fill(Map, answers, practice: false);
        Assert.Empty(filled.NotPrinted);
        Assert.All(Drawn(answers), answer => Assert.Equal([8, 8], answer.Sizes));
        // At FormCheck's 2 dots to a point, Windows shows the accent on this letter up to one dot higher than it is,
        // which looks like touching the print above the lowest rows. Smaller dots show that it does not.
        if (!word.Contains('\u00E9')) await NothingChanged(filled);
        else for (var page = 3; page <= 6; page++) await InkStaysInItsSpace(filled, page);
    }

    /// <summary>
    /// A tall letter on one line only moves the first line: down from the print above it, or up from the second line.
    /// The heights are the font's own: A with an accent reaches 0.867 of the size up, and g 0.208 down.
    /// </summary>
    [Theory]
    [InlineData("\u00C1g", "ag", 0.867, 0.725)]
    [InlineData("ag", "\u00C1g", 0.725, 0.867)]
    [InlineData("\u00E7g", "\u00E9g", 0.725, 0.736)]
    public void Check06_FormUnchanged_ATallLetterMovesTheFirstLine(string first, string second, double firstUp, double secondUp)
    {
        var tried = 0;
        foreach (var (id, row, room) in Rooms)
        {
            // The person's own line break, with words added to each line in turn until one line is not enough.
            for (var more = 0; ; more++)
            {
                var top = first + string.Concat(Enumerable.Repeat(" ag", more / 2));
                var bottom = second + string.Concat(Enumerable.Repeat(" ag", (more + 1) / 2));
                var layout = new Layout(Map, With((id, row, $"{top}\n{bottom}")));
                if (layout.NotPrinted.Count > 0) break;
                if (layout.WrittenAnswers[0].Lines is not [var one, var two]) continue;
                if (one.Text != top) break; // the tall letter did not fit on its own line, so the words were parted elsewhere
                Assert.True(one.Baseline - firstUp * 8 >= room.Y - 0.001, $"{id}, row {row}: above its room");
                Assert.True(two.Baseline - secondUp * 8 >= one.Baseline + 0.208 * 8 - 0.001, $"{id}, row {row}: the lines meet");
                Assert.True(two.Baseline + 0.208 * 8 <= room.Bottom + 0.001, $"{id}, row {row}: below its room");
                tried++;
                break;
            }
        }
        Assert.True(tried > 50, $"only {tried} rows were tried");
    }

    /// <summary>The program's heights for small print against the outlines in the font file. No letter may be taller than the program thinks.</summary>
    [Fact]
    public void Check06_FormUnchanged_LetterHeightsAreTheFontsOwn()
    {
        using var file = typeof(Fonts.HelperFont).Assembly.GetManifestResourceStream("LiberationSans-Regular.ttf")!;
        var font = new byte[file.Length];
        file.ReadExactly(font);
        int U16(int at) => font[at] << 8 | font[at + 1];
        int I16(int at) => (short)U16(at);
        int U32(int at) => U16(at) << 16 | U16(at + 2);
        int Table(string name) => U32(Enumerable.Range(0, U16(4)).Select(i => 12 + 16 * i).Single(at => System.Text.Encoding.ASCII.GetString(font, at, 4) == name) + 8);
        var (head, glyphs, places) = (Table("head"), Table("glyf"), Table("loca"));
        int Start(int glyph) => I16(head + 50) == 0 ? 2 * U16(places + 2 * glyph) : U32(places + 4 * glyph);

        var tall = new List<string>();
        var looked = 0;
        for (var letter = '!'; letter < 0xD800; letter++)
        {
            if (char.IsWhiteSpace(letter) || !Lettering.CanPrint(letter.ToString())) continue;
            var glyph = PdfSharp.Fonts.GlyphHelper.GlyphIndexFromCodePoint(letter, Fonts.HelperFont.Create(8));
            if (Start(glyph) == Start(glyph + 1)) continue; // nothing to draw
            var up = (double)I16(glyphs + Start(glyph) + 8) / U16(head + 18);
            looked++;
            if (up > Lettering.SmallUp(letter)) tall.Add($"{letter} {up:F3}");
        }
        Assert.True(looked > 500, $"only {looked} letters");
        Assert.Empty(tall);
    }

    [Theory]
    [InlineData("relative.address", 3, "4821 Calle Pe\u00F1a, Apartamento 3, Logansport, IN", "4821 Calle Pe\u00F1a,")]
    [InlineData("bank.name", 0, "Cooperativa de Cr\u00E9dito Pe\u00F1a", "Cooperativa de Cr\u00E9dito")]
    [InlineData("debt.creditor", 0, "Muebler\u00EDa y Electr\u00F3nica Pe\u00F1a", "Muebler\u00EDa y Electr\u00F3nica")]
    [InlineData("relative.address", 2, "Jos\u00E9 Mart\u00ED Apts, 48 Pe\u00F1a Street, North Manchester, IN", "Jos\u00E9 Mart\u00ED Apts,")]
    // The accented capitals fit only on the same line, so the first comma will not do.
    [InlineData("relative.address", 1, "\u00C1vila Apts, 48 \u00C1lamo Street, North Manchester, IN", "\u00C1vila Apts, 48 \u00C1lamo Street,")]
    // A very short start is no place to break.
    [InlineData("relative.help", 1, ", they cannot help us again this year, sorry", ", they cannot help us again this year,")]
    [InlineData("relative.help", 1, "No, they cannot help us again until May", "No, they cannot help us again until")]
    // Never inside a sum, a date or a phone number.
    [InlineData("debt.amount", 0, "still owe them $1 200", "still owe them")]
    [InlineData("payment.amount", 0, "total was $2, 450", "total was")]
    [InlineData("payment.amount", 0, "they still owe $ 200", "they still owe")]
    [InlineData("relative.contact", 0, "3 / 1 / 2026 - 4 / 15 / 2026", "3 / 1 / 2026 -")]
    [InlineData("relative.contact", 1, "(765) 555-0142 or (765) 555-0187", "(765) 555-0142 or")]
    [InlineData("relative.contact", 1, "765 555 0142 or 765 555 0187", "765 555 0142 or")]
    [InlineData("relative.contact", 1, "765 - 555 - 0142 or 765 - 555 - 0187", "765 - 555 - 0142 or")]
    [InlineData("property.years-owned", 0, "about 3 1/2", "about")]
    [InlineData("debt.last-paid", 0, "we paid for about 1 1/2 months", "we paid for about")]
    [InlineData("payment.amount", 0, "it came to $2 million", "it came to")]
    [InlineData("payment.amount", 0, "it came to $5 Thousand", "it came to")]
    [InlineData("payment.amount", 0, "it comes to $2 hundred", "it comes to")]
    [InlineData("payment.amount", 0, "it all came to $5 k", "it all came to")]
    [InlineData("payment.amount", 0, "it was $1,200 .50", "it was")]
    [InlineData("payment.amount", 0, "it came to $1 ,200", "it came to")]
    [InlineData("payment.amount", 0, "between $50 -$75", "between")]
    [InlineData("payment.amount", 0, "between $50 - $75", "between $50 -")]
    [InlineData("payment.amount", 0, "it came to $1. 200", "it came to")]
    [InlineData("relative.contact", 1, "765 555. 0142 or 765 555. 0187", "765 555. 0142 or")]
    // These may be parted.
    [InlineData("relative.contact", 0, "765-555-0142, 765-555-0187", "765-555-0142,")]
    [InlineData("relative.contact", 0, "765-555-0142 765-555-0187", "765-555-0142")]
    [InlineData("relative.contact", 0, "765 555 0142, 765 555 0187", "765 555 0142,")]
    [InlineData("relative.contact", 0, "765 555 0142 765 555 0187", "765 555 0142")]
    [InlineData("relative.contact", 0, "765.555.0142, 765.555.0187", "765.555.0142,")]
    [InlineData("relative.contact", 0, "home 765-555-0142, 765-555-0187", "home 765-555-0142,")]
    [InlineData("relative.contact", 3, "765-555-0142, 765-555-0187", "765-555-0142,")]
    [InlineData("relative.contact", 3, "765-555-0142 765-555-0187", "765-555-0142")]
    [InlineData("relative.contact", 3, "765 555 0142, 765 555 0187", "765 555 0142,")]
    [InlineData("relative.contact", 3, "765 555 0142 765 555 0187", "765 555 0142")]
    [InlineData("relative.contact", 3, "765.555.0142, 765.555.0187", "765.555.0142,")]
    [InlineData("relative.contact", 3, "home 765-555-0142, 765-555-0187", "home 765-555-0142,")]
    [InlineData("debt.purchased", 0, "December 15, 2026", "December 15,")]
    [InlineData("debt.last-paid", 0, "12/1, 12/8, 12/15, 12/22", "12/1,")]
    [InlineData("debt.last-paid", 0, "12/1 12/8 12/15 12/22", "12/1 12/8 12/15")]
    [InlineData("debt.last-paid", 0, "12/15 12/22 1/5 1/8", "12/15 12/22 1/5")]
    [InlineData("relative.address", 1, "Apt 4, 200 Main Street, North Manchester, IN", "Apt 4, 200 Main Street,")]
    // Words the person put on two lines stay as they were.
    [InlineData("relative.contact", 0, "(765) 555-0142 Ana\n765 555-0187 Luis", "(765) 555-0142 Ana")]
    [InlineData("relative.contact", 0, "765 555-0142\n765 555-0187", "765 555-0142")]
    public void Check08_NothingCutOff_TheBreakFitsAndPartsNoNumber(string id, int row, string text, string first)
    {
        var drawn = OnlyOne(id, row, text);
        Assert.Equal([8, 8], drawn.Sizes);
        Assert.Equal([first, text[(first.Length + 1)..]], drawn.Lines);
    }

    [Theory]
    [InlineData("payment.amount", "$1 200 000 000 000 000")]
    [InlineData("relative.contact", "$1 200 300 400 500 600 700 800")]
    [InlineData("debt.purchased", "12 / 15 / 2026 / 12 / 16")]
    [InlineData("property.years-owned", "about 3 1/2 years")] // too narrow for "3 1/2 years"
    public void Check08_NothingCutOff_WithNoOtherBreakANumberIsReported(string id, string text) =>
        Assert.Equal([(id, Reason.TooLong)], FormFiller.WouldNotPrint(Map, With((id, 0, text))).Select(left => (left.FieldId, left.Reason)));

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
        // The person's own line break comes first, then a comma that leaves more than a short word, and with neither the first line takes what it can.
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
