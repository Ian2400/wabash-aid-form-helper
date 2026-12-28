using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AidFormHelper.Form;

public enum Reason
{
    /// <summary>There is not enough room, even at 9 point.</summary>
    TooLong,

    /// <summary>It has a letter that the program's font cannot print properly.</summary>
    LetterNotAvailable,

    /// <summary>The form's print calls for a date, phone number or number in figures, and this is something else.</summary>
    WrongShape,
}

/// <summary>An answer that was left off the form, whole. It never holds the answer itself.</summary>
/// <param name="Row">Counts from 0, as in <see cref="AnswerSet"/>.</param>
/// <param name="PdfPage">The page of the filled form where the answer belongs, counting from 1.</param>
public sealed record NotPrinted(string FieldId, int Row, string Label, int PdfPage, Reason Reason);

/// <summary>A page added after the form's own 12.</summary>
/// <param name="PdfPage">Its place in the filled form, counting from 1.</param>
/// <param name="CopyOf">The page of the blank form it is a copy of.</param>
/// <param name="Purpose">What it is for, for the staff's list. It can hold adults' names, so it must not be logged.</param>
public sealed record ExtraPage(int PdfPage, int CopyOf, string Purpose)
{
    public override string ToString() => $"Page {PdfPage}, a copy of page {CopyOf}";
}

/// <summary>A filled TA-1 in memory. If NotPrinted is not empty, someone has to shorten those answers or write them by hand.</summary>
public sealed class FilledForm
{
    internal FilledForm(byte[] pdf, IReadOnlyList<ExtraPage> extraPages, IReadOnlyList<NotPrinted> notPrinted, IReadOnlyList<Mark> marks)
    {
        Pdf = pdf;
        ExtraPages = extraPages;
        NotPrinted = notPrinted;
        Marks = marks;
    }

    public byte[] Pdf { get; }

    public IReadOnlyList<ExtraPage> ExtraPages { get; }

    public IReadOnlyList<NotPrinted> NotPrinted { get; }

    /// <summary>Every space that was drawn in, so tests can check that nothing else changed.</summary>
    internal IReadOnlyList<Mark> Marks { get; }
}

/// <summary>A space on one page of the filled form that holds ink, and the item it belongs to.</summary>
sealed record Mark(int PdfPage, XRect Area, bool IsCircle, string FieldId);

/// <summary>Draws answers on top of the state's unchanged blank form. It reads and writes no files and has no network access.</summary>
public static class FormFiller
{
    const int PagesInForm = 12;

    /// <summary>The block whose rows are the adults. Each must sign, so pages with signatures are copied for them too.</summary>
    const string Adults = "adult";

    /// <summary>The block for lines that all the adults on one page share.</summary>
    const string AdultsTogether = "adult-page";

    static readonly int[] SignaturePages = [8, 9];

    /// <summary>Clear paper on all 12 pages, between the two lines of small print at the top, and at the very bottom.</summary>
    static readonly (string Text, double Size, XRect Area)[] PracticeMarks =
    [
        ("PRACTICE", 22, new(238, 15, 150, 20)),
        ("PRACTICE ONLY - NOT A REAL APPLICATION", 9, new(345, 766.5, 235, 11)),
    ];

    /// <exception cref="ArgumentException">The answers do not match the map, such as an unknown item or both yes and no.
    /// That is a mistake in the program, not in what a person typed. The message never repeats an answer.</exception>
    public static FilledForm Fill(FormMap map, AnswerSet answers, bool practice)
    {
        CheckAgainst(map, answers);
        var plan = new Plan(map, answers);
        var notPrinted = new List<NotPrinted>();
        var marks = new List<Mark>();

        using var form = PdfReader.Open(map.OpenBlank(), PdfDocumentOpenMode.Modify);
        using var blank = PdfReader.Open(map.OpenBlank(), PdfDocumentOpenMode.Import);
        form.Info.Title = Helper.PdfTitle;
        foreach (var extra in plan.ExtraPages) CopyPage(form, blank, extra.CopyOf);

        for (var pdfPage = 1; pdfPage <= form.PageCount; pdfPage++)
        {
            var (page, copy) = plan.PageAt(pdfPage);
            using var pen = XGraphics.FromPdfPage(form.Pages[pdfPage - 1], XGraphicsPdfPageOptions.Append);
            foreach (var item in map.Items.Where(item => item.Page == page))
            {
                foreach (var (row, place) in plan.RowsOn(item, copy))
                {
                    if (item.Kind == "text")
                    {
                        if (Write(pen, item, plan.TextFor(item, row), place, pdfPage, marks) is { } reason)
                            notPrinted.Add(new(item.Id, row, item.Label, pdfPage, reason));
                    }
                    else
                    {
                        foreach (var choice in answers[item.Id, row])
                            marks.Add(DrawChoice(pen, item, FormMap.Area(item.Choices![choice][place]!), pdfPage));
                    }
                }
            }
            if (practice) marks.AddRange(DrawPractice(pen, pdfPage));
        }

        using var memory = new MemoryStream();
        form.Save(memory, closeStream: false);
        return new(memory.ToArray(), plan.ExtraPages, notPrinted, marks);
    }

    static void CheckAgainst(FormMap map, AnswerSet answers)
    {
        var items = map.Items.Where(item => item.FilledFrom is null).ToDictionary(item => item.Id);
        foreach (var (id, row) in answers.Given)
        {
            if (!items.TryGetValue(id, out var item)) throw new ArgumentException("There is an answer for an item that is not in the form map.");
            if (item.Block is null && row > 0) throw new ArgumentException($"\"{id}\" is asked only once.");
            if (item.Kind == "text")
            {
                if (answers[id, row].Count > 1) throw new ArgumentException($"\"{id}\" takes written words, not choices.");
                continue;
            }
            var place = item.Block is null ? 0 : map.Blocks[item.Block].Find(row).Place;
            if (answers[id, row].Any(choice => item.Choices!.GetValueOrDefault(choice)?[place] is null))
                throw new ArgumentException($"\"{id}\" has an answer that is not one of its choices.");
            if (item.OneOnly && answers[id, row].Count > 1) throw new ArgumentException($"\"{id}\" can have only one choice.");
        }
    }

    /// <summary>
    /// Adds a copy of one of the blank form's pages. PDFsharp copies the page's layer along with it, but does not add
    /// that copy to the document's list of layers, so some programs might hide the page. This points the new page at
    /// the layer the first 12 pages already use.
    /// </summary>
    static void CopyPage(PdfDocument form, PdfDocument blank, int page)
    {
        var added = form.AddPage(blank.Pages[page - 1]);
        var listed = form.Pages[page - 1].Resources.Elements.GetDictionary("/Properties")!;
        var copied = added.Resources.Elements.GetDictionary("/Properties")!;
        foreach (var name in listed.Elements.Keys) copied.Elements[name] = listed.Elements[name];
    }

    /// <summary>Draws a written answer, or draws nothing and says why it cannot.</summary>
    static Reason? Write(XGraphics pen, FormMap.Item item, string answer, int place, int pdfPage, List<Mark> marks)
    {
        var text = Lettering.Tidy(answer);
        if (text is null || !Lettering.CanPrint(text)) return Reason.LetterNotAvailable;

        var areas = item.Places![place]!.Select(FormMap.Area).ToList();
        List<Line>? lines;
        if (item.Format is "date" or "phone" or "number")
        {
            var parts = item.Format switch
            {
                "date" => Lettering.DateParts(text),
                "phone" => Lettering.PhoneParts(text),
                _ => Lettering.IsNumber(text) ? [text] : null,
            };
            if (parts is null) return Reason.WrongShape;
            lines = Lettering.WriteParts(parts, areas);
        }
        else
        {
            // The form already prints the dollar sign in front of these.
            if (item.Format == "money") text = text.TrimStart('$', ' ');
            lines = Lettering.Write(text, areas, item.AtBottom);
        }
        if (lines is null) return Reason.TooLong;

        foreach (var line in lines) pen.DrawString(line.Text, line.Font, XBrushes.Black, line.X, line.Baseline);
        marks.AddRange(areas.Select(area => new Mark(pdfPage, area, IsCircle: false, item.Id)));
        return null;
    }

    static Mark DrawChoice(XGraphics pen, FormMap.Item item, XRect area, int pdfPage)
    {
        if (item.Kind == "circle")
        {
            // A ring with straight sides, because the words are too close together for a rounder one.
            const double width = 0.8;
            var ring = area;
            ring.Inflate(-width / 2, -width / 2);
            pen.DrawRoundedRectangle(new XPen(XColors.Black, width), ring, new XSize(ring.Height, ring.Height));
            return new(pdfPage, area, IsCircle: true, item.Id);
        }

        // The map has the printed box. The mark stays inside it, clear of its sides.
        var inside = area;
        inside.Inflate(-1.6, -1.6);
        pen.DrawLines(new XPen(XColors.Black, 1.2) { LineJoin = XLineJoin.Round },
        [
            new XPoint(inside.X + 0.9, inside.Y + inside.Height * 0.5),
            new XPoint(inside.X + inside.Width * 0.4, inside.Bottom - 1.2),
            new XPoint(inside.Right - 0.8, inside.Y + 0.9),
        ]);
        return new(pdfPage, inside, IsCircle: false, item.Id);
    }

    static IEnumerable<Mark> DrawPractice(XGraphics pen, int pdfPage)
    {
        foreach (var (text, size, area) in PracticeMarks)
        {
            pen.DrawString(text, Fonts.HelperFont.Create(size), XBrushes.Black, area, XStringFormats.Center);
            yield return new(pdfPage, area, IsCircle: false, "practice");
        }
    }

    /// <summary>Which rows go on which page, and which extra pages that takes.</summary>
    sealed class Plan
    {
        readonly FormMap map;
        readonly AnswerSet answers;
        readonly Dictionary<string, int> rows; // how many rows each block has, gaps included
        readonly List<(int Page, int Copy)> extras = [];

        public Plan(FormMap map, AnswerSet answers)
        {
            (this.map, this.answers) = (map, answers);
            var blockOf = map.Items.Where(item => item.Block is not null).ToDictionary(item => item.Id, item => item.Block!);
            rows = answers.Given.Where(given => blockOf.ContainsKey(given.FieldId))
                .GroupBy(given => blockOf[given.FieldId]).ToDictionary(block => block.Key, block => block.Max(given => given.Row) + 1);

            for (var page = 1; page <= PagesInForm; page++)
            {
                var copies = BlocksOn(page).Select(name => map.Blocks[name].CopiesFor(rows.GetValueOrDefault(name))).DefaultIfEmpty(0).Max();
                extras.AddRange(Enumerable.Range(1, copies).Select(copy => (page, copy)));
            }
            ExtraPages = [.. extras.Select((extra, i) => new ExtraPage(PagesInForm + 1 + i, extra.Page, Purpose(extra.Page, extra.Copy)))];
        }

        public IReadOnlyList<ExtraPage> ExtraPages { get; }

        public (int Page, int Copy) PageAt(int pdfPage) => pdfPage <= PagesInForm ? (pdfPage, 0) : extras[pdfPage - PagesInForm - 1];

        /// <summary>The rows with an answer that belong on this copy of the page, and the place of each.</summary>
        public IEnumerable<(int Row, int Place)> RowsOn(FormMap.Item item, int copy)
        {
            if (item.Block is null) return copy == 0 && TextFor(item, 0).Length > 0 ? [(0, 0)] : [];
            return from row in Enumerable.Range(0, rows.GetValueOrDefault(item.Block))
                   let found = map.Blocks[item.Block].Find(row)
                   where found.Copy == copy && TextFor(item, row).Length > 0
                   where item.Places is null || item.Places[found.Place] is not null
                   select (row, found.Place);
        }

        public string TextFor(FormMap.Item item, int row) =>
            string.Join(' ', (item.FilledFrom ?? [item.Id]).SelectMany(id => answers[id, row]));

        IEnumerable<string> BlocksOn(int page) => SignaturePages.Contains(page)
            ? [Adults]
            : map.Items.Where(item => item.Page == page && item.Block is not null).Select(item => item.Block!).Distinct();

        string Purpose(int page, int copy)
        {
            List<int> RowsHere(string name) =>
                [.. Enumerable.Range(0, rows.GetValueOrDefault(name)).Where(row => map.Blocks[name].Find(row).Copy == copy)];

            var parts = new List<string>();
            foreach (var name in BlocksOn(page))
            {
                var (block, here) = (map.Blocks[name], RowsHere(name));
                if (here.Count == 0 || (name == AdultsTogether && RowsHere(Adults).Count > 0)) continue;
                var part = here.Count == 1 ? $"{block.Called} {here[0] + 1}" : $"{block.Called}s {here[0] + 1} to {here[^1] + 1}";
                if (name == Adults) part += $" ({string.Join(", ", here.Select(NameOf))})";
                parts.Add(part);
            }
            return $"Page {page} again, {(SignaturePages.Contains(page) ? "blank, to be signed by" : "for")} {string.Join("; ", parts)}";
        }

        string NameOf(int adult)
        {
            var name = string.Join(' ', answers["name.first", adult].Concat(answers["name.last", adult]));
            return name.Length > 0 ? name : "no name given";
        }
    }
}
