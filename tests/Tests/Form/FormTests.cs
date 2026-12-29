using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AidFormHelper.Form;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;

namespace AidFormHelper.Tests.Form;

/// <summary>Fills the real TA-1 for made-up households and compares every page with the blank one.</summary>
public class FormTests
{
    static readonly string FormFolder = Path.Combine(AppContext.BaseDirectory, "form");
    static readonly string BlankFile = Path.Combine(FormFolder, "ta1-blank.pdf");
    static readonly string MapFile = Path.Combine(FormFolder, "ta1-field-map.json");
    static readonly byte[] Blank = File.ReadAllBytes(BlankFile);
    static readonly FormMap Map = FormMap.Load(MapFile, BlankFile);

    static Task<List<string>> Changes(FilledForm filled) => FormCheck.Changes(Blank, filled.Pdf,
        [.. Enumerable.Range(1, 12).Concat(filled.ExtraPages.Select(extra => extra.CopyOf)).Select((from, i) => new FilledPage(from,
            [.. filled.Marks.Where(mark => mark.PdfPage == i + 1).Select(mark => new AnswerSpace(mark.Area, mark.IsCircle))]))]);

    /// <summary>Compares several filled forms at once, because each comparison takes some seconds.</summary>
    static async Task NothingChanged(params (string Name, FilledForm Filled)[] forms)
    {
        var changes = await Task.WhenAll(forms.Select(form => Task.Run(async () =>
            (await Changes(form.Filled)).Select(change => $"{form.Name}: {change}"))));
        Assert.Empty(changes.SelectMany(change => change));
    }

    // ---- Check 6: the form itself is unchanged

    [Fact]
    public async Task Check06_FormUnchanged()
    {
        (string Name, FilledForm Filled) Fill(int adults, int people, int vehicles, int relatives, int debts, int payments, string extraPages)
        {
            var filled = FormFiller.Fill(Map, Household.Of(adults, people, vehicles, relatives, debts, payments), practice: adults > 1);
            Assert.Empty(filled.NotPrinted);
            Assert.Equal(extraPages, string.Join(' ', filled.ExtraPages.Select(extra => extra.CopyOf)));
            Assert.Equal(Enumerable.Range(13, filled.ExtraPages.Count), filled.ExtraPages.Select(extra => extra.PdfPage));
            return ($"{adults} adults, {people} people", filled);
        }

        await NothingChanged(
            Fill(1, 7, 3, 6, 9, 26, ""),                                      // each table exactly full
            Fill(3, 8, 4, 7, 10, 27, "2 3 5 6"),                              // one more row than each table holds
            Fill(4, 13, 1, 1, 1, 1, "1 2 3 4 7 8 9"),                         // one more adult
            Fill(7, 14, 7, 13, 19, 53, "1 1 2 2 3 3 4 4 5 5 6 6 7 7 8 8 9 9")); // more than one copy holds
    }

    /// <summary>
    /// Every item on every row, with letters that reach far up, down and left, and between the five forms every box
    /// and circle. Each item must also have left ink in its place.
    /// </summary>
    [Fact]
    public async Task Check06_FormUnchanged_WithEveryItemFilled()
    {
        string[] words = ["|g\u00D5j", "|gjQ\u00E7\u00E5", "(\u00C9y)", "j\u00C5,", "\u0141\u0111\u0414\u0449\u0424"];
        var forms = words.Select((word, i) => ($"form {i + 1}", FormFiller.Fill(Map, Household.Everything(Map, word, choice: i), practice: true))).ToArray();
        Assert.All(forms, form => Assert.Empty(form.Item2.NotPrinted));
        await NothingChanged(forms);

        var filled = forms[0].Item2;
        var (blanks, pictures) = (await FormCheck.Look(Blank), await FormCheck.Look(filled.Pdf));
        foreach (var mark in filled.Marks.GroupBy(mark => (mark.PdfPage, mark.FieldId)))
        {
            var from = mark.Key.PdfPage <= 12 ? mark.Key.PdfPage : filled.ExtraPages[mark.Key.PdfPage - 13].CopyOf;
            Assert.True(mark.Any(one => FormCheck.NewInk(blanks[from - 1], pictures[mark.Key.PdfPage - 1], one.Area).Any()),
                $"Nothing was drawn for {mark.Key.FieldId} on page {mark.Key.PdfPage}.");
        }
    }

    [Fact]
    public async Task Check06_FormUnchanged_WordsGoOnClearPaper()
    {
        var blanks = await FormCheck.Look(Blank);
        foreach (var item in Map.Items.Where(item => item.Places is not null))
        {
            foreach (var place in item.Places!.SelectMany(lines => lines ?? []).Concat((item.TwoLines ?? []).OfType<double[]>()))
            {
                var page = blanks[item.Page - 1];
                Assert.False(page.PixelsIn(FormMap.Area(place)).Any(page.IsPrinted), $"{item.Id} has a space with print in it.");
            }
        }
    }

    [Fact]
    public void Check06_FormUnchanged_ADifferentFormIsRefused()
    {
        var folder = Directory.CreateTempSubdirectory("helper-test-");
        try
        {
            var other = Path.Combine(folder.FullName, "other.pdf");
            File.WriteAllBytes(other, [.. Blank, (byte)'\n']);
            Assert.Throws<InvalidDataException>(() => FormMap.Load(MapFile, other));

            // So is a map with any change at all, but not one that only has other line endings.
            var map = Path.Combine(folder.FullName, "map.json");
            var text = File.ReadAllText(MapFile).Replace("\r", "");
            File.WriteAllText(map, text.Replace("\n", "\r\n"));
            Assert.Equal(Map.Fields.Count, FormMap.Load(map, BlankFile).Fields.Count);
            foreach (var (from, to) in new[]
            {
                ("\"page\": 7", "\"page\": 9"), ("\"onForm\": 9", "\"onForm\": 10"), ("\"name.last\"]", "\"name.lost\"]"),
                ("[[100.5, 606.0, 229.0, 13]]", "null"), ("[31.0, 125.0,", "[31.0, 143.5,"), ("\"id\": \"phone\",", "\"id\": \"phone\", \"id\": \"phone\","),
            })
            {
                Assert.Contains(from, text);
                File.WriteAllText(map, text.Replace(from, to));
                Assert.Throws<InvalidDataException>(() => FormMap.Load(map, BlankFile));
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>The program trusts the one map it has the fingerprint of, so that map has to be right.</summary>
    [Fact]
    public void Check06_FormUnchanged_TheMapHasNoMistakesOfItsOwn()
    {
        Assert.Equal(Map.Items.Count, Map.Items.Select(item => item.Id).Distinct().Count());
        Assert.Equal(["income-status.name", "employment.name"], Map.Items.Where(item => item.FilledFrom is not null).Select(item => item.Id));
        foreach (var item in Map.Items)
        {
            Assert.InRange(item.Page, 1, 7);
            Assert.Contains(item.Kind, new[] { "text", "check", "circle" });
            Assert.Equal(item.Kind == "text", item.Places is not null);
            Assert.Equal(item.Kind != "text", item.Choices is not null);
            Assert.Contains(item.Format, new[] { null, "date", "phone", "number", "money", "date-text" });
            Assert.All(item.FilledFrom ?? [], id => Assert.Contains(Map.Fields, field => field.Id == id && field.MaxRows == 3));

            var rows = item.Block is null ? 1 : Map.Blocks[item.Block].OnForm;
            if (item.Places is { } places)
            {
                Assert.Equal(rows, places.Length);
                // Only the applicant has no line for a repeated name.
                Assert.All(places.Select((lines, row) => (lines, row)), place => Assert.Equal(item.FilledFrom is not null && place.row == 0, place.lines is null));
                if (item.Format is "date" or "phone") Assert.All(places, parts => Assert.Equal(3, parts!.Length));
            }
            // Room for two lines goes up from the one line it stands in for.
            if (item.TwoLines is { } rooms)
            {
                // Not after a printed dollar sign, which would stand beside the second line and change what the answer says.
                Assert.Contains(item.Format, new[] { null, "date-text" });
                Assert.Equal(rows, rooms.Length);
                Assert.All(rooms.Zip(item.Places!).Where(row => row.First is not null), row =>
                {
                    var (room, line) = (FormMap.Area(row.First!), FormMap.Area(Assert.Single(row.Second!)));
                    Assert.True(room.Contains(line) && (room.X, room.Right, room.Bottom) == (line.X, line.Right, line.Bottom), item.Id);
                    Assert.InRange(room.Height, 15.5, 18);
                });
            }
            foreach (var (choice, areas) in item.Choices ?? [])
            {
                Assert.Equal(rows, areas.Length);
                Assert.All(areas.Select((area, row) => (area, row)), place => Assert.Equal(
                    item.Id == "person.relationship" && (choice == "Yourself") != (place.row == 0), place.area is null));
            }
        }

        // No two places on a page overlap, so no answer can land on another.
        foreach (var page in Map.Items.GroupBy(item => item.Page))
        {
            var areas = page.SelectMany(item => (item.Places ?? []).SelectMany((lines, row) => item.TwoLines?[row] is { } room ? [room] : lines ?? []).Concat((item.Choices ?? []).Values.SelectMany(all => all).OfType<double[]>())
                .Select(area => (item.Id, Area: FormMap.Area(area)))).ToList();
            Assert.All(areas, one => Assert.True(new XRect(0, 0, 612, 792).Contains(one.Area), one.Id));
            for (var i = 0; i < areas.Count; i++)
                for (var j = i + 1; j < areas.Count; j++)
                {
                    var both = XRect.Intersect(areas[i].Area, areas[j].Area);
                    // The words to circle are so close together that their rings' edges share a little of the gap.
                    var room = page.Key == 2 && areas[i].Id == "person.income" && areas[j].Id == "person.income" ? 1 : 0.1;
                    Assert.True(both.IsEmpty || both.Width < room || both.Height < room, $"page {page.Key}: {areas[i]} is on {areas[j]}");
                }
        }
    }

    [Fact]
    public void Check06_FormUnchanged_EachAnswerIsUnderItsOwnHeading()
    {
        var items = Map.Items.ToDictionary(item => item.Id);
        Assert.Equal(items.Keys.Where(id => id != "sex").Order(), PrintedOrder.Items.SelectMany(page => page.Rows).SelectMany(row => row.Split(' ')).Order());

        XRect? At(FormMap.Item item, int place) => (item.Choices is { } choices
            ? choices.Values.Select(places => places[Math.Min(place, places.Length - 1)]).FirstOrDefault(area => area is not null)
            : item.Places![Math.Min(place, item.Places.Length - 1)]?[0]) is { } area ? FormMap.Area(area) : null;

        for (var place = 0; place < 26; place++)
        {
            foreach (var (page, rows) in PrintedOrder.Items)
            {
                var above = 0.0;
                foreach (var row in rows)
                {
                    var areas = row.Split(' ').Select(id => At(items[id], place)).OfType<XRect>().ToList();
                    if (areas.Count == 0) continue; // the applicant has no name line on pages 3 and 4
                    Assert.True(areas.Zip(areas.Skip(1)).All(pair => pair.First.X < pair.Second.X), $"page {page}, place {place}: not in order: {row}");
                    // A tall group of choices only has to begin below the row above it.
                    Assert.True(areas.Min(area => area.Bottom) > above, $"page {page}, place {place}: too high up: {row}");
                    above = areas.Max(area => area.Bottom);
                    Assert.True(above - areas.Min(area => area.Bottom) < 14, $"page {page}, place {place}: not beside each other: {row}");
                }
            }
        }

        // Rows go down the page, and the three adults either down or across it.
        foreach (var item in Map.Items.Where(item => item.Block is not null))
        {
            var count = item.Places?.Length ?? item.Choices!.Values.First().Length;
            var areas = Enumerable.Range(0, count).Select(place => At(item, place)).OfType<XRect>().ToList();
            Assert.All(areas.Zip(areas.Skip(1)), pair => Assert.True(
                pair.Second.Y > pair.First.Y + 10 && Math.Abs(pair.Second.X - pair.First.X) < 5 || pair.Second.X > pair.First.X + 60, $"{item.Id}: {pair}"));
        }

        foreach (var item in Map.Items.Where(item => item.Choices is not null))
        {
            var listed = PrintedOrder.Choices.GetValueOrDefault(item.Id);
            var columns = listed?.Split("||").Select(column => column.Split('|')).ToArray() ?? [["Yes"], ["No"]];
            Assert.Equal(columns.SelectMany(column => column).Order(), item.Choices!.Keys.Order());
            for (var place = 0; place < item.Choices.Values.First().Length; place++)
            {
                XRect? Area(string choice) => item.Choices[choice][place] is { } area ? FormMap.Area(area) : null;
                var areas = columns.Select(column => column.Select(Area).OfType<XRect>().ToList()).ToList();
                Assert.All(areas, column => Assert.All(column.Zip(column.Skip(1)), pair => Assert.True(pair.First.Y + 8 < pair.Second.Y, $"{item.Id}, place {place}")));
                Assert.All(areas.Zip(areas.Skip(1)), pair => Assert.True(
                    pair.First[0].X + 20 < pair.Second[0].X && Math.Abs(pair.First[0].Y - pair.Second[0].Y) < 5, $"{item.Id}, place {place}"));
            }
        }
    }

    [Fact]
    public void Check06_FormUnchanged_PracticeIsMarkedOnEveryPage()
    {
        var household = Household.Of(adults: 4, people: 8);
        var (practice, real) = (FormFiller.Fill(Map, household, practice: true), FormFiller.Fill(Map, household, practice: false));
        var words = PrintedWords(practice.Pdf);
        Assert.Equal(12 + practice.ExtraPages.Count, words.Count);
        Assert.All(words, page => Assert.Equal(2, Regex.Count(page, "PRACTICE")));
        Assert.All(PrintedWords(real.Pdf), page => Assert.DoesNotContain("PRACTICE", page));
    }

    // ---- Check 7: sensitive items stay blank

    [Fact]
    public async Task Check07_SensitiveItemsBlank()
    {
        var filled = FormFiller.Fill(Map, Household.Everything(Map, "Words"), practice: false);
        var (blanks, pictures) = (await FormCheck.Look(Blank), await FormCheck.Look(filled.Pdf));
        for (var i = 0; i < pictures.Count; i++)
        {
            var page = i < 12 ? i + 1 : filled.ExtraPages[i - 12].CopyOf;
            foreach (var item in LeftBlank.Items.Where(item => item.Page == page))
            {
                foreach (var area in item.Areas)
                    Assert.False(FormCheck.NewInk(blanks[page - 1], pictures[i], area).Any(), $"page {i + 1}: {item.Name} is not blank");
            }
        }

        var all = Map.Items.SelectMany(item => (item.Choices?.Keys ?? Enumerable.Empty<string>()).Append(item.Id).Append(item.Label));
        Assert.DoesNotContain(all, text => Regex.IsMatch(text,
            @"(?i)sick|maternity|citizen|immigra|serial|fraud|convict|signature|\bSSN\b|security (#|number)|case number|application (date|time)|refused|terminated"));
        Assert.Equal(["check"], Map.Fields.Where(field => field.Id.StartsWith("other-insurance")).Select(field => field.Kind));
    }

    [Theory]
    [InlineData("employment-status", "Sick Leave")]
    [InlineData("employment-status", "Maternity Leave")]
    [InlineData("citizenship", "Yes")]
    public void Check07_SensitiveItemsBlank_AChoiceLeftOutIsRefused(string item, string choice)
    {
        var answers = new AnswerSet();
        answers.Choose(item, choice);
        Assert.DoesNotContain(choice, Assert.Throws<ArgumentException>(() => FormFiller.Fill(Map, answers, practice: true)).Message);
    }

    /// <summary>
    /// Finds every box and every ruled line in a picture of the blank form, without using the map, and asks that each be
    /// in the map, on the written list of items left blank, or on the list of lines that are not for writing.
    /// </summary>
    [Fact]
    public async Task Check07_SensitiveItemsBlank_EveryFieldIsMappedOrListed()
    {
        var blanks = await FormCheck.Look(Blank);
        var problems = new List<string>();
        var boxesSeen = 0;
        for (var page = 1; page <= 7; page++)
        {
            var mapped = Map.Items.Where(item => item.Page == page).ToList();
            var boxes = mapped.Where(item => item.Kind == "check").SelectMany(item => item.Choices!.Values).SelectMany(places => places)
                .OfType<double[]>().Select(FormMap.Area).ToList();
            // On page 1 the parts of a date or phone number sit beside printed slashes, a little above the line under them.
            var writing = (from item in mapped
                           from lines in item.Places ?? []
                           from place in lines ?? []
                           select (Area: FormMap.Area(place), Above: page == 1 && item.Format is "date" or "phone" ? 12 : 5)).ToList();
            var blank = LeftBlank.Items.Where(item => item.Page == page).SelectMany(item => item.Areas).ToList();

            foreach (var both in boxes.Concat(writing.Select(place => place.Area)).Where(place => blank.Any(place.IntersectsWith)))
                problems.Add($"page {page}: mapped and listed as blank at {both}");

            var printed = FormReader.Boxes(blanks[page - 1]);
            boxesSeen += printed.Count;
            foreach (var box in printed)
            {
                var found = boxes.Count(place => Near(place, box)) + blank.Count(area => area.Contains(box));
                if (found != 1) problems.Add($"page {page}: the box at {box} is accounted for {found} times");
            }
            problems.AddRange(boxes.Where(place => !printed.Any(box => Near(place, box))).Select(place => $"page {page}: no box is printed at {place}"));

            foreach (var line in FormReader.Lines(blanks[page - 1]))
            {
                var covered = writing.Where(place => line.Y > place.Area.Bottom - 0.5 && line.Y < place.Area.Bottom + place.Above).Select(place => (place.Area.X, place.Area.Right))
                    .Concat(blank.Where(area => line.Y >= area.Y && line.Y <= area.Bottom + 3).Select(area => (area.X, area.Right)))
                    .Concat(LeftBlank.NotForWriting.Where(other => other.Page == page && Math.Abs(other.Y - line.Y) < 1.5).Select(other => (other.From, other.To)));
                var at = line.X;
                foreach (var (from, to) in covered.Where(part => part.Item1 < line.Right && part.Item2 > line.X).OrderBy(part => part.Item1))
                {
                    if (from - at > 9) problems.Add($"page {page}: nothing for the line at height {line.Y} from {at} to {from}");
                    at = Math.Max(at, to);
                }
                if (line.Right - at > 9) problems.Add($"page {page}: nothing for the line at height {line.Y} from {at} to {line.Right}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.Equal(252, boxesSeen); // counted by hand: 38, 31, 79, 12, 8, 8 and 76 on pages 1 to 7

        static bool Near(XRect one, XRect other) => Math.Abs(one.X - other.X) < 1.5 && Math.Abs(one.Y - other.Y) < 1.5;
    }

    // ---- Check 10: the check for private text knows a phone or date box by its id

    /// <summary>
    /// A box whose id has "phone", "date" or "birthdate" in it accepts only a phone number or only a date.
    /// No other id may have such a word, not even inside a longer one.
    /// </summary>
    [Fact]
    public void Check10_IdsNamePhoneAndDateBoxes()
    {
        string[] phones = ["phone", "landlord.phone"];
        string[] dates =
        [
            "birthdate", "person.birthdate", "employment-status.laid-off-date", "rent.move-in-date", "recent-job.start-date",
            "second-job.start-date", "payment.date", .. Map.Fields.Select(field => field.Id).Where(id => id.StartsWith("aid.") && id.Split('.').Length == 3 && !id.EndsWith(".amount")),
        ];
        // These ask for a date or phone number too, but people may well answer in words, so they take ordinary text.
        string[] mayBeWords =
        [
            "relative.contact",                             // "none", "same as above"
            "recent-job.ended", "second-job.ended",         // "still working there"
            "military.enlisted", "military.discharged",     // "none", "still serving"
            "debt.purchased", "debt.last-paid",             // "monthly", "never"
        ];
        // This one asks for an amount: the telephone bill.
        const string bill = "owed.landline";

        string[] Having(string words) => [.. Map.Fields.Where(field => Regex.IsMatch(field.Id, words, RegexOptions.IgnoreCase)).Select(field => field.Id).Order()];
        Assert.Equal(phones.Order(), Having(@"(^|[.-])phone($|[.-])"));
        Assert.Equal(phones.Order(), Having("phone|tel|cell|mobile|fax"));
        Assert.Equal(dates.Order(), Having(@"(^|[.-])(date|dob|birthdate)($|[.-])"));
        Assert.Equal(dates.Order(), Having("date|dob|birthday"));
        Assert.All(Map.Fields.Where(field => phones.Contains(field.Id) || dates.Contains(field.Id)), field => Assert.Equal("text", field.Kind));

        // A new box that asks for either has to be put on one of these lists.
        Assert.Equal(phones.Concat(dates).Concat(mayBeWords).Append(bill).Order(),
            Map.Fields.Where(field => field.Kind == "text" && (field.Format is "date" or "phone" || Regex.IsMatch(field.Label, "(?i)phone|date"))).Select(field => field.Id).Order());
    }

    // ---- Check 8: nothing is cut off

    /// <summary>The household in the requirements: 9 people (5 adults), 4 vehicles, 12 debts, 30 payments and one very long answer.</summary>
    [Fact]
    public void Check08_NothingCutOff()
    {
        const string tooLong = "endless";
        var household = Household.Of(adults: 5, people: 9, vehicles: 4, relatives: 7, debts: 12, payments: 30);
        household.Write("request", string.Join(' ', Enumerable.Repeat(tooLong, 200)));
        var filled = FormFiller.Fill(Map, household, practice: true);

        Assert.Equal([new NotPrinted("request", 0, "Specifically, what are you asking for help with today?", 6, Reason.TooLong)], filled.NotPrinted);
        Assert.Equal(
        [
            "Page 1 again, for adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
            "Page 2 again, for household members 8 to 9",
            "Page 3 again, for vehicle 4; adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
            "Page 4 again, for adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
            "Page 5 again, for relative 7; debts 10 to 12",
            "Page 6 again, for payments 27 to 30",
            "Page 7 again, for adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
            "Page 8 again, blank, to be signed by adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
            "Page 9 again, blank, to be signed by adults 4 to 5 (Example McTest-4, Madeup McTest-5)",
        ], filled.ExtraPages.Select(extra => extra.Purpose));

        var pages = PrintedWords(filled.Pdf);
        Assert.DoesNotContain(pages, page => page.Contains(tooLong));
        foreach (var (id, row) in household.Given.Where(given => given.FieldId != "request"))
        {
            var item = Map.Items.Single(item => item.Id == id);
            if (item.Kind != "text") continue;
            var copy = item.Block is null ? 0 : Map.Blocks[item.Block].Find(row).Copy;
            var page = copy == 0 ? item.Page : filled.ExtraPages.First(extra => extra.CopyOf == item.Page).PdfPage + copy - 1;
            foreach (var word in Regex.Split(household[id, row][0], item.Format is null or "date-text" ? @"\s+" : @"[^\w,.]+").Where(word => word.Length > 0))
                Assert.True(pages[page - 1].Split(' ').Contains(word), $"{id}, row {row}: a word is missing on page {page}");
        }
        Assert.Contains("Example McTest-4", pages[filled.ExtraPages.Single(extra => extra.CopyOf == 4).PdfPage - 1]);
    }

    [Theory]
    [InlineData("name.last", "Wolfeschlegelsteinhausenbergerdorff-Featherstonehaugh", Reason.TooLong)]
    [InlineData("name.last", "Van Der Imaginary Featherstonehaugh", null)]
    [InlineData("name.last", "Nuñez-Ångström Øster", null)]
    [InlineData("name.last", "Łukasiewicz-Żółć", null)]
    [InlineData("name.last", "Nguyễn Thị Hằng", null)]
    [InlineData("name.last", "Nguye\u0302\u0303n", null)] // the same letter typed as a letter and two accents
    [InlineData("name.last", "Иванова Παπαδοπούλου", null)]
    [InlineData("name.last", "山田", Reason.LetterNotAvailable)]
    [InlineData("name.last", "Test \u05DB\u05D4\u05DF", Reason.LetterNotAvailable)]
    [InlineData("name.last", "\u0645\u062D\u0645\u062F", Reason.LetterNotAvailable)]
    [InlineData("name.last", "x\u0323\u0302", Reason.LetterNotAvailable)]
    [InlineData("name.last", "Sample \U0001F600", Reason.LetterNotAvailable)]
    [InlineData("address.street", "Apartment 12, Building C, The Very Long Made-up Name Memorial Residences, 1200 North Imaginary Street", null)]
    [InlineData("address.street", "Apartment 12, Building C, The Very Long Made-up Name Memorial Residences, 1200 North Imaginary Street, behind the pretend garage, beside the painted shed", Reason.TooLong)]
    [InlineData("birthdate", "1985-05-04", null)]
    [InlineData("birthdate", "spring of 1985", Reason.WrongShape)]
    [InlineData("birthdate", "٠٤/٠٥/١٩٨٥", Reason.LetterNotAvailable)]
    [InlineData("phone", "7655550142", null)]
    [InlineData("phone", "765-555-0142 ext. 9", Reason.WrongShape)]
    [InlineData("address.years", "about 3", Reason.WrongShape)]
    public void Check08_NothingCutOff_AnAnswerPrintsWholeOrIsReported(string item, string answer, Reason? reason)
    {
        var answers = new AnswerSet();
        answers.Write(item, answer);
        var filled = FormFiller.Fill(Map, answers, practice: false);
        if (reason is null)
        {
            Assert.Empty(filled.NotPrinted);
            Assert.NotEmpty(filled.Marks);
        }
        else
        {
            Assert.Equal([(item, 0, 1, reason.Value)], filled.NotPrinted.Select(left => (left.FieldId, left.Row, left.PdfPage, left.Reason)));
            Assert.Empty(filled.Marks);
            Assert.All(AddedToPages(filled.Pdf), added => Assert.DoesNotMatch(@"T[jJ]", added)); // not even part of it was drawn
        }
    }

    [Fact]
    public void Check08_NothingCutOff_BrokenTextIsReported()
    {
        var answers = new AnswerSet();
        answers.Write("name.last", "Sample\uD83D"); // half of a two-part character
        answers.Write("name.first", "Tes\u0007ty");
        var filled = FormFiller.Fill(Map, answers, practice: false);
        Assert.Equal([Reason.LetterNotAvailable, Reason.LetterNotAvailable], filled.NotPrinted.Select(left => left.Reason));
    }

    /// <summary>The name over an adult's column on pages 3 and 4 comes from page 1, on copies as well.</summary>
    [Fact]
    public void Check08_NothingCutOff_AnAdultsNameThatDoesNotFitALaterPageIsReportedThere()
    {
        var answers = new AnswerSet();
        answers.Write("name.first", "Maximiliana-Josephine", 3);
        answers.Write("name.last", "Featherstonehaugh-Sample", 3);
        var filled = FormFiller.Fill(Map, answers, practice: false);
        var pageOf = filled.ExtraPages.ToDictionary(extra => extra.CopyOf, extra => extra.PdfPage);
        Assert.Equal([("income-status.name", 3, pageOf[3]), ("employment.name", 3, pageOf[4])],
            filled.NotPrinted.Select(left => (left.FieldId, left.Row, left.PdfPage)));
    }

    [Fact]
    public void Check08_NothingCutOff_RoomOnOneCopy()
    {
        var rooms = Map.Fields.Where(field => field.MaxRows is not null).GroupBy(field => field.Id.Split('.')[0]).ToDictionary(group => group.Key, group => group.First().MaxRows);
        Assert.Equal((3, 7, 3, 6, 9, 26), (rooms["name"], rooms["person"], rooms["vehicle"], rooms["relative"], rooms["debt"], rooms["payment"]));
    }

    // ---- Nothing about a person where it does not belong

    [Fact]
    public void Check06_FormUnchanged_TitleAndDetailsNameNobody()
    {
        var filled = FormFiller.Fill(Map, Household.Of(2, 3), practice: false);
        using var document = PdfReader.Open(new MemoryStream(filled.Pdf), PdfDocumentOpenMode.Import);
        Assert.Equal(Helper.PdfTitle, document.Info.Title);
        Assert.All(document.Info.Elements.Values, value => Assert.DoesNotContain("McTest", $"{value}"));
        if (document.Internals.Catalog.Elements.GetDictionary("/Metadata") is { } details)
            Assert.DoesNotContain("McTest", Encoding.UTF8.GetString(details.Stream.UnfilteredValue));
        Assert.Empty(document.Internals.Catalog.Elements.GetDictionary("/Outlines")?.Elements.Keys ?? []);
    }

    [Theory]
    [InlineData("name.last", 0, true)]
    [InlineData("no-such-item", 0, false)]
    [InlineData("phone", 1, false)]
    [InlineData("sex", 0, false)]
    public void Check08_NothingCutOff_AMistakeInTheProgramIsRefusedWithoutRepeatingTheAnswer(string item, int row, bool twoAnswers)
    {
        var answers = new AnswerSet();
        if (twoAnswers) answers.Choose(item, ["Secretname", "Othername"], row);
        else answers.Write(item, "Secretname", row);
        var error = Assert.Throws<ArgumentException>(() => FormFiller.Fill(Map, answers, practice: false));
        Assert.DoesNotContain("Secretname", $"{error} {answers}");
    }

    /// <summary>Writes made-up filled forms for people to look at. Runs only on request, like T2's trial PDF.</summary>
    [Fact(Explicit = true)]
    public void WriteSampleForms()
    {
        var folder = Environment.GetEnvironmentVariable("SAMPLE_FOLDER") ?? throw new InvalidOperationException("Set SAMPLE_FOLDER to a folder.");
        void Save(string name, AnswerSet answers) => File.WriteAllBytes(Path.Combine(folder, name), FormFiller.Fill(Map, answers, practice: true).Pdf);
        Save("one-adult.pdf", Household.Of(adults: 1, people: 1));
        Save("nine-people-five-adults.pdf", Household.Of(adults: 5, people: 9, vehicles: 4, relatives: 7, debts: 12, payments: 30));
        Save("every-item.pdf", Household.Everything(Map, "Wg"));

        var names = Household.Of(adults: 3, people: 3);
        string[] last = ["Nu\u00F1ez-\u00C5ngstr\u00F6m \u00D8ster", "Rodr\u00EDguez-Villanueva", "Nguy\u1EC5n Th\u1ECB H\u1EB1ng"];
        string[] first = ["\u0418\u0432\u0430\u043D", "Guadalupe", "Fran\u00E7ois-J\u00F3zef Maximiliana Alexandrina"];
        for (var i = 0; i < 3; i++)
        {
            names.Write("name.last", last[i], i);
            names.Write("name.first", first[i], i);
            names.Write("person.name", $"{first[i]} {last[i]}", i);
        }
        Save("long-and-accented-names.pdf", names);
    }

    /// <summary>Everything the filler added to each page, as drawing instructions.</summary>
    static List<string> AddedToPages(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return [.. Enumerable.Range(0, document.PageCount).Select(i => FormReader.Added(document.Pages[i]))];
    }

    /// <summary>The words the filler drew on each page, read back from the finished PDF through its own list of letters.</summary>
    static List<string> PrintedWords(byte[] pdf) => [.. AddedToPages(pdf).Select(FormReader.Words)];
}
