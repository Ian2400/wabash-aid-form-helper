using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using AidFormHelper.Fonts;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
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

    // Places are in points (1/72 inch) from the top left corner of the page.
    static readonly XRect TopNote = new(230, 14, 150, 14);
    static readonly XRect Name = new(38, 137, 146, 14.5);          // page 2, first person, above "Print"
    static readonly XRect YourselfBox = new(199, 136.5, 8.5, 8.5); // page 2, the box beside "Yourself"
    static readonly XRect Wages = new(452, 130, 54, 16.5);           // page 2, around "Wages"

    static readonly AnswerSpace[] Page2Spaces = [new(TopNote), new(Name), new(YourselfBox), new(Wages, IsCircle: true)];

    static AnswerSpace[] SpacesOn(int page) => page == 2 ? Page2Spaces : [new(TopNote)];

    static Task<List<string>> Changes(byte[] filled, IEnumerable<int> copies) => FormCheck.Changes(Blank, filled,
        [.. Enumerable.Range(1, PagesInForm).Concat(copies).Concat(copies).Select(page => new FilledPage(page, SpacesOn(page)))]);

    static readonly byte[] Blank = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "form", "ta1-blank.pdf"));

    [Fact]
    public void Check06_Trial_TheBlankFormIsThePostedOne() => Assert.Equal(
        "43A01C1A766DFE56E3E8E65F6CCDBE25AFEAE4E2168D2F3359886EE641ABBC88", Convert.ToHexString(SHA256.HashData(Blank)));

    [Fact]
    public async Task Check06_Trial_EveryPageAndEveryCopyIsUnchanged()
    {
        var filled = Fill(copies: Enumerable.Range(1, PagesInForm));
        Assert.Empty(await Changes(filled, Enumerable.Range(1, PagesInForm)));
    }

    [Fact]
    public async Task Check06_Trial_Page2MarksAreInTheRightPlaces()
    {
        var blank = (await FormCheck.Look(Blank))[1];
        var filled = (await FormCheck.Look(Fill(copies: [])))[1];

        foreach (var space in Page2Spaces)
            Assert.True(FormCheck.NewInk(blank, filled, space.Area).Any(), $"Nothing was drawn at {space.Area}.");

        var insideCircle = new XRect(Wages.X + 12, Wages.Y + 5, Wages.Width - 24, Wages.Height - 10);
        Assert.Contains(blank.PixelsIn(insideCircle), blank.IsPrinted);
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

    [Theory]
    [InlineData("a line through the word", 454, 137.2, 50, 2)]
    [InlineData("a bar over the word", 462, 134, 34, 9)]
    [InlineData("a patch on one letter", 470, 136, 4, 4)]
    public async Task Check06_Trial_MarkingOverAWordInsideACircleIsCaught(string what, double x, double y, double width, double height)
    {
        var marked = Fill([], (page, pen) =>
        {
            if (page == 2) pen.DrawRectangle(XBrushes.Black, x, y, width, height);
        });
        var changes = await Changes(marked, []);
        Assert.True(changes.Contains("page 2: looks different"), what);
        Assert.True(changes.Contains("page 2: an answer touches the form's own print"), what);
    }

    /// <summary>In a space for writing, any ink on or against the form's own print is caught, however small or pale.</summary>
    [Theory]
    [InlineData(297, 137, 0, true)]    // on the first slash of "Date of Birth"
    [InlineData(297, 137, 225, true)]  // the same patch in pale grey
    [InlineData(314, 137, 0, false)]   // clear paper between the slashes
    public async Task Check06_Trial_APatchOnTheFormsPrintIsCaught(double x, double y, int grey, bool caught)
    {
        var birthDate = new AnswerSpace(new XRect(277, 134, 86, 13));
        var marked = Fill([], (page, pen) =>
        {
            if (page == 2) pen.DrawRectangle(new XSolidBrush(XColor.FromArgb(grey, grey, grey)), x, y, 8, 6);
        });
        var changes = await FormCheck.Changes(Blank, marked, [.. Enumerable.Range(1, PagesInForm)
            .Select(page => new FilledPage(page, page == 2 ? [.. Page2Spaces, birthDate] : SpacesOn(page)))]);
        Assert.Equal(caught, changes.Contains("page 2: an answer touches the form's own print"));
        if (!caught) Assert.Empty(changes);
    }

    /// <summary>Beside the form's print, not on it, in each ink color.</summary>
    [Theory]
    [InlineData(0, 0, 255)]
    [InlineData(255, 0, 0)]
    [InlineData(0, 0, 0)]
    public async Task Check06_Trial_InkRightAgainstTheFormsPrintIsCaught(int red, int green, int blue)
    {
        var birthDate = new AnswerSpace(new XRect(277, 134, 86, 13));
        var blank = (await FormCheck.Look(Blank))[1];
        // The leftmost dot of the slashes in "Date of Birth". The patch ends just before it.
        var edge = blank.PixelsIn(birthDate.Area).Where(blank.IsPrinted).MinBy(pixel => pixel % blank.Width);
        var (x, y) = (edge % blank.Width / 2.0, edge / blank.Width / 2.0);
        var marked = Fill([], (page, pen) =>
        {
            if (page == 2) pen.DrawRectangle(new XSolidBrush(XColor.FromArgb(red, green, blue)), x - 2, y, 2, 0.5);
        });
        var changes = await FormCheck.Changes(Blank, marked, [.. Enumerable.Range(1, PagesInForm)
            .Select(page => new FilledPage(page, page == 2 ? [.. Page2Spaces, birthDate] : SpacesOn(page)))]);
        Assert.Contains("page 2: an answer touches the form's own print", changes);
    }

    [Fact]
    public async Task Check06_Trial_ATurnedPageIsCaught()
    {
        using var form = PdfReader.Open(new MemoryStream(Blank), PdfDocumentOpenMode.Modify);
        form.Pages[2].Rotate = 180;
        Assert.Contains("page 3: size or direction changed", await Changes(Save(form), []));
    }

    [Fact]
    public async Task Check06_Trial_ACopiedPageWithAnUnlistedLayerIsCaught()
    {
        using var form = PdfReader.Open(new MemoryStream(Blank), PdfDocumentOpenMode.Modify);
        using var from = PdfReader.Open(new MemoryStream(Blank), PdfDocumentOpenMode.Import);
        form.AddPage(from.Pages[1]); // PDFsharp's own copy, without CopyPage
        var pages = Enumerable.Range(1, PagesInForm).Append(2).Select(page => new FilledPage(page, []));
        Assert.Equal(["page 13: uses a layer the document does not list"], await FormCheck.Changes(Blank, Save(form), [.. pages]));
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
        form.Info.Title = Helper.PdfTitle;
        for (var page = 1; page <= PagesInForm; page++) Draw(form.Pages[page - 1], page, "drawn on", alsoDraw);
        var filled = Save(form);

        using var result = PdfReader.Open(new MemoryStream(filled), PdfDocumentOpenMode.Modify);
        foreach (var (source, note) in new[] { (Blank, "copied blank"), (filled, "copied again") })
        {
            using var from = PdfReader.Open(new MemoryStream(source), PdfDocumentOpenMode.Import);
            foreach (var page in copies) Draw(CopyPage(result, from, page), page, note, alsoDraw);
        }
        return Save(result);
    }

    /// <summary>
    /// Adds a copy of one of the form's pages. PDFsharp copies the page's layer along with it, but does not add that
    /// copy to the document's list of layers, so some programs might hide the page or its words. This points the
    /// new page at the layer the first 12 pages already use.
    /// </summary>
    static PdfPage CopyPage(PdfDocument form, PdfDocument from, int page)
    {
        var added = form.AddPage(from.Pages[page - 1]);
        var first = form.Pages[page - 1].Resources.Elements.GetDictionary("/Properties")!;
        var copied = added.Resources.Elements.GetDictionary("/Properties")!;
        foreach (var name in first.Elements.Keys) copied.Elements[name] = first.Elements[name];
        return added;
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
                new XPoint(YourselfBox.X + 2, YourselfBox.Y + 3.8),
                new XPoint(YourselfBox.X + 3.3, YourselfBox.Y + 5.1),
                new XPoint(YourselfBox.X + 5.5, YourselfBox.Y + 2.2)]);
            pen.DrawEllipse(new XPen(XColors.Black, 0.8), Wages.X + 1, Wages.Y + 1, Wages.Width - 2, Wages.Height - 2);
        }
        alsoDraw?.Invoke(page, pen);
    }

    static byte[] Save(PdfDocument document)
    {
        using var memory = new MemoryStream();
        document.Save(memory, closeStream: false);
        return memory.ToArray();
    }

}

/// <summary>A place on a page where an answer may add ink. A circle may only draw its ring, never inside it.</summary>
public sealed record AnswerSpace(XRect Area, bool IsCircle = false);

/// <summary>One page of a filled form: which page of the blank form it came from, and where answers may be.</summary>
public sealed record FilledPage(int BlankPage, IReadOnlyList<AnswerSpace> Spaces);

/// <summary>Compares a filled form with the blank one. Works for any form, any pages and any answer spaces.</summary>
public static class FormCheck
{
    const double PixelsPerPoint = 2;

    // Drawing on a page makes Windows round a few edge dots by 1 shade in 255. Two shades cannot be seen.
    const int Noise = 2;

    /// <summary>How wide a circle's ring may be, measured inward from the edge of its space, in points.</summary>
    const double RingWidth = 2;

    // Tests compare many filled forms with the same blank one, which only needs drawing once.
    static readonly ConditionalWeakTable<byte[], Task<List<Picture>>> BlankLooks = [];

    /// <summary>Everything about the filled form that is not the blank form plus clear, separate answers.</summary>
    public static async Task<List<string>> Changes(byte[] blankPdf, byte[] filledPdf, IReadOnlyList<FilledPage> pages)
    {
        using var blank = PdfReader.Open(new MemoryStream(blankPdf), PdfDocumentOpenMode.Import);
        using var filled = PdfReader.Open(new MemoryStream(filledPdf), PdfDocumentOpenMode.Import);
        if (filled.PageCount != pages.Count) return [$"has {filled.PageCount} pages, not {pages.Count}"];

        var changes = new List<string>();
        var blankLooks = await BlankLooks.GetValue(blankPdf, Look);
        var filledLooks = await Look(filledPdf);
        var listedLayers = ListedLayers(filled);
        for (var i = 0; i < pages.Count; i++)
        {
            var (source, spaces) = (pages[i].BlankPage - 1, pages[i].Spaces);
            var (before, after) = (blank.Pages[source], filled.Pages[i]);
            var (beforeLook, afterLook) = (blankLooks[source], filledLooks[i]);
            void Report(bool wrong, string what)
            {
                if (wrong) changes.Add($"page {i + 1}: {what}");
            }

            var original = Assert.Single(Pieces(before)); // a page in several pieces is the reported PDFsharp bug's trigger
            Report(!Pieces(after).Any(piece => piece.AsSpan().IndexOf(original) >= 0), "original instructions are missing");
            Report(before.MediaBox.ToString() != after.MediaBox.ToString() || before.Rotate != after.Rotate, "size or direction changed");
            Report(LayersUsed(after).Any(layer => !listedLayers.Contains(layer)), "uses a layer the document does not list");
            Report(LooksDifferent(beforeLook, afterLook, spaces), "looks different");
            Report(spaces.Any(space => TouchesPrint(beforeLook, afterLook, space)), "an answer touches the form's own print");
            Report(spaces.Any(space => IsCoveredOver(beforeLook, afterLook, space.Area)), "an answer space is covered over");
        }
        return changes;
    }

    static byte[][] Pieces(PdfPage page) =>
        [.. Enumerable.Range(0, page.Contents.Elements.Count).Select(i => page.Contents.Elements.GetDictionary(i)!.Stream.UnfilteredValue)];

    static HashSet<string> ListedLayers(PdfDocument document)
    {
        var layers = document.Internals.Catalog.Elements.GetDictionary("/OCProperties")?.Elements.GetArray("/OCGs");
        return layers is null ? [] : [.. layers.Elements.OfType<PdfReference>().Select(layer => layer.ObjectID.ToString())];
    }

    static IEnumerable<string> LayersUsed(PdfPage page) =>
        page.Resources.Elements.GetDictionary("/Properties")?.Elements.Values.OfType<PdfReference>()
            .Where(item => item.Value is PdfDictionary layer && layer.Elements.GetName("/Type") == "/OCG")
            .Select(layer => layer.ObjectID.ToString()) ?? [];

    static bool LooksDifferent(Picture blank, Picture filled, IReadOnlyList<AnswerSpace> spaces)
    {
        if (blank.Width != filled.Width || blank.Height != filled.Height) return true;
        var mayGetDarker = spaces.SelectMany(space => MayDrawOn(blank, space)).ToHashSet();
        for (var i = 0; i < blank.Shades.Length; i++)
        {
            // An answer may add ink in its space. Nothing may remove ink anywhere.
            var lighter = filled.Shades[i] - blank.Shades[i];
            if (lighter > Noise || (lighter < -Noise && !mayGetDarker.Contains(i / 4))) return true;
        }
        return false;
    }

    static IEnumerable<int> MayDrawOn(Picture picture, AnswerSpace space)
    {
        var pixels = picture.PixelsIn(space.Area);
        if (!space.IsCircle) return pixels;

        var (middleX, middleY) = (space.Area.X + space.Area.Width / 2, space.Area.Y + space.Area.Height / 2);
        var (acrossX, acrossY) = (space.Area.Width / 2 - RingWidth, space.Area.Height / 2 - RingWidth);
        return pixels.Where(pixel =>
        {
            var x = (pixel % picture.Width + 0.5) / PixelsPerPoint - middleX;
            var y = (pixel / picture.Width + 0.5) / PixelsPerPoint - middleY;
            return x * x / (acrossX * acrossX) + y * y / (acrossY * acrossY) >= 1;
        });
    }

    /// <summary>True if any new ink is on, or right against, something the state printed.</summary>
    static bool TouchesPrint(Picture blank, Picture filled, AnswerSpace space) =>
        NewInk(blank, filled, space.Area).Any(pixel =>
            new[] { -1, 0, 1 }.Any(down => new[] { -1, 0, 1 }.Any(right => blank.IsPrinted(pixel + down * blank.Width + right))));

    /// <summary>
    /// Writing and marks leave most of a space's paper showing (the trial's own darken under a third of it).
    /// Something that darkens more than half is hiding what the state printed there.
    /// </summary>
    static bool IsCoveredOver(Picture blank, Picture filled, XRect space)
    {
        var paper = blank.PixelsIn(space).Where(pixel => !blank.IsPrinted(pixel)).ToList();
        return paper.Count(pixel => GotDarker(blank, filled, pixel)) > paper.Count / 2;
    }

    /// <summary>In red, green or blue. Blue ink leaves the blue as bright as the paper, so one color is not enough.</summary>
    static bool GotDarker(Picture blank, Picture filled, int pixel) =>
        Enumerable.Range(pixel * 4, 3).Any(i => filled.Shades[i] < blank.Shades[i] - Noise);

    public static IEnumerable<int> NewInk(Picture blank, Picture filled, XRect place) =>
        blank.PixelsIn(place).Where(pixel => GotDarker(blank, filled, pixel));

    /// <summary>One page as Windows shows it, four bytes for each dot.</summary>
    public sealed record Picture(int Width, int Height, byte[] Shades)
    {
        /// <summary>Darker than half, so the form's grey shading and the soft edges of letters do not count.</summary>
        public bool IsPrinted(int pixel) => pixel >= 0 && pixel < Width * Height && Enumerable.Range(pixel * 4, 3).Any(i => Shades[i] < 128);

        public IEnumerable<int> PixelsIn(XRect place) =>
            from y in Enumerable.Range((int)(place.Y * PixelsPerPoint), (int)Math.Ceiling(place.Height * PixelsPerPoint))
            from x in Enumerable.Range((int)(place.X * PixelsPerPoint), (int)Math.Ceiling(place.Width * PixelsPerPoint))
            select y * Width + x;
    }

    public static async Task<List<Picture>> Look(byte[] pdf)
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
