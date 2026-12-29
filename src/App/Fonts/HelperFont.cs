using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace AidFormHelper.Fonts;

/// <summary>The one font drawn on forms: Liberation Sans, built into the program.</summary>
public static class HelperFont
{
    const string Name = "Liberation Sans";

    // PDFsharp keeps one resolver for the whole program, so it is set once, before the first font is made.
    static HelperFont() => GlobalFontSettings.FontResolver = new Resolver();

    public static XFont Create(double size) => new(Name, size, XFontStyleEx.Regular);

    sealed class Resolver : IFontResolver
    {
        const string Face = "LiberationSans-Regular.ttf";

        // Any other font is refused, so a Windows font can never slip in.
        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
            familyName == Name ? new FontResolverInfo(Face, bold, italic) : null;

        public byte[]? GetFont(string faceName)
        {
            using var file = typeof(HelperFont).Assembly.GetManifestResourceStream(Face)
                ?? throw new InvalidOperationException("The built-in font is missing from the program.");
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
