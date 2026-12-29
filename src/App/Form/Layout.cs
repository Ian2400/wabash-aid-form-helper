using PdfSharp.Drawing;

namespace AidFormHelper.Form;

/// <summary>
/// Works out what goes where before anything is drawn: the page and place of every answer, the extra pages,
/// and which answers cannot be printed. Making one is quick, so it also tells a person who is still typing.
/// </summary>
sealed class Layout
{
    const int PagesInForm = 12;

    /// <summary>The block whose rows are the adults. Each must sign, so pages with signatures are copied for them too.</summary>
    const string Adults = "adult";

    static readonly int[] SignaturePages = [8, 9];

    static readonly string[] AdultPlaces = ["Applicant", "first Other Adult", "second Other Adult"];

    static readonly string[] Ordinals =
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth", "thirteenth"];

    readonly FormMap map;
    readonly AnswerSet answers;
    readonly Dictionary<string, int> rows; // how many rows each block has, gaps included
    readonly HashSet<(string Block, int Row)> answered = [];
    readonly List<(int Page, int Copy)> extras = [];
    readonly List<Written> written = [];
    readonly List<Chosen> chosen = [];
    readonly List<NotPrinted> notPrinted = [];

    /// <exception cref="ArgumentException">See <see cref="FormFiller.Fill"/>.</exception>
    public Layout(FormMap map, AnswerSet answers)
    {
        (this.map, this.answers) = (map, answers);
        CheckAgainstMap();

        foreach (var (id, row) in answers.Given)
            if (map.ItemCalled(id)!.Block is { } name) answered.Add((RowsOf(name), row));
        rows = answered.GroupBy(one => one.Block).ToDictionary(block => block.Key, block => block.Max(one => one.Row) + 1);
        rows[Adults] = Math.Max(answers.Adults, rows.GetValueOrDefault(Adults));

        Gaps = [.. from name in map.Blocks.Keys
                   from row in Enumerable.Range(0, rows.GetValueOrDefault(name))
                   where !answered.Contains((name, row))
                   select new Gap(RowName(name, row), row)];

        for (var page = 1; page <= PagesInForm; page++)
        {
            var blocks = BlocksOn(page).ToList();
            // Every adult gets their pages. For other lists, a copy with nothing on it would only confuse.
            extras.AddRange(blocks.SelectMany(name => Enumerable.Range(0, rows.GetValueOrDefault(name))
                    .Where(row => name == Adults || answered.Contains((name, row))).Select(row => map.Blocks[name].Find(row).Copy))
                .Where(copy => copy > 0).Distinct().Order().Select(copy => (page, copy)));
        }
        ExtraPages = [.. extras.Select((extra, i) => new ExtraPage(PagesInForm + 1 + i, extra.Page, Purpose(extra.Page, extra.Copy)))];

        for (var pdfPage = 1; pdfPage <= PageCount; pdfPage++)
            foreach (var item in map.Items.Where(item => item.Page == PageAt(pdfPage).Page))
                Place(item, pdfPage);

        AdultSpaces = [.. Enumerable.Range(1, PageCount).SelectMany(AdultSpacesOn)];
    }

    /// <summary>A written answer that fits, as lines ready to draw.</summary>
    public sealed record Written(int PdfPage, FormMap.Item Item, int Place, IReadOnlyList<Line> Lines, IReadOnlyList<XRect> Areas);

    /// <summary>A box to check or a word to circle.</summary>
    public sealed record Chosen(int PdfPage, FormMap.Item Item, XRect Area);

    public int PageCount => PagesInForm + extras.Count;
    public IReadOnlyList<ExtraPage> ExtraPages { get; }
    public IReadOnlyList<AdultSpace> AdultSpaces { get; }
    public IReadOnlyList<Gap> Gaps { get; }
    public IReadOnlyList<NotPrinted> NotPrinted => notPrinted;
    public IReadOnlyList<Written> WrittenAnswers => written;
    public IReadOnlyList<Chosen> ChosenAnswers => chosen;

    void CheckAgainstMap()
    {
        foreach (var (id, row) in answers.Given)
        {
            if (map.ItemCalled(id) is not { FilledFrom: null } item) throw new ArgumentException("There is an answer for an item that is not in the form map.");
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

    /// <summary>Whose rows a block uses. Lines that adults share are given by the adult's number.</summary>
    string RowsOf(string block) => map.Blocks[block].SharedBy ?? block;

    (int Page, int Copy) PageAt(int pdfPage) => pdfPage <= PagesInForm ? (pdfPage, 0) : extras[pdfPage - PagesInForm - 1];

    IEnumerable<string> BlocksOn(int page) => SignaturePages.Contains(page)
        ? [Adults]
        : map.Items.Where(item => item.Page == page && item.Block is not null).Select(item => RowsOf(item.Block!)).Distinct();

    IEnumerable<int> RowsOn(string block, int copy) =>
        Enumerable.Range(0, rows.GetValueOrDefault(block)).Where(row => map.Blocks[block].Find(row).Copy == copy);

    void Place(FormMap.Item item, int pdfPage)
    {
        var copy = PageAt(pdfPage).Copy;
        if (item.Block is null)
        {
            if (copy == 0) Place(item, 0, 0, pdfPage);
            return;
        }

        var block = map.Blocks[item.Block];
        if (block.SharedBy is null)
        {
            foreach (var row in RowsOn(item.Block, copy)) Place(item, row, block.Find(row).Place, pdfPage);
            return;
        }

        // One adult gets the whole group of shared lines, so that one adult's address never stands beside another's mortgage.
        var group = map.Items.Where(other => other.Block == item.Block && GroupOf(other.Id) == GroupOf(item.Id)).ToList();
        int? owner = null;
        foreach (var row in RowsOn(block.SharedBy, copy).Where(row => group.Any(other => answers[other.Id, row].Count > 0)))
        {
            owner ??= row;
            if (row == owner) Place(item, row, 0, pdfPage);
            else if (answers[item.Id, row].Count > 0) Leave(item, row, pdfPage, Reason.SharedLinesTaken, owner);
        }
    }

    /// <summary>The group of shared lines an item is in, by the first part of its id.</summary>
    public static string GroupOf(string fieldId) => fieldId.Split('.')[0];

    void Place(FormMap.Item item, int row, int place, int pdfPage)
    {
        if (item.Kind != "text")
        {
            chosen.AddRange(answers[item.Id, row].Select(choice => new Chosen(pdfPage, item, FormMap.Area(item.Choices![choice][place]!))));
            return;
        }
        var text = string.Join(' ', (item.FilledFrom ?? [item.Id]).SelectMany(id => answers[id, row]));
        // The applicant has no name line on pages 3 and 4.
        if (text.Length == 0 || item.Places![place] is not { } places) return;

        var areas = places.Select(FormMap.Area).ToList();
        var (lines, reason) = Fit(item, text, small: false, areas);
        if (lines is null && reason == Reason.TooLong)
        {
            if (item.TwoLines?[place] is { } room) areas = Halves(FormMap.Area(room));
            if (areas.Count == 2) (lines, reason) = Fit(item, text, small: true, areas);
        }
        if (lines is null) Leave(item, row, pdfPage, reason);
        else written.Add(new(pdfPage, item, place, lines, areas));
    }

    static List<XRect> Halves(XRect room) =>
        [new(room.X, room.Y, room.Width, room.Height / 2), new(room.X, room.Y + room.Height / 2, room.Width, room.Height / 2)];

    static (List<Line>?, Reason) Fit(FormMap.Item item, string answer, bool small, List<XRect> areas)
    {
        var text = Lettering.Tidy(answer);
        if (text is null || !Lettering.CanPrint(text)) return (null, Reason.LetterNotAvailable);
        if (item.Format is "date" or "phone" or "number")
        {
            var parts = item.Format switch
            {
                "date" => Lettering.DateParts(text),
                "phone" => Lettering.PhoneParts(text),
                _ => Lettering.IsNumber(text) ? [text] : null,
            };
            return parts is null ? (null, Reason.WrongShape) : (Lettering.WriteParts(parts, areas), Reason.TooLong);
        }
        if (item.Format == "date-text" && Lettering.IsImpossibleDate(text)) return (null, Reason.WrongShape);
        // The form already prints the dollar sign in front of these.
        if (item.Format == "money") text = text.TrimStart('$', ' ');
        if (text.Length == 0) return (null, Reason.WrongShape);
        return (small ? Lettering.WriteTwoSmall(text, areas) : Lettering.Write(text, areas, item.AtBottom), Reason.TooLong);
    }

    void Leave(FormMap.Item item, int row, int pdfPage, Reason reason, int? heldBy = null) => notPrinted.Add(new(item.Id, row, item.Label, pdfPage, reason)
    {
        RowName = item.Block is null ? null : RowName(RowsOf(item.Block), row),
        Place = item.Block is null ? null : PlaceName(item.Block, row),
        LinesHeldByRow = heldBy,
        FilledFrom = item.FilledFrom ?? [],
    });

    string RowName(string block, int row) => $"{map.Blocks[block].Called} {row + 1}";

    string PlaceName(string block, int row)
    {
        if (map.Blocks[block].SharedBy is not null) return "lines shared by all adults on the page";
        var place = map.Blocks[block].Find(row).Place;
        return block switch
        {
            Adults => $"{AdultPlaces[place]} space",
            "payment" => $"{(place < 13 ? "left" : "right")} side, {Ordinals[place % 13]} line",
            _ => $"{Ordinals[place]} line",
        };
    }

    IEnumerable<AdultSpace> AdultSpacesOn(int pdfPage)
    {
        var (page, copy) = PageAt(pdfPage);
        if (!BlocksOn(page).Contains(Adults)) return [];
        var here = RowsOn(Adults, copy).ToDictionary(row => map.Blocks[Adults].Find(row).Place);
        return AdultPlaces.Select((name, place) => here.TryGetValue(place, out var row)
            ? new AdultSpace(pdfPage, page, name, row, NameOf(row), HasInk(pdfPage, place))
            : new AdultSpace(pdfPage, page, name, null, null, false));
    }

    bool HasInk(int pdfPage, int place)
    {
        bool IsIn(FormMap.Item item, IEnumerable<double[]?> places, XRect area) =>
            item.Block == Adults && places.Any(one => one is not null && FormMap.Area(one) == area);
        return written.Any(one => one.PdfPage == pdfPage && one.Item.Block == Adults && one.Place == place)
            || chosen.Any(one => one.PdfPage == pdfPage && one.Item.Block == Adults && IsIn(one.Item, one.Item.Choices!.Values.Select(places => places[place]), one.Area));
    }

    string Purpose(int page, int copy)
    {
        var parts = new List<string>();
        foreach (var name in BlocksOn(page))
        {
            var here = RowsOn(name, copy).Where(row => name == Adults || answered.Contains((name, row))).ToList();
            if (here.Count == 0) continue;
            var part = here.Count == 1 ? RowName(name, here[0]) : $"{map.Blocks[name].Called}s {here[0] + 1} to {here[^1] + 1}";
            if (name == Adults) part += $" ({string.Join(", ", here.Select(row => NameOf(row) ?? NoName(row)))})";
            parts.Add(part);
        }
        return $"Page {page} again, {(SignaturePages.Contains(page) ? "blank, to be signed by" : "for")} {string.Join("; ", parts)}";

        string NoName(int row) => answered.Contains((Adults, row)) ? $"adult {row + 1} gave no name" : $"adult {row + 1} gave no answers";
    }

    string? NameOf(int adult)
    {
        var name = string.Join(' ', answers["name.first", adult].Concat(answers["name.last", adult]));
        return name.Length > 0 ? name : null;
    }
}
