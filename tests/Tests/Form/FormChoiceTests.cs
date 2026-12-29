using System.Collections.Concurrent;
using AidFormHelper.Form;
using PdfSharp.Drawing;

namespace AidFormHelper.Tests.Form;

/// <summary>A wrong check mark on a form signed under oath looks as neat as a right one, so every single one is tried.</summary>
public class FormChoiceTests
{
    static readonly string FormFolder = Path.Combine(AppContext.BaseDirectory, "form");
    static readonly string BlankFile = Path.Combine(FormFolder, "ta1-blank.pdf");
    static readonly FormMap Map = FormMap.Load(Path.Combine(FormFolder, "ta1-field-map.json"), BlankFile);

    // Where each row goes, written out by hand: the form itself, then two extra copies. The first space on a page is the
    // applicant's, so on a copy it stays empty.
    static readonly (int Copy, int Place)[] AdultRows = [(0, 0), (0, 1), (0, 2), (1, 1), (1, 2), (2, 1), (2, 2)];
    static readonly (int Copy, int Place)[] PersonRows =
        [(0, 0), (0, 1), (0, 2), (0, 3), (0, 4), (0, 5), (0, 6), (1, 1), (1, 2), (1, 3), (1, 4), (1, 5), (1, 6), (2, 1), (2, 2), (2, 3), (2, 4), (2, 5), (2, 6)];

    static (int Copy, int Place)[] RowsOf(string? block) => block switch
    {
        null => [(0, 0)],
        "adult" => AdultRows,
        "person" => PersonRows,
        _ => throw new NotSupportedException(block),
    };

    /// <summary>
    /// Gives one answer on an otherwise empty form, for each choice, row and copy. Exactly that box or word must have ink,
    /// and no other box or word on any page. Places come from the map, which other tests compare with the printed form.
    /// </summary>
    [Fact]
    public async Task Check06_FormUnchanged_OneAnswerMarksOnlyItsOwnBox()
    {
        var blanks = await FormCheck.Look(File.ReadAllBytes(BlankFile));
        var tries = (from item in Map.Items
                     where item.Choices is not null
                     from choice in item.Choices!.Keys
                     from goes in RowsOf(item.Block).Select((to, row) => (Row: row, to.Copy, to.Place))
                     where item.Choices![choice][goes.Place] is not null
                     // The second copy is made the same way as the first, so there one choice for each row is enough.
                     where goes.Copy < 2 || choice == item.Choices!.Keys.First(one => item.Choices![one][goes.Place] is not null)
                     select (item, choice, goes.Row, goes.Copy, goes.Place)).ToList();
        // 252 printed boxes, less the 14 that stay blank, and 12 words for each of 7 people.
        Assert.Equal(252 - 14 + 12 * 7, tries.Count(one => one.Copy == 0));

        var wrong = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(tries, async (one, _) =>
        {
            var (item, choice, row, copy, place) = one;
            var answers = new AnswerSet();
            answers.Choose(item.Id, choice, row);
            var filled = FormFiller.Fill(Map, answers, practice: false);
            // A list's second copy can be the only extra page. An adult's comes after the first copy.
            var expected = copy == 0 ? item.Page : filled.ExtraPages.Where(extra => extra.CopyOf == item.Page).ElementAt(item.Block == "adult" ? copy - 1 : 0).PdfPage;

            using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(filled.Pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
            {
                var drawnOn = Enumerable.Range(1, pdf.PageCount).Where(page => FormReader.Draws(FormReader.Added(pdf.Pages[page - 1])));
                if (!drawnOn.SequenceEqual([expected])) wrong.Add($"{item.Id}, {choice}, row {row}: drew on pages {string.Join(' ', drawnOn)}");
            }

            var (before, after) = (blanks[item.Page - 1], await FormReader.LookAt(filled.Pdf, expected));
            var marked = (from other in Map.Items
                          where other.Page == item.Page && other.Choices is not null
                          from named in other.Choices!
                          from space in named.Value.Select((area, at) => (area, at))
                          where space.area is not null && Probes(other, FormMap.Area(space.area)).Any(probe => FormCheck.NewInk(before, after, probe).Any())
                          select (other.Id, named.Key, space.at)).ToList();
            if (!marked.SequenceEqual([(item.Id, choice, place)])) wrong.Add($"{item.Id}, {choice}, row {row}: marked {string.Join(' ', marked)}");
        });
        Assert.Empty(wrong);

        // Rings on neighboring words share the gap between them, so a ring is looked for at its left and right ends, halfway up.
        static XRect[] Probes(FormMap.Item item, XRect area) => item.Kind == "check" ? [area] :
        [
            new(area.X, area.Y + area.Height / 3, 2, area.Height / 3),
            new(area.Right - 2, area.Y + area.Height / 3, 2, area.Height / 3),
        ];
    }
}
