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

    /// <summary>
    /// date, phone, number or money when the form's print calls for that shape, or date-text for a date that is printed as
    /// typed. Otherwise null.
    /// </summary>
    public string? Format { get; init; }

    /// <summary>
    /// True for lines that all the adults on a page share. Give the answer under the number of the adult who answers.
    /// Lines whose ids begin alike, such as all of "property.", are one group. On each page the whole group goes to the
    /// lowest-numbered adult on that page who answered any line of it. Every other adult's answers in the group are left
    /// off and reported, even for lines the first adult left blank.
    /// </summary>
    public bool Shared { get; init; }

    /// <summary>For a name that is repeated from page 1, the items it is made of. Nobody is asked for it again. Otherwise empty.</summary>
    public IReadOnlyList<string> FilledFrom { get; init; } = [];
}

/// <summary>
/// Where each answer goes on the blank TA-1, read from form/ta1-field-map.json. Items that stay blank are not in it,
/// so there is no way to print an answer there. Places are in points (1/72 inch) from the top left corner.
/// </summary>
public sealed class FormMap
{
    /// <summary>
    /// The SHA-256 of the one field map that the tests have checked, whichever line endings it has. Anything wrong with the
    /// file, even one moved box, could put a true answer in the wrong place. After changing the map on purpose, run the
    /// tests: the one about this fingerprint shows the new value.
    /// </summary>
    const string CheckedMap = "12A429104674D2C93B929BAC1DD476F2B2CD6424C98F92043C493A92920BBD6D";

    readonly byte[] blank;

    FormMap(byte[] blank, IReadOnlyDictionary<string, Block> blocks, IReadOnlyList<Item> items)
    {
        this.blank = blank;
        Blocks = blocks;
        Items = items;
        var all = items.Select(item => new FieldInfo(item.Id, item.Page, item.Kind, item.Label, item.Block is null ? null : blocks[item.Block].OnForm)
        {
            Choices = item.Choices is null ? [] : [.. item.Choices.Keys],
            OneOnly = item.OneOnly,
            Format = item.Format,
            Shared = item.Block is not null && blocks[item.Block].SharedBy is not null,
            FilledFrom = item.FilledFrom ?? [],
        }).ToList();
        Fields = [.. all.Where(field => field.FilledFrom.Count == 0)];
        RepeatedNames = [.. all.Where(field => field.FilledFrom.Count > 0)];
    }

    /// <summary>Every item to ask about, in the form's order.</summary>
    public IReadOnlyList<FieldInfo> Fields { get; }

    /// <summary>The names printed again over the adults' columns on pages 3 and 4. They can be in NotPrinted, but are never asked for.</summary>
    public IReadOnlyList<FieldInfo> RepeatedNames { get; }

    /// <summary>Any item that NotPrinted can name, asked for or repeated. Null if there is no such item.</summary>
    public FieldInfo? Find(string fieldId) => Fields.Concat(RepeatedNames).FirstOrDefault(field => field.Id == fieldId);

    internal IReadOnlyList<Item> Items { get; }

    internal Item? ItemCalled(string id) => Items.FirstOrDefault(item => item.Id == id);

    internal IReadOnlyDictionary<string, Block> Blocks { get; }

    internal MemoryStream OpenBlank() => new(blank, writable: false);

    /// <summary>Fails unless both files are exactly the ones that were tested together, because answers could land in the wrong places.</summary>
    public static FormMap Load(string mapPath, string blankFormPath)
    {
        var map = File.ReadAllBytes(mapPath);
        var found = Convert.ToHexString(SHA256.HashData([.. map.Where(letter => letter != '\r')]));
        if (found != CheckedMap) throw new InvalidDataException($"The form map is not the one that was checked. Its fingerprint is {found}.");
        var file = JsonSerializer.Deserialize<MapFile>(map, Reading)
            ?? throw new InvalidDataException("The form map is empty.");
        var blank = File.ReadAllBytes(blankFormPath);
        if (Convert.ToHexString(SHA256.HashData(blank)) != file.BlankFormSha256)
            throw new InvalidDataException("The blank TA-1 is not the file the form map was made for.");

        return new(blank, file.Blocks, file.Fields);
    }

    static readonly JsonSerializerOptions Reading = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    sealed record MapFile(string BlankFormSha256, Dictionary<string, Block> Blocks, Item[] Fields);

    /// <summary>A set of rows that go together, such as the adults' columns or the lines for debts.</summary>
    /// <param name="OnEachCopy">Fewer than OnForm when the first place belongs to the applicant alone. It then stays empty on copies.</param>
    /// <param name="Called">What staff call one row.</param>
    /// <param name="SharedBy">For lines that all the adults on a page share, the block of adults.</param>
    internal sealed record Block(int OnForm, int OnEachCopy, string Called, string? SharedBy = null)
    {
        /// <summary>Which copy of the page a row goes on (0 is the form itself), and which place on it.</summary>
        public (int Copy, int Place) Find(int row) => row < OnForm
            ? (0, row)
            : (1 + (row - OnForm) / OnEachCopy, OnForm - OnEachCopy + (row - OnForm) % OnEachCopy);
    }

    /// <param name="FilledFrom">Items this one repeats, such as an adult's name at the top of a later page. Nobody is asked for it again.</param>
    /// <param name="AtBottom">A box with room for more lines than it needs, whose words sit at the bottom, by its label.</param>
    /// <param name="Places">For each row, the lines to write on, or the parts of a date or phone number.</param>
    /// <param name="TwoLines">For each row, the clear paper that also holds two lines of small print. Null where the form has no room for them.</param>
    /// <param name="Choices">For each choice, its place in each row. Null where the form does not offer it.</param>
    internal sealed record Item(
        string Id, int Page, string Kind, string Label, string? Block = null, bool OneOnly = false, string? Format = null,
        string[]? FilledFrom = null, bool AtBottom = false, double[][]?[]? Places = null, double[]?[]? TwoLines = null,
        Dictionary<string, double[]?[]>? Choices = null);

    internal static XRect Area(double[] place) => new(place[0], place[1], place[2], place[3]);
}
