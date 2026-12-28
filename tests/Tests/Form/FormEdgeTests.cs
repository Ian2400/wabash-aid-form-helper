using AidFormHelper.Form;

namespace AidFormHelper.Tests.Form;

/// <summary>Edges: spaces filled to their last letter, gaps between rows, and answers that could vanish.</summary>
public class FormEdgeTests
{
    static readonly string FormFolder = Path.Combine(AppContext.BaseDirectory, "form");
    static readonly string BlankFile = Path.Combine(FormFolder, "ta1-blank.pdf");
    static readonly byte[] Blank = File.ReadAllBytes(BlankFile);
    static readonly FormMap Map = FormMap.Load(Path.Combine(FormFolder, "ta1-field-map.json"), BlankFile);

    /// <summary>
    /// The longest run of one unit that each space accepts is found by halving, then printed. A measuring mistake of a
    /// few points would show here as ink outside the space or on the form's print.
    /// </summary>
    [Theory]
    [InlineData("W")]        // widest
    [InlineData("f")]        // narrow, and leans right
    [InlineData("j")]        // reaches left and down
    [InlineData("\u00C5| ")] // tallest, and wraps
    [InlineData("\u00E7 ")]  // lowest tail, and wraps
    public async Task Check06_FormUnchanged_SpacesFilledToTheLastLetter(string unit)
    {
        var spaces = (from field in Map.Fields
                      where field.Kind == "text" && field.Format is null or "money"
                      from row in Enumerable.Range(0, field.MaxRows ?? 1)
                      select (field.Id, row)).ToList();
        var fits = spaces.ToDictionary(space => space, _ => 0);
        var over = spaces.ToDictionary(space => space, _ => 2000);
        string Run(int times) => string.Concat(Enumerable.Repeat(unit, times)).Trim();
        FilledForm Fill(Dictionary<(string Id, int Row), int> lengths)
        {
            var answers = new AnswerSet();
            foreach (var ((id, row), length) in lengths) answers.Write(id, Run(length), row);
            return FormFiller.Fill(Map, answers, practice: true);
        }

        while (spaces.Any(space => over[space] - fits[space] > 1))
        {
            var tried = spaces.ToDictionary(space => space, space => (fits[space] + over[space]) / 2);
            var refused = Fill(tried).NotPrinted.Select(left => (left.FieldId, left.Row)).ToHashSet();
            foreach (var space in spaces)
                if (refused.Contains(space)) over[space] = tried[space];
                else fits[space] = tried[space];
        }

        Assert.All(spaces, space => Assert.True(fits[space] > 0, $"{space} holds nothing"));
        var filled = Fill(fits);
        var pages = Enumerable.Range(1, 12).Select(from => new FilledPage(from,
            [.. filled.Marks.Where(mark => mark.PdfPage == from).Select(mark => new AnswerSpace(mark.Area, mark.IsCircle))]));
        Assert.Empty(await FormCheck.Changes(Blank, filled.Pdf, [.. pages]));
    }

    /// <summary>One to nine adults: each adult's own name and amounts are on that adult's page and listed by number.</summary>
    [Fact]
    public void Check08_NothingCutOff_EachAdultsAnswersAreOnThatAdultsPage()
    {
        for (var adults = 1; adults <= 9; adults++)
        {
            var answers = new AnswerSet();
            for (var row = 0; row < adults; row++)
            {
                answers.Write("name.first", $"F{row}", row);
                answers.Write("name.last", $"L{row}", row);
                answers.Write("bank.name", $"Bank{row}", row);
                answers.Write("recent-job.employer", $"Job{row}", row);
                answers.Write("military.branch", $"Branch{row}", row);
            }
            var filled = FormFiller.Fill(Map, answers, practice: false);
            Assert.Empty(filled.NotPrinted);
            var words = Words(filled);

            for (var row = 0; row < adults; row++)
            {
                var copy = row < 3 ? 0 : 1 + (row - 3) / 2;
                foreach (var (page, word) in new[] { (1, $"L{row}"), (3, $"Bank{row}"), (4, $"Job{row}"), (4, $"Branch{row}") })
                {
                    var at = copy == 0 ? page : filled.ExtraPages.Where(extra => extra.CopyOf == page).ElementAt(copy - 1).PdfPage;
                    // A name is repeated over the adult's columns on pages 3 and 4; everything else appears once.
                    if (word[0] != 'L') Assert.Single(Enumerable.Range(0, words.Count), i => words[i].Contains(word));
                    Assert.Contains(word, words[at - 1]);
                }
            }
            foreach (var extra in filled.ExtraPages)
                Assert.All(Enumerable.Range(3, Math.Max(0, adults - 3)).Where(row => extra.Purpose.Contains($"L{row}")),
                    row => Assert.Contains($"F{row} L{row}", extra.Purpose));
        }
    }

    /// <summary>A lone dollar sign is dropped before printing, so it must be printed or reported, not lost.</summary>
    [Theory]
    [InlineData("$")]
    [InlineData("$ $")]
    public void Check08_NothingCutOff_AnAnswerOfOnlyDollarSignsIsNotLostSilently(string answer)
    {
        var answers = new AnswerSet();
        answers.Write("cash.amount", answer);
        var filled = FormFiller.Fill(Map, answers, practice: false);
        Assert.True(filled.NotPrinted.Count == 1 || Words(filled)[2].Any(word => word.Contains('$')), "neither printed nor reported");
    }

    /// <summary>Both yes and no checked on a signed form would make one of them false.</summary>
    [Fact]
    public void Check06_FormUnchanged_TwoAnswersToAYesOrNoQuestionAreRefused()
    {
        foreach (var field in Map.Fields.Where(field => field.OneOnly))
        {
            var answers = new AnswerSet();
            var row = field.Id == "person.relationship" ? 1 : 0; // the first row offers only "Yourself"
            var two = field.Id == "person.relationship" ? ["Child", "Spouse"] : field.Choices.Take(2).ToArray();
            answers.Choose(field.Id, two, row);
            Assert.Throws<ArgumentException>(() => FormFiller.Fill(Map, answers, practice: false));
        }
    }

    static List<string[]> Words(FilledForm filled)
    {
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(filled.Pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        return [.. Enumerable.Range(0, document.PageCount).Select(i => FormReader.Words(FormReader.Added(document.Pages[i])).Split(' '))];
    }
}
