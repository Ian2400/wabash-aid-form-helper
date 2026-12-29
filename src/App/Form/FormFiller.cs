using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AidFormHelper.Form;

/// <summary>Draws answers on top of the state's unchanged blank form. It reads and writes no files and has no network access.</summary>
public static class FormFiller
{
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
        var layout = new Layout(map, answers);
        var marks = new List<Mark>();

        using var form = PdfReader.Open(map.OpenBlank(), PdfDocumentOpenMode.Modify);
        using var blank = PdfReader.Open(map.OpenBlank(), PdfDocumentOpenMode.Import);
        form.Info.Title = Helper.PdfTitle;
        foreach (var extra in layout.ExtraPages) CopyPage(form, blank, extra.CopyOf);

        for (var pdfPage = 1; pdfPage <= form.PageCount; pdfPage++)
        {
            using var pen = XGraphics.FromPdfPage(form.Pages[pdfPage - 1], XGraphicsPdfPageOptions.Append);
            foreach (var answer in layout.WrittenAnswers.Where(answer => answer.PdfPage == pdfPage))
            {
                foreach (var line in answer.Lines) pen.DrawString(line.Text, line.Font, XBrushes.Black, line.X, line.Baseline);
                marks.AddRange(answer.Areas.Select(area => new Mark(pdfPage, area, IsCircle: false, answer.Item.Id)));
            }
            foreach (var answer in layout.ChosenAnswers.Where(answer => answer.PdfPage == pdfPage)) marks.Add(DrawChoice(pen, answer));
            if (practice) marks.AddRange(DrawPractice(pen, pdfPage));
        }

        using var memory = new MemoryStream();
        form.Save(memory, closeStream: false);
        return new(memory.ToArray(), practice, layout, marks);
    }

    /// <summary>
    /// Everything that <see cref="Fill"/> would leave off, without making the form. It takes a few thousandths of a second,
    /// so it can run while a person types. The person chooses other words. The program never shortens anything.
    /// </summary>
    /// <exception cref="ArgumentException">As for <see cref="Fill"/>.</exception>
    public static IReadOnlyList<NotPrinted> WouldNotPrint(FormMap map, AnswerSet answers) => new Layout(map, answers).NotPrinted;

    /// <summary>
    /// The same for one answer, given the others so far. For a first or last name it includes the name lines on pages 3
    /// and 4, which repeat it. For a shared line it includes other adults' answers that this adult's answers push off the
    /// same group of lines, so look at each result's Row.
    /// </summary>
    public static IReadOnlyList<NotPrinted> WouldNotPrint(FormMap map, AnswerSet answers, string fieldId, int row = 0) =>
        [.. WouldNotPrint(map, answers).Where(left =>
            left.Row == row && (left.FieldId == fieldId || left.FilledFrom.Contains(fieldId))
            || left.LinesHeldByRow == row && map.Find(fieldId) is { Shared: true } && Layout.GroupOf(left.FieldId) == Layout.GroupOf(fieldId))];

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

    static Mark DrawChoice(XGraphics pen, Layout.Chosen answer)
    {
        if (answer.Item.Kind == "circle")
        {
            // A ring with straight sides, because the words are too close together for a rounder one.
            const double width = 0.8;
            var ring = answer.Area;
            ring.Inflate(-width / 2, -width / 2);
            pen.DrawRoundedRectangle(new XPen(XColors.Black, width), ring, new XSize(ring.Height, ring.Height));
            return new(answer.PdfPage, answer.Area, IsCircle: true, answer.Item.Id);
        }

        // The map has the printed box. The mark stays inside it, clear of its sides.
        var inside = answer.Area;
        inside.Inflate(-1.6, -1.6);
        pen.DrawLines(new XPen(XColors.Black, 1.2) { LineJoin = XLineJoin.Round },
        [
            new XPoint(inside.X + 0.9, inside.Y + inside.Height * 0.5),
            new XPoint(inside.X + inside.Width * 0.4, inside.Bottom - 1.2),
            new XPoint(inside.Right - 0.8, inside.Y + 0.9),
        ]);
        return new(answer.PdfPage, inside, IsCircle: false, answer.Item.Id);
    }

    static IEnumerable<Mark> DrawPractice(XGraphics pen, int pdfPage)
    {
        foreach (var (text, size, area) in PracticeMarks)
        {
            pen.DrawString(text, Fonts.HelperFont.Create(size), XBrushes.Black, area, XStringFormats.Center);
            yield return new(pdfPage, area, IsCircle: false, "practice");
        }
    }
}
