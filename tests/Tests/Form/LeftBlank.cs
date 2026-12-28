using PdfSharp.Drawing;

namespace AidFormHelper.Tests.Form;

/// <summary>
/// The written list of items on pages 1 to 7 that the helper never fills in, with the reason for each.
/// Pages 8 to 12 are left blank as a whole. Areas are in points from the top left corner of the page.
/// </summary>
static class LeftBlank
{
    public sealed record Item(int Page, string Name, string Reason, params XRect[] Areas);

    const string Sensitive = "Too sensitive to type here. The person may write it by hand.";
    const string ForStaff = "For staff to fill in.";
    const string BySigner = "Signed by hand, by that person.";

    public static readonly Item[] Items =
    [
        new(1, "Application date", ForStaff, new XRect(171, 105, 141, 38)),
        new(1, "Application time, with AM, PM and total", ForStaff, new XRect(314, 91, 179, 52)),
        new(1, "Case number", ForStaff, new XRect(495, 105, 86, 38)),
        new(1, "Social Security numbers (3)", Sensitive, new(369, 172, 106, 26), new(369, 248, 106, 26), new(369, 321, 107, 26)),
        new(2, "Social Security numbers (7)", Sensitive,
            [.. new[] { 169.5, 259.6, 349.9, 438.9, 529.1, 620.6, 709.6 }.Select(y => new XRect(275, y - 0.5, 91, 19))]),
        new(2, "Signatures (7)", BySigner,
            [.. new[] { 197.4, 284.0, 374.3, 464.5, 553.5, 642.5, 734.0 }.Select(y => new XRect(36, y - 22, 149, 23))]),
        new(3, "Employment status: sick leave, maternity leave", Sensitive,
            [.. new[] { 200.0, 343.5, 487 }.Select(x => new XRect(x, 419, 85, 29))]),
        new(4, "Military serial numbers (3)", Sensitive, new XRect(94, 588, 484, 15.5)),
        new(4, "Citizenship question and explanation", Sensitive, new XRect(25, 684, 558, 70)),
        new(7, "AFDC payments ended, refused or reduced, and why", Sensitive, new XRect(25, 674, 558, 31)),
        new(7, "Welfare fraud conviction, and when and where", Sensitive, new XRect(25, 708, 558, 43)),
        .. Enumerable.Range(8, 5).Select(page => new Item(page, $"All of page {page}",
            page switch { 8 or 9 => "Read, answered and signed on paper.", _ => ForStaff }, new XRect(0, 0, 612, 792))),
    ];

    public sealed record Line(int Page, double Y, double From, double To);

    /// <summary>Printed lines that are the edges of boxes, tables and headings, where nobody writes. Heights in points.</summary>
    public static readonly Line[] NotForWriting =
    [
        // Page 1: the grey label strips, the "####" under the phone number, and the parts of the name and
        // address rows that hold the printed words Male, Female, Months and Years.
        .. Edges(1, 24, 585, 89.5, 142.5, 170.5, 215.5, 246.5, 292, 319.5, 364.5, 391.5, 436, 463.5, 509, 520.5, 537.5, 624, 710.5),
        .. Edges(1, 119, 144, 131.5, 134),
        .. Edges(1, 24, 47, 124.5), .. Edges(1, 77, 89, 124.5), .. Edges(1, 114, 126, 124.5), // under "(", ")" and "-"
        .. Edges(1, 321, 369, 197.5, 274, 346.5),
        .. Edges(1, 512, 585, 418, 491),
        // Page 2: the heading, the table's rows up to the Amount column, and the tops of the boxes for birth dates.
        .. Edges(2, 28, 590, 103.5, 126.5),
        .. Edges(2, 28, 518, 215.5, 306, 395, 485, 575.5, 664.5, 756),
        .. Edges(2, 275, 366, 131.5, 221.5, 312, 401, 491, 582.5, 671.5),
        // Page 3: the bottom of the first box is printed at a slight slant.
        .. Edges(3, 30, 593, 40, 127.5, 128, 128.5, 129, 129.5, 136, 223, 230.5, 246, 338.5, 502, 519, 744.5),
        .. Edges(4, 23, 585, 48.5, 49, 68.5, 175.5, 184.5, 201.5, 318.5, 326.5, 343.5, 550.5, 557.5, 575, 665.5, 682.5),
        .. Edges(4, 23, 99, 657), // under the words "Discharge Date"
        // Page 5: 552.5 is the line under the headings of the debts table.
        .. Edges(5, 24, 585, 46.5, 65.5, 245.5, 254, 271, 369.5, 374.5, 391.5, 492, 499, 516.5, 552.5, 737),
        // Page 6: 104 and 121.5 are above and below the headings of the payments table.
        .. Edges(6, 24, 586, 46, 63, 104, 121.5, 477.5, 483, 483.5, 485.5, 488, 746.5, 749.5, 751.5),
        .. Edges(7, 23, 585, 42, 59.5, 266.5, 271, 462.5, 466.5, 657.5, 661.5),
    ];

    static IEnumerable<Line> Edges(int page, double from, double to, params double[] heights) => heights.Select(y => new Line(page, y, from, to));
}
