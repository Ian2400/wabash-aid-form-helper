using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace AidFormHelper.Tests.Form;

/// <summary>Finds things on a page without knowing the form map, so a wrong map cannot hide itself.</summary>
static class FormReader
{
    const int PixelsPerPoint = 2; // as FormCheck draws them

    /// <summary>The printed boxes for check marks: four dark sides about 9 points long with clear paper inside.</summary>
    public static List<XRect> Boxes(FormCheck.Picture page)
    {
        var dark = new bool[page.Width * page.Height];
        for (var i = 0; i < dark.Length; i++) dark[i] = page.Shades[i * 4] < 128;
        bool AllDark(int from, int step, int count)
        {
            for (var i = 0; i < count; i++)
                if (!dark[from + i * step]) return false;
            return true;
        }

        var found = new List<XRect>();
        for (var top = 0; top < page.Height - 20; top++)
        {
            for (var left = 0; left < page.Width - 20; left++)
            {
                var corner = top * page.Width + left;
                if (!AllDark(corner + 1, 1, 15)) continue;
                foreach (var (wide, high) in from w in new[] { 17, 18, 19 } from h in new[] { 17, 18, 19 } select (w, h))
                {
                    var isBox = AllDark(corner + 1, 1, wide - 2) && AllDark(corner + (high - 1) * page.Width + 1, 1, wide - 2)
                        && AllDark(corner + page.Width, page.Width, high - 2) && AllDark(corner + page.Width + wide - 1, page.Width, high - 2)
                        && !Enumerable.Range(4, high - 8).Any(y => Enumerable.Range(4, wide - 8).Any(x => dark[corner + y * page.Width + x]));
                    var box = new XRect(left / 2.0, top / 2.0, wide / 2.0, high / 2.0);
                    if (isBox && !found.Any(other => Math.Abs(other.X - box.X) < 3 && Math.Abs(other.Y - box.Y) < 3)) found.Add(box);
                }
            }
        }
        return found;
    }

    /// <summary>Every printed line across the page at least 24 points long. Y is its top edge.</summary>
    public static List<XRect> Lines(FormCheck.Picture page)
    {
        const int shortest = 24 * PixelsPerPoint;
        // Thin lines look grey in a small picture, and the form's shading is lighter than this.
        bool Dark(int x, int y) => page.Shades[(y * page.Width + x) * 4] < 205;
        var found = new List<XRect>();
        for (var y = 1; y < page.Height; y++)
        {
            var start = -1;
            for (var x = 0; x <= page.Width; x++)
            {
                var dark = x < page.Width && Dark(x, y);
                if (dark && start < 0) start = x;
                if (dark || start < 0) continue;
                var line = new XRect((double)start / PixelsPerPoint, (double)y / PixelsPerPoint, (double)(x - start) / PixelsPerPoint, 0.5);
                start = -1;
                if (line.Width * PixelsPerPoint < shortest) continue;
                // The next row of dots in the same line.
                if (found.Any(other => line.Y - other.Y is > 0 and <= 1.5 && line.X >= other.X - 1 && line.Right <= other.Right + 1)) continue;
                found.Add(line);
            }
        }
        return found;
    }

    /// <summary>The drawing instructions that come after the state's own.</summary>
    public static string Added(PdfPage page) => string.Join('\n', Enumerable.Range(1, page.Contents.Elements.Count - 1)
        .Select(i => Encoding.Latin1.GetString(page.Contents.Elements.GetDictionary(i)!.Stream.UnfilteredValue)));

    /// <summary>
    /// The plain words in drawing instructions, with a space between lines.
    /// Words with letters beyond the basic ones are stored another way and are left out.
    /// </summary>
    public static string Words(string added) => string.Join(' ', Regex.Matches(added, @"\(((?:[^\\()]|\\.)*)\) Tj")
        .Select(match => Regex.Replace(match.Groups[1].Value, @"\\(.)", "$1")));

    /// <summary>True if the instructions put any ink on the page: a line, a filled shape or words.</summary>
    public static bool Draws(string added) => Regex.IsMatch(added, @"(^|\s)(S|s|f|F|B|b|f\*|B\*|b\*|Tj|TJ|Do)(\s|$)");

    /// <summary>One page as Windows shows it. Same as FormCheck.Look, for tests that look at hundreds of forms or need smaller dots.</summary>
    public static async Task<FormCheck.Picture> LookAt(byte[] pdf, int page, int dotsPerPoint = PixelsPerPoint)
    {
        using var file = new InMemoryRandomAccessStream();
        await file.WriteAsync(pdf.AsBuffer());
        using var shown = (await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(file)).GetPage((uint)page - 1);
        using var image = new InMemoryRandomAccessStream();
        await shown.RenderToStreamAsync(image, new() { DestinationWidth = (uint)Math.Round(shown.Size.Width * 72 / 96 * dotsPerPoint) });
        var decoder = await BitmapDecoder.CreateAsync(image);
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return new((int)decoder.PixelWidth, (int)decoder.PixelHeight, pixels.DetachPixelData());
    }
}
