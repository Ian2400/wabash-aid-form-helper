using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using AidFormHelper.Fonts;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace AidFormHelper.Tests;

/// <summary>
/// The trial that shows PDFsharp can write on the real TA-1 without changing it. Every page is checked twice:
/// the state's drawing instructions are still there byte for byte, and Windows' own PDF viewer shows the same page.
/// </summary>
public class FormProofTests
{
    const int PagesInForm = 12;
    const double PixelsPerPoint = 2;

    // Drawing on a page makes Windows round a few edge dots by 1 shade in 255. Two shades cannot be seen.
    const int Noise = 2;

    // Places are in points (1/72 inch) from the top left corner of the page.
    static readonly XRect TopNote = new(230, 14, 150, 14);
    static readonly XRect Name = new(38, 137, 146, 14.5);          // page 2, first person, above "Print"
    static readonly XRect YourselfBox = new(199, 136.5, 8.5, 8.5); // page 2, the box beside "Yourself"
    static readonly XRect Wages = new(456, 130.5, 46, 15.5);         // page 2, around "Wages"

    static readonly byte[] Blank = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "form", "ta1-blank.pdf"));

    [Fact]
    public void Check06_Trial_TheBlankFormIsThePostedOne() => Assert.Equal(
        "43A01C1A766DFE56E3E8E65F6CCDBE25AFEAE4E2168D2F3359886EE641ABBC88", Convert.ToHexString(SHA256.HashData(Blank)));

    [Fact]
    public async Task Check06_Trial_EveryPageAndEveryCopyIsUnchanged()
    {
        var filled = Fill(copies: Enumerable.Range(1, PagesInForm));
        Assert.Equal(PagesInForm * 3, PageCount(filled));
        Assert.Empty(await Changes(filled, Enumerable.Range(1, PagesInForm)));
    }

    [Fact]
    public async Task Check06_Trial_Page2MarksAreInTheRightPlaces()
    {
        var blank = (await Look(Blank))[1];
        var filled = (await Look(Fill(copies: [])))[1];

        foreach (var place in new[] { Name, YourselfBox, Wages })
            Assert.True(NewInk(blank, filled, place).Any(), $"Nothing was drawn at {place}.");

        // The name sits above its line and the circle goes around the word, so neither covers the form's own ink.
        Assert.DoesNotContain(NewInk(blank, filled, Name).Concat(NewInk(blank, filled, Wages)), pixel => blank.IsInk(pixel));
        var insideCircle = new XRect(Wages.X + 12, Wages.Y + 5, Wages.Width - 24, Wages.Height - 10);
        Assert.Contains(blank.PixelsIn(insideCircle), blank.IsInk);
        Assert.Empty(NewInk(blank, filled, insideCircle));
    }

    [Fact]
    public async Task Check06_Trial_AnAlteredPageIsCaught()
    {
        // White over the printed word "Wages", inside an answer space, where a mark is otherwise allowed.
        var covered = Fill([], (page, pen) =>
        {
            if (page == 2) pen.DrawRectangle(XBrushes.White, Wages);
        });
        Assert.Contains("page 2: looks different", await Changes(covered, []));

        // One small line outside the answer spaces.
        var extraLine = Fill([], (page, pen) =>
        {
            if (page == 7) pen.DrawLine(XPens.Black, 300, 400, 306, 400);
        });
        Assert.Equal(["page 7: looks different"], await Changes(extraLine, []));

        // One changed byte in the state's own drawing instructions.
        using var document = PdfReader.Open(new MemoryStream(Fill([])), PdfDocumentOpenMode.Modify);
        var piece = document.Pages[4].Contents.Elements.GetDictionary(0)!.Stream;
        var instructions = piece.UnfilteredValue.ToArray();
        instructions[^20] ^= 1;
        document.Pages[4].Contents.Elements.GetDictionary(0)!.Elements.Remove("/Filter");
        piece.Value = instructions;
        Assert.Contains("page 5: original instructions are missing", await Changes(Save(document), []));
    }

    [Fact]
    public async Task Check06_Trial_AnAnswerSpaceCoveredOverIsCaught()
    {
        foreach (var place in new[] { TopNote, Name, YourselfBox, Wages })
        {
            var covered = Fill([], (page, pen) =>
            {
                if (page == 2) pen.DrawRectangle(XBrushes.Black, place);
            });
            Assert.Contains("page 2: an answer space is covered over", await Changes(covered, []));
        }
    }

    /// <summary>The allowance is 2 shades in 255: a patch 2 shades off white passes and one 3 off does not.</summary>
    [Theory]
    [InlineData(253, false)]
    [InlineData(252, true)]
    public async Task Check06_Trial_AFaintMarkOutsideTheAnswerSpacesIsCaughtPastTwoShades(int grey, bool caught)
    {
        var faint = Fill([], (page, pen) =>
        {
            if (page == 7) pen.DrawRectangle(new XSolidBrush(XColor.FromArgb(grey, grey, grey)), 8, 8, 20, 10);
        });
        Assert.Equal(caught ? ["page 7: looks different"] : [], await Changes(faint, []));
    }

    /// <summary>
    /// Writes the pages for the paper trial: the 12 pages, then page 2 copied blank, then page 2 copied after filling.
    /// Runs only on request; README.md has the command.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task WriteTheTrialPdf()
    {
        var file = Environment.GetEnvironmentVariable("TRIAL_PDF") ?? throw new InvalidOperationException("Set TRIAL_PDF to a file name.");
        var filled = Fill(copies: [2]);
        Assert.Empty(await Changes(filled, [2]));
        await File.WriteAllBytesAsync(file, filled, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Draws on all 12 pages. After them come the asked-for pages copied from the blank form and drawn on,
    /// then the same pages copied from the filled form and drawn on again.
    /// </summary>
    static byte[] Fill(IEnumerable<int> copies, Action<int, XGraphics>? alsoDraw = null)
    {
        using var form = PdfReader.Open(new MemoryStream(Blank), PdfDocumentOpenMode.Modify);
        form.Info.Title = "TA-1 trial with a made-up person";
        for (var page = 1; page <= PagesInForm; page++) Draw(form.Pages[page - 1], page, "drawn on", alsoDraw);
        var filled = Save(form);

        using var result = PdfReader.Open(new MemoryStream(filled), PdfDocumentOpenMode.Modify);
        foreach (var (source, note) in new[] { (Blank, "copied blank"), (filled, "copied again") })
        {
            using var from = PdfReader.Open(new MemoryStream(source), PdfDocumentOpenMode.Import);
            foreach (var page in copies) Draw(result.AddPage(from.Pages[page - 1]), page, note, alsoDraw);
        }
        return Save(result);
    }

    static void Draw(PdfPage target, int page, string note, Action<int, XGraphics>? alsoDraw)
    {
        using var pen = XGraphics.FromPdfPage(target, XGraphicsPdfPageOptions.Append);
        // Pages copied after filling already hold the first note, so theirs goes to the right of it.
        var noteAt = note == "copied again" ? TopNote.X + 76 : TopNote.X;
        pen.DrawString($"Trial p{page} {note}", HelperFont.Create(7), XBrushes.Black, noteAt, TopNote.Bottom - 4);
        if (page == 2)
        {
            pen.DrawString("Testy McSample", HelperFont.Create(10), XBrushes.Black, Name.X + 2, Name.Bottom - 4);
            var line = new XPen(XColors.Black, 1.2);
            pen.DrawLines(line, [
                new XPoint(YourselfBox.X + 2, YourselfBox.Y + 4.5),
                new XPoint(YourselfBox.X + 3.7, YourselfBox.Y + 6.4),
                new XPoint(YourselfBox.X + 6.5, YourselfBox.Y + 2)]);
            pen.DrawEllipse(new XPen(XColors.Black, 1), Wages.X + 1, Wages.Y + 1, Wages.Width - 2, Wages.Height - 2);
        }
        alsoDraw?.Invoke(page, pen);
    }

    static byte[] Save(PdfDocument document)
    {
        using var memory = new MemoryStream();
        document.Save(memory, closeStream: false);
        return memory.ToArray();
    }

    static int PageCount(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return document.PageCount;
    }

    /// <summary>Everything that differs from the blank form outside the answer spaces, or is hidden inside them.</summary>
    static async Task<List<string>> Changes(byte[] filledPdf, IEnumerable<int> copies)
    {
        var changes = new List<string>();
        using var blank = PdfReader.Open(new MemoryStream(Blank), PdfDocumentOpenMode.Import);
        using var filled = PdfReader.Open(new MemoryStream(filledPdf), PdfDocumentOpenMode.Import);
        var blankLooks = await Look(Blank);
        var filledLooks = await Look(filledPdf);

        int[] sources = [.. Enumerable.Range(1, PagesInForm), .. copies, .. copies];
        Assert.Equal(sources.Length, filled.PageCount);
        for (var i = 0; i < sources.Length; i++)
        {
            var (before, after) = (blank.Pages[sources[i] - 1], filled.Pages[i]);
            var original = Assert.Single(Pieces(before)); // a page in several pieces is the reported PDFsharp bug's trigger
            if (!Pieces(after).Any(piece => piece.AsSpan().IndexOf(original) >= 0))
                changes.Add($"page {i + 1}: original instructions are missing");
            if (before.MediaBox.ToString() != after.MediaBox.ToString() || before.Rotate != after.Rotate)
                changes.Add($"page {i + 1}: size or direction changed");

            XRect[] answerSpaces = sources[i] == 2 ? [TopNote, Name, YourselfBox, Wages] : [TopNote];
            if (LooksDifferent(blankLooks[sources[i] - 1], filledLooks[i], answerSpaces))
                changes.Add($"page {i + 1}: looks different");
            if (answerSpaces.Any(space => IsCoveredOver(blankLooks[sources[i] - 1], filledLooks[i], space)))
                changes.Add($"page {i + 1}: an answer space is covered over");
        }
        return changes;
    }

    static byte[][] Pieces(PdfPage page) =>
        [.. Enumerable.Range(0, page.Contents.Elements.Count).Select(i => page.Contents.Elements.GetDictionary(i)!.Stream.UnfilteredValue)];

    static bool LooksDifferent(Picture blank, Picture filled, XRect[] answerSpaces)
    {
        if (blank.Width != filled.Width || blank.Height != filled.Height) return true;
        var mayGetDarker = answerSpaces.SelectMany(blank.PixelsIn).ToHashSet();
        for (var i = 0; i < blank.Shades.Length; i++)
        {
            // An answer may add ink in its space. Nothing may remove ink anywhere.
            var lighter = filled.Shades[i] - blank.Shades[i];
            if (lighter > Noise || (lighter < -Noise && !mayGetDarker.Contains(i / 4))) return true;
        }
        return false;
    }

    /// <summary>
    /// Writing and marks leave most of a space's paper showing (the trial's own darken under a third of it).
    /// Something that darkens more than half is hiding what the state printed there. A smaller patch is not caught.
    /// </summary>
    static bool IsCoveredOver(Picture blank, Picture filled, XRect space)
    {
        var paper = blank.PixelsIn(space).Where(pixel => !blank.IsInk(pixel)).ToList();
        return paper.Count(pixel => filled.Shades[pixel * 4] < blank.Shades[pixel * 4] - Noise) > paper.Count / 2;
    }

    static IEnumerable<int> NewInk(Picture blank, Picture filled, XRect place) =>
        blank.PixelsIn(place).Where(pixel => filled.Shades[pixel * 4] < blank.Shades[pixel * 4] - 40);

    /// <summary>One page as Windows shows it, four bytes for each dot.</summary>
    sealed record Picture(int Width, int Height, byte[] Shades)
    {
        public bool IsInk(int pixel) => Shades[pixel * 4] < 128;

        public IEnumerable<int> PixelsIn(XRect place) =>
            from y in Enumerable.Range((int)(place.Y * PixelsPerPoint), (int)Math.Ceiling(place.Height * PixelsPerPoint))
            from x in Enumerable.Range((int)(place.X * PixelsPerPoint), (int)Math.Ceiling(place.Width * PixelsPerPoint))
            select y * Width + x;
    }

    static async Task<List<Picture>> Look(byte[] pdf)
    {
        using var file = new InMemoryRandomAccessStream();
        await file.WriteAsync(pdf.AsBuffer());
        var document = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(file);
        var pictures = new List<Picture>();
        for (var i = 0u; i < document.PageCount; i++)
        {
            using var page = document.GetPage(i);
            using var image = new InMemoryRandomAccessStream();
            // Windows measures pages in 1/96 inch and PDF in 1/72 inch.
            await page.RenderToStreamAsync(image, new() { DestinationWidth = (uint)Math.Round(page.Size.Width * 72 / 96 * PixelsPerPoint) });
            var decoder = await BitmapDecoder.CreateAsync(image);
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new(),
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            pictures.Add(new((int)decoder.PixelWidth, (int)decoder.PixelHeight, pixels.DetachPixelData()));
        }
        return pictures;
    }
}
