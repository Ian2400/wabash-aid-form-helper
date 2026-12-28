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

    [Fact]
    public void Check19_LimitsAndRulesOnWhoGetsHelpAreNotForClaude()
    {
        string[] heldBack =
        [
            "SECTION III-4.", "SECTION III-6.", "SECTION III-8.", "SECTION III-9.", "SECTION III-10.", "SECTION III-13.",
            "SECTION III-16.", "SECTION III-17.", "SECTION III-21.", "SECTION III-22.", "SECTION III-23.",
            .. Enumerable.Range(1, 31).Except([6, 30]).Select(n => $"SECTION IV-{n}."),
            "TABLE A. INCOME\n", "TABLE B. MAXIMUM", "TABLE C. FOOD", "TABLE D. HOUSEHOLD", "TABLE E. BURIAL", "TABLE F. ALLOWABLE",
            "INDIGENT means", "JUST CAUSE FIRING is", "WASTED RESOURCES means",
        ];
        var sent = Material.PagesForClaude.Where(page => !page.Path.Contains("contents")).ToList();
        var kept = string.Join("\n", Documents.Where(file => !file.SendToClaude).Select(file => file.Text + "\n"));
        Assert.NotEmpty(sent);
        Assert.All(heldBack, heading =>
        {
            Assert.Contains(heading, kept);
            Assert.All(sent, page => Assert.DoesNotContain(heading, page.Text));
        });

        // The only dollar amount Claude is given is the price of a paper copy of the Standards.
        Assert.Equal(["$3.50"], Material.PagesForClaude.SelectMany(page => Regex.Matches(page.Text, @"\$ ?\d[\d,.]*\d").Select(match => match.Value)));
        Assert.False(Documents.Single(file => file.Path == "documents/other-help.txt").SendToClaude);
    }

    [Fact]
    public void Check19_ChecklistLeavesOutTwoContactsAndSaysSo()
    {
        var checklist = Text("checklist-2025-01");
        Assert.Equal(19, Regex.Count(checklist, "(?m)^● "));
        Assert.Equal(2, Regex.Count(checklist, Regex.Escape(Note)));
        Assert.Equal(2, Regex.Count(checklist, @"instead\.\]"));

        // Whatever else is added to the material later, only the office's own number and addresses may be in it.
        Assert.All(Documents, file =>
        {
            Assert.All(Regex.Matches(file.Text, @"\d{3}[-. ]\d{4}(?!\d)"), match => Assert.Equal("497-3100", match.Value));
            Assert.All(Regex.Matches(file.Text, @"[\w.+-]+@[\w.-]+\w"), match => Assert.Contains(match.Value,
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
    public void Check19_NoWordingThatRefusesHelpIsForClaude()
    {
        // The test above looks for headings. This one notices rule text moved under another heading.
        string[] bars = ["Denial up to", "cannot exceed", "must be liquidated", "four hundred dollars", "being denied future"];
        var kept = string.Join("\n", Documents.Where(file => !file.SendToClaude).Select(file => file.Text));
        Assert.All(bars, bar =>
        {
            Assert.Contains(bar, kept);
            Assert.All(Material.PagesForClaude, page => Assert.DoesNotContain(bar, page.Text));
        });
    }

    [Fact]
    public void Check19_TheTwoAddedNotesSayOnlyWhatWasRuled()
    {
        const string rest = " is left out of this public copy. Please contact the township office at ta@wabashtownship79.in.gov instead.]";
        Assert.Equal(
            [Note + " one staff member's own email address" + rest, Note + " the trustee's texting number" + rest],
            Regex.Matches(Text("checklist-2025-01"), Regex.Escape(Note) + @"[^\]]*\]").Select(match => match.Value));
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
        Assert.Contains("November 6, 2025. Ask staff whether it still applies.]", help);
    }

    [Fact]
    public void Check19_NoReferToStaffTopicIsDropped()
    {
        Assert.Equal(
        [
            "Office hours", "Holidays", "Social Security numbers", "Accepted ID", "Work rules and who is excused", "Lump sums",
            "Late fees and past-due rent or mortgage", "Renting from a relative", "Fraud penalties", "How long a decision takes",
            "Heating and energy help", "Paying help back", "Emergency SNAP food help", "Filling in the form by hand",
        ], Material.ReferToStaff.Select(topic => topic.Topic));
    }

    /// <summary>
    /// Run by hand, because one original holds contacts that stay out of this repository. Download the four PDFs named in
    /// versions.txt and turn each into text with "pdftotext -enc UTF-8 -table", as standards.txt, checklist.txt, shelter.txt
    /// and earnings.txt. Then set ORIGINALS to their folder and run this test alone. Only spaces and page numbers are ignored.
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
            found => found.Value is "ta@wabashtownship79.in.gov" or "trustee@wabashtownship79.in.gov" ? found.Value : $"<{++address}>");
        checklist = Regex.Replace(checklist, @"(?<=text him at )\d{3}-\d{3}-\d{4}", _ => $"<{++number}>");
        Assert.Equal((1, 1), (address, number));
        Assert.Equal(Squeeze(checklist), Squeeze(Regex.Replace(Text("checklist-2025-01"), Regex.Escape(Note) + @"[^\]]*\]", "<1>")));

        Assert.Equal(Squeeze(Original("shelter")), Squeeze(Text("shelter-verification-form")));
        Assert.Equal(Squeeze(Original("earnings")), Squeeze(Text("request-for-earnings-information")));
        TestContext.Current.TestOutputHelper?.WriteLine($"Compared {expected.Count} pieces of the Standards, the checklist and two forms.");
    }

    static string Squeeze(string text) => Regex.Replace(text, @"\s+", "");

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
            sections[key] = sections.GetValueOrDefault(key) + Squeeze(line);
        }
        return sections;
    }

    static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Path.Exists(Path.Combine(folder.FullName, ".git"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Run this test inside the project's git folder.");
    }
}
