using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using PdfSharp.Drawing;

namespace AidFormHelper.Form;

/// <summary>One item on the form that the helper may ask about.</summary>
/// <param name="Kind">text, check or circle.</param>
/// <param name="MaxRows">How many the blank form has room for, or null for an item asked once. More go on extra pages.</param>
public sealed record FieldInfo(string Id, int Page, string Kind, string Label, int? MaxRows)
{
    /// <summary>What can be checked or circled. Empty for a written answer.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>True if only one of the choices can be given, as with yes and no.</summary>
    public bool OneOnly { get; init; }

    /// <summary>date, phone, number or money when the form's print calls for that shape. Otherwise null.</summary>
    public string? Format { get; init; }
}

/// <summary>
/// Where each answer goes on the blank TA-1, read from form/ta1-field-map.json. Items that stay blank are not in it,
/// so there is no way to print an answer there. Places are in points (1/72 inch) from the top left corner.
/// </summary>
public sealed class FormMap
{
    readonly byte[] blank;

    FormMap(byte[] blank, IReadOnlyDictionary<string, Block> blocks, IReadOnlyList<Item> items)
    {
        this.blank = blank;
        Blocks = blocks;
        Items = items;
        Fields = [.. items.Where(item => item.FilledFrom is null).Select(item =>
            new FieldInfo(item.Id, item.Page, item.Kind, item.Label, item.Block is null ? null : blocks[item.Block].OnForm)
            {
                Choices = item.Choices is null ? [] : [.. item.Choices.Keys],
                OneOnly = item.OneOnly,
                Format = item.Format,
            })];
    }

    /// <summary>Every item to ask about, in the form's order.</summary>
    public IReadOnlyList<FieldInfo> Fields { get; }

    internal IReadOnlyList<Item> Items { get; }

    internal IReadOnlyDictionary<string, Block> Blocks { get; }

    internal MemoryStream OpenBlank() => new(blank, writable: false);

    /// <summary>Fails if the blank TA-1 is not the exact file the map was made for, because answers could land in the wrong places.</summary>
    public static FormMap Load(string mapPath, string blankFormPath)
    {
        var file = JsonSerializer.Deserialize<MapFile>(File.ReadAllBytes(mapPath), Reading)
            ?? throw new InvalidDataException("The form map is empty.");
        var blank = File.ReadAllBytes(blankFormPath);
        if (Convert.ToHexString(SHA256.HashData(blank)) != file.BlankFormSha256)
            throw new InvalidDataException("The blank TA-1 is not the file the form map was made for.");

        foreach (var item in file.Fields)
        {
            if (Problem(item, file.Blocks) is { } problem)
                throw new InvalidDataException($"The form map is wrong at \"{item.Id}\": {problem}.");
        }
        var twice = file.Fields.GroupBy(item => item.Id).FirstOrDefault(same => same.Count() > 1);
        if (twice is not null) throw new InvalidDataException($"The form map has \"{twice.Key}\" twice.");
        return new(blank, file.Blocks, file.Fields);
    }

    static string? Problem(Item item, Dictionary<string, Block> blocks)
    {
        if (item.Block is not null && !blocks.ContainsKey(item.Block)) return "unknown block";
        if (item.Kind is not ("text" or "check" or "circle")) return "unknown kind";
        if (item.Kind == "text" ? item.Places is null || item.Choices is not null : item.Choices is null || item.Places is not null)
            return "written answers need places, and the others need choices";
        if (item.Format is not (null or "date" or "phone" or "number" or "money")) return "unknown format";

        var rows = item.Block is null ? 1 : blocks[item.Block].OnForm;
        if (item.Places is not null && item.Places.Length != rows) return "wrong number of rows";
        if (item.Choices?.Values.Any(places => places.Length != rows) == true) return "wrong number of rows";
        if (item.Format is "date" or "phone" && item.Places!.Any(lines => lines is not null && lines.Length != 3)) return "needs three parts";

        var all = (item.Places ?? []).SelectMany(lines => lines ?? []).Concat((item.Choices ?? []).Values.SelectMany(places => places).OfType<double[]>());
        return all.All(place => place is [>= 0, >= 0, > 0, > 0] && place[0] + place[2] <= 612 && place[1] + place[3] <= 792) ? null : "a place is off the page";
    }

    static readonly JsonSerializerOptions Reading = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    sealed record MapFile(string BlankFormSha256, Dictionary<string, Block> Blocks, Item[] Fields);

    /// <summary>A set of rows that go together, such as the adults' columns or the lines for debts.</summary>
    /// <param name="OnEachCopy">Fewer than OnForm when the first place belongs to the applicant alone. It then stays empty on copies.</param>
    /// <param name="Called">What staff call one row, for the list of extra pages.</param>
    internal sealed record Block(int OnForm, int OnEachCopy, string Called)
    {
        /// <summary>Which copy of the page a row goes on (0 is the form itself), and which place on it.</summary>
        public (int Copy, int Place) Find(int row) => row < OnForm
            ? (0, row)
            : (1 + (row - OnForm) / OnEachCopy, OnForm - OnEachCopy + (row - OnForm) % OnEachCopy);

        public int CopiesFor(int rows) => rows == 0 ? 0 : Find(rows - 1).Copy;
    }

    /// <param name="FilledFrom">Items this one repeats, such as an adult's name at the top of a later page. Nobody is asked for it again.</param>
    /// <param name="AtBottom">A box with room for more lines than it needs, whose words sit at the bottom, by its label.</param>
    /// <param name="Places">For each row, the lines to write on, or the parts of a date or phone number.</param>
    /// <param name="Choices">For each choice, its place in each row. Null where the form does not offer it.</param>
    internal sealed record Item(
        string Id, int Page, string Kind, string Label, string? Block = null, bool OneOnly = false, string? Format = null,
        string[]? FilledFrom = null, bool AtBottom = false, double[][]?[]? Places = null, Dictionary<string, double[]?[]>? Choices = null);

    internal static XRect Area(double[] place) => new(place[0], place[1], place[2], place[3]);
}
