using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AidFormHelper.Material;

namespace AidFormHelper.Tests.Material;

/// <summary>The township's own documents, as they are kept in this repository.</summary>
public class TownshipMaterialTests
{
    const string Note = "[Note, not in the original:";
    static readonly string Folder = Path.Combine(FindRepository(), "material");
    static readonly MaterialSet Material = MaterialStore.Load(Folder, new AskSettings("model-a", "model-r", "rules-1"));

    static string Text(string name) => Material.Files.Single(file => file.Path == $"documents/{name}.txt").Text;

    static IEnumerable<MaterialFile> Documents => Material.Files.Where(file => file.Path.StartsWith("documents/"));

    static readonly string[] NumberOfSections =
        [.. Enumerable.Range(1, 2).Select(n => $"I-{n}"), .. Enumerable.Range(1, 9).Select(n => $"II-{n}"),
         .. Enumerable.Range(1, 23).Select(n => $"III-{n}"), .. Enumerable.Range(1, 34).Select(n => $"IV-{n}")];

    [Fact]
    public void Check19_NothingInTheRepositoryIsApproved()
    {
        var pending = Assert.IsType<MaterialState.Pending>(Material.State);
        Assert.Contains("This material has not been approved.", pending.Changes);
        // Explanations and notices are a later task. Everything else has to be in order already.
        Assert.All(pending.Changes, change => Assert.True(
            change == "This material has not been approved." || change.StartsWith("Missing: explanations/") || change.StartsWith("Missing: notices/"), change));
        Assert.Empty(Directory.GetFiles(Folder, "approval*", SearchOption.AllDirectories));
        Assert.NotEmpty(Material.ReferToStaff);
    }

    [Fact]
    public void Check19_EverySectionOfTheStandardsIsThereOnce()
    {
        var standards = string.Join("\n", Documents.Where(file => file.Path.Contains("standards-2026") && !file.Path.Contains("contents")).Select(file => file.Text));
        Assert.Equal(NumberOfSections.Order(), Regex.Matches(standards, @"(?m)^SECTION ([IV]+-\d+)").Select(match => match.Groups[1].Value).Order());
        Assert.Equal(["A", "B", "C", "D", "E", "F"], Regex.Matches(standards, @"(?m)^TABLE ([A-F])\. ").Select(match => match.Groups[1].Value));
    }

    /// <summary>
    /// Everything Claude may be given from the township's documents: each page, a fingerprint of its words, and the
    /// passages in it. Anything else fails, wherever it is and whatever it is called. After someone has read a change and
    /// agreed that it only says what to bring, sign or do, who does what, or what happens to an application, copy the new
    /// value from the failure, and bring material/held-back.txt up to date.
    /// </summary>
    static readonly (string Page, string Words, string[] Passages)[] MayBeSent =
    [
        ("checklist-2025-01", "7AC1AD01DC1A2614", []),
        ("request-for-earnings-information", "EF90CB8CAD1176B7", []),
        ("shelter-verification-form", "90C9EFEFC0294DE9", []),
        ("standards-2026-1-definitions", "A58EE9AA23DF05C1",
            ["CHAPTER I", "SECTION I-1", "SECTION I-2", "I-2 APPLICATION PROCESS", "I-2 EQUITABLY", "I-2 INTERIM PERIOD", "I-2 NON-MONETARY",
             "I-2 TANF", "I-2 TEMPORARY", "I-2 VENDOR", "I-2 VERIFY", "I-2 VOUCHER", "I-2 WORKFARE"]),
        ("standards-2026-2-office", "97DC954406186C86",
            ["CHAPTER II", "SECTION II-1", "SECTION II-2", "SECTION II-4", "SECTION II-5", "SECTION II-6", "SECTION II-7",
             "SECTION II-8", "SECTION II-9"]),
        ("standards-2026-3-applying", "1E368A488D5F5BF0",
            ["CHAPTER III", "SECTION III-1", "SECTION III-3", "SECTION III-5", "SECTION III-7", "SECTION III-11", "SECTION III-12"]),
        ("standards-2026-4-general", "ED323881A3D2C414", ["CHAPTER IV", "SECTION IV-30", "SECTION IV-33", "SECTION IV-34"]),
    ];

    [Fact]
    public void Check19_ClaudeIsGivenOnlyTheAgreedPassages() =>
        Assert.Equal(
            MayBeSent.Select(page => $"documents/{page.Page}.txt {page.Words} {string.Join(", ", page.Passages)}"),
            Material.PagesForClaude.OrderBy(page => page.Path, StringComparer.Ordinal).Select(page =>
                $"{page.Path} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Words(page.Text))))[..16]} "
                + string.Join(", ", page.Path.Contains("standards") ? Sections(page.Text).Keys.Where(key => key != "front pages") : [])));

    /// <summary>The passages on pages Claude never gets, as (page, words).</summary>
    static List<(string Page, string Words)> HeldPassages() =>
        [.. from page in Documents
            where !page.SendToClaude
            // The page of other help is one passage. On the others, an empty line starts a new one.
            from passage in page.Path == "documents/other-help.txt" ? [page.Text] : page.Text.Split("\n\n")
            select (page.Path["documents/".Length..], Words(passage))];

    static List<Dictionary<string, string>> HeldBackLog()
    {
        var log = File.ReadAllText(Path.Combine(Folder, "held-back.txt")).Replace("\r", "");
        return [.. from entry in log[..log.IndexOf("\n# RELEASED")].Split("\n\n")
                   let lines = entry.Split('\n').Where(line => line != "" && !line.StartsWith('#')).ToList()
                   where lines.Count > 0
                   select lines.Select(line => line.Split(':', 2)).ToDictionary(parts => parts[0], parts => parts[1].Trim())];
    }

    [Fact]
    public void Check19_TheHeldBackLogMatchesThePages()
    {
        string[] lines = ["Document", "Section", "Title", "Kept in", "Starts with", "Why", "Held since", "Decided by", "Feedback", "Decision"];
        var log = HeldBackLog();
        Assert.All(log, entry =>
        {
            Assert.Equal(lines, entry.Keys);
            Assert.All(lines[..8], line => Assert.NotEqual("", entry[line]));
            Assert.All(Material.PagesForClaude, page => Assert.DoesNotContain(entry["Starts with"], Words(page.Text)));
            // Roles, never names, because the file is public.
            Assert.Matches("^(The volunteer who builds the helper|The builder, to be careful|Trustee)", entry["Decided by"]);
        });

        var held = HeldPassages();
        Assert.All(held, passage =>
            Assert.Single(log, entry => entry["Kept in"] == passage.Page && passage.Words.StartsWith(entry["Starts with"], StringComparison.Ordinal)));
        Assert.Equal(held.Count, log.Count);
    }

    [Fact]
    public void Check19_ChecklistLeavesOutTwoContactsAndSaysSo()
    {
        Assert.Equal(19, Regex.Count(Text("checklist-2025-01"), "(?m)^● "));
        Assert.Equal(
            [Note + " one staff member's own email address is left out of this public copy. Please contact the township office at ta@wabashtownship79.in.gov instead.]"],
            Regex.Matches(Text("checklist-2025-01"), Regex.Escape(Note) + @"[^\]]*\]").Select(match => match.Value));
        Assert.Equal(
            [Note + " the trustee's texting number is left out of this public copy. In an emergency, do not wait for an email. Tell a staff member now. If you are in danger, call 911.]"],
            Regex.Matches(Text("checklist-2025-01-not-sent"), Regex.Escape(Note) + @"[^\]]*\]").Select(match => match.Value));

        // Whatever else is added to the material later, only the office's own number and addresses may be in it.
        Assert.All(Directory.GetFiles(Folder, "*", SearchOption.AllDirectories), file =>
        {
            var text = File.ReadAllText(file);
            Assert.All(Regex.Matches(text, @"(?<![\dA-Fa-f])\d{3}[-. ]\d{4}(?![\dA-Fa-f])"), match => Assert.Equal("497-3100", match.Value));
            Assert.All(Regex.Matches(text, @"[\w.+-]+@[\w.-]+\w"), match => Assert.Contains(match.Value,
                new[] { "ta@wabashtownship79.in.gov", "trustee@wabashtownship79.in.gov" }));
        });
    }

    [Fact]
    public void Check22_OtherHelpListsWhatTheTownshipLists()
    {
        var help = Documents.Single(file => file.Path == "documents/other-help.txt");
        Assert.All(["Lafayette Urban Ministry", "The Salvation Army of Lafayette", "Bauer Family Resources",
            "Area IV Agency on Aging & Community Action", "SNAP CRISIS FOOD ASSISTANCE"], entry => Assert.Contains(entry, help.Text));
        Assert.True(help.Info!.CopiedOn >= new DateOnly(2026, 12, 28));
    }

    [Fact]
    public void Check22_OtherHelpKeepsItsAddressesAndItsWarning()
    {
        var help = Text("other-help");
        Assert.All(
        [
            "https://client.lumserve.org/assistance-programs/financial-assistance/",
            "https://centralusa.salvationarmy.org/lafayette/meet-the-greatest-need/",
            "https://bauerfamilyresources.org/",
            "https://www.areaivagency.org/eap/",
            "https://drive.google.com/file/d/1qGpPorh2JbQuExnBxc8Scj3vhOBYZyDl/view?usp=drive_link",
            "https://drive.google.com/file/d/1wpd2B_xMVegDIYJE_HSSkvdlq-LHUEsZ/view?usp=drive_link",
        ], address => Assert.Contains(address, help));
        Assert.Contains(Note + " this part was written for the November 2025 government shutdown and last changed on November 6, 2025. "
            + "This help may no longer be offered. Ask staff before relying on it.]", help);
    }

    [Fact]
    public void Check19_NoReferToStaffTopicIsDropped()
    {
        Assert.Equal(
        [
            "Office hours", "Holidays", "Social Security numbers", "Accepted ID", "Work rules and who is excused", "Lump sums",
            "Late fees and past-due rent or mortgage", "Renting from a relative", "Fraud penalties", "How long a decision takes",
            "Heating and energy help", "Paying help back", "Emergency SNAP food help", "Filling in the form by hand",
            "Who or what to list", "Emergencies", "When documents are collected", "Kinds of help there are", "Immigration",
        ], Material.ReferToStaff.Select(topic => topic.Topic));

        // Asking why the form has a question is fine. Only a question about the person's own case goes to staff.
        string[] ordinary = ["Why does it ask about citizenship?", "Is everyone in the household a U.S. citizen?", "Can you help with this question?"];
        Assert.All(Material.ReferToStaff.SelectMany(topic => topic.Words), words => Assert.All(ordinary,
            question => Assert.DoesNotContain(words, question, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Run by hand, because one original holds contacts that stay out of this repository. Download the four PDFs named in
    /// versions.txt and turn each into text with "pdftotext -enc UTF-8 -table", as standards.txt, checklist.txt, shelter.txt
    /// and earnings.txt. Then set ORIGINALS to their folder and run this test alone. Page numbers, line breaks and how wide a gap is do not
    /// count. A space that is missing or added does.
    /// </summary>
    [Fact(Explicit = true)]
    public void Check19_CopiesMatchTheOriginals()
    {
        var originals = Environment.GetEnvironmentVariable("ORIGINALS") ?? throw new InvalidOperationException("Set ORIGINALS first.");
        string Original(string name) => string.Join('\n', File.ReadAllText(Path.Combine(originals, name + ".txt")).Replace("\r", "").Replace("\u200B", "")
            .Split('\f').Select(page => Regex.Replace(page.TrimEnd(), name == "standards" ? @"\n\s*\d{1,2}$" : "$^", "")));

        var copies = Documents.Where(file => file.Path.Contains("standards-2026"));
        var expected = Sections(Original("standards"));
        var actual = Sections(string.Join('\n', copies.Select(file => file.Text)));
        Assert.Empty(expected.Keys.Except(actual.Keys).Concat(actual.Keys.Except(expected.Keys)));
        Assert.All(expected, section => Assert.Equal(section.Value, actual[section.Key]));

        // J9: exactly these two pieces differ, and each only because of its note.
        var (address, number) = (0, 0);
        var checklist = Regex.Replace(Original("checklist"), @"[\w.]+@wabashtownship79\.in\.gov",
            found => found.Value is "ta@wabashtownship79.in.gov" or "trustee@wabashtownship79.in.gov" ? found.Value : $"<address {++address}>");
        checklist = Words(Regex.Replace(checklist, @"(?<=text him at )\d{3}-\d{3}-\d{4}", _ => $"<number {++number}>"));
        Assert.Equal((1, 1), (address, number));
        string WithoutNotes(string name) => Regex.Replace(Text(name), Regex.Escape(Note) + @"[^\]]*\]",
            note => note.Value.Contains("texting number") ? "<number 1>" : "<address 1>");
        // The sentences kept from Claude are on a page of their own. Each has to be in the original once, whole.
        foreach (var sentence in WithoutNotes("checklist-2025-01-not-sent").Split("\n\n").Select(Words))
        {
            Assert.Equal(2, checklist.Split(sentence).Length);
            checklist = Words(checklist.Replace(sentence, ""));
        }
        Assert.Equal(checklist, Words(WithoutNotes("checklist-2025-01")));

        Assert.Equal(Words(Original("shelter")), Words(Text("shelter-verification-form")));
        Assert.Equal(Words(Original("earnings")), Words(Text("request-for-earnings-information")));
        TestContext.Current.TestOutputHelper?.WriteLine($"Compared {expected.Count} pieces of the Standards, the checklist and two forms.");
    }

    /// <summary>The words with one space between them. A word or number broken after a hyphen at the end of a line is joined again.</summary>
    static string Words(string text) => Regex.Replace(Regex.Replace(text, @"(?<=\S)-[ \t]*\n\s*", "-"), @"\s+", " ").Trim();

    /// <summary>Every section, table and chapter heading, and each definition in I-2, on its own.</summary>
    static Dictionary<string, string> Sections(string text)
    {
        var sections = new Dictionary<string, string>();
        var key = "front pages";
        foreach (var line in text.Split('\n').Select(line => Regex.Replace(line, @"\s+", " ").Trim()))
        {
            // The contents page repeats every heading, each with a page number after it.
            var heading = Regex.Match(line, @"^(SECTION [IV]+-\d+|CHAPTER [IV]+(?= )|TABLE [A-F]|These standards are hereby adopted)(?!.*\s\d+$)");
            var definition = Regex.Match(line, @"^[A-Z][A-Z -]*[A-Z](?= (means|is|refers|shall|or|includes)\b)");
            if (heading.Success) key = heading.Value;
            else if (definition.Success) key = "I-2 " + definition.Value;
            sections[key] = sections.GetValueOrDefault(key) + line + "\n";
        }
        return sections.ToDictionary(section => section.Key, section => Words(section.Value));
    }

    static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Path.Exists(Path.Combine(folder.FullName, ".git"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Run this test inside the project's git folder.");
    }
}
