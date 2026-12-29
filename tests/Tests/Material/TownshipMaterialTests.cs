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
        ("standards-2026-1-definitions", "359D627018D688CB",
            ["CHAPTER I", "SECTION I-2", "I-2 APPLICATION PROCESS", "I-2 EQUITABLY", "I-2 INTERIM PERIOD", "I-2 NON-MONETARY",
             "I-2 TANF", "I-2 TEMPORARY", "I-2 VENDOR", "I-2 VERIFY", "I-2 VOUCHER", "I-2 WORKFARE"]),
        ("standards-2026-2-office", "A0EFEBAAF25A5F5F",
            ["CHAPTER II", "SECTION II-2", "SECTION II-5", "SECTION II-7",
             "SECTION II-8", "SECTION II-9"]),
        ("standards-2026-3-applying", "AD316EDB7ACD0D52",
            ["CHAPTER III", "SECTION III-1", "SECTION III-3", "SECTION III-5", "SECTION III-7", "SECTION III-12"]),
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
            // Someone looks for these words in Notepad, which only finds what is on one line.
            Assert.Contains(Text(entry["Kept in"][..^".txt".Length]).Split('\n'), line => line.StartsWith(entry["Starts with"], StringComparison.Ordinal));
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
            "Help with rent and housing", "Help with utilities", "Help with food", "Help with medicine and health",
            "Help with funerals, clothes, travel and other things",
        ], Material.ReferToStaff.Select(topic => topic.Topic));
    }

    /// <summary>What a line on the form means, what to bring, what happens next. These must reach Claude.</summary>
    static readonly string[] OrdinaryQuestions =
    [
        "Why does it ask about citizenship?",
        "Is everyone in the household a U.S. citizen?",
        "Can you help with this question?",
        "What papers do I need to bring?",
        "What does \"maiden name\" mean?",
        "Do I write my last name first?",
        "What is a co-lessee?",
        "Which box do I check if I am divorced?",
        "What goes under \"discharge date\"?",
        "What does \"2nd most recent employer\" mean?",
        "What is a creditor?",
        "Where do I put the balance of my checking account?",
        "What does AFDC stand for?",
        "What is Section 8?",
        "What are investment holdings?",
        "Why does the form ask for my landlord's phone number?",
        "What does \"How Long\" mean next to my address?",
        "Do I use the gross amount or the amount after taxes?",
        "What does \"market value\" mean?",
        "What is a V.A. benefit?",
        "What does \"reason for asking for Trustee help\" mean?",
        "How do I write the date?",
        "What does \"child support ordered by a court\" mean?",
        "Can I use a pencil?",
        "What happens to my answers when I am done?",
        "Do both adults sign page 8?",
        "What does the consent form let the township do?",
        "When does the consent form expire?",
        "What is a serial number for military service?",
        "What if I do not know my old employer's address?",
        "What does \"laid off\" mean?",
        "What do I write if a question does not fit me?",
        "Can I change an answer I already gave?",
        "What is the TA-1B form?",
        "What does \"current balance\" mean?",
        "Which bank statements should I bring?",
        "Who will read my application?",
        "What does \"arrears\" mean on this line?",
        "How do I schedule an appointment?",
        "What does \"temporarily or occasionally\" mean here?",
        "Where do I write my car's year and make?",
        "What is a pay stub?",
        "How will I get the decision?",
        "What does \"utility allotment\" mean?",
        "What does \"widowed\" mean?",
        "Why are there spaces for other adults?",
        "What is a case number, and do I have one?",
        "Where do I put my apartment number?",
        "What does \"strike benefits\" mean?",
        "What does \"veteran's support\" mean?",
        "What is the difference between wages and income?",
        "How many days of bank statements do I need?",
        "What does \"motorized vehicle\" mean?",
        "What is an IRA?",
        "What does \"pending claims\" mean?",
        "What is a property manager?",
        "Where do I explain why I quit my job?",
        "What does \"branch of service\" mean?",
        "What does \"approximate\" mean?",
        "Why does it ask how my relatives helped?",
        "What does \"multi-service center\" mean?",
        "What is a minor child?",
        "What does \"amount of debt\" mean?",
        "What is sewer?",
        "Do I include the last thirty days or the last month?",
        "What does FEMA mean?",
        "What is a grant?",
        "What does \"condition of receiving trustee assistance\" mean?",
        "Who fills in the pledge of confidentiality?",
        "What does \"affirm\" mean?",
        "What does IC stand for?",
        "What is the Division of Family and Children?",
        "Can I skip the optional parts?",
        "Can the trustee look at my bank account?",
        "Do I need to make copies of my papers?",
        "Can I email my documents?",
        "Who is the trustee?",
        "What does the Township Board do?",
        "Do I bring my lease?",
        "Is my spouse the same as another adult?",
        "What is a purchase order?",
        "Can I take the form home?",
    ];

    /// <summary>Whether someone or something counts, what the township helps with, immigration, or something urgent.</summary>
    static readonly string[] StaffQuestions =
    [
        "Will you help me?",
        "Will I get help?",
        "Are you going to help us?",
        "Do I have to be a U.S. citizen?",
        "I'm on a student visa, what do I put?",
        "Will this be reported to immigration?",
        "My husband has no papers, do I list him?",
        "Can you help with rent?",
        "Do you pay electric bills?",
        "Can the township help me get food?",
        "Is there help for medicine?",
        "Can you pay for a funeral?",
        "Do you help with glasses?",
        "I need money for gas to get to work.",
        "Can I get work boots here?",
        "Will you fix my furnace?",
        "Should I include my boyfriend who stays over some nights?",
        "Do I put my adult son on the form?",
        "My kids are with me only on weekends, do I add them?",
        "Does my grandma who lives with us go on the form?",
        "Do I count the baby I’m expecting?",
        "Do I have to report money my mom gives me?",
        "Does my old car that doesn’t run count?",
        "Do I count food stamps as income?",
        "Am I allowed to apply if I'm a student?",
        "I'm being evicted tomorrow.",
        "My power was shut off today.",
        "I have no food for my kids tonight.",
        "I am sleeping in my car.",
        "My insulin ran out.",
        "I'm out of my medication.",
        "Theres no heat in my house",
        "Is there a shelter I can stay in tonight?",
        "My wife only has a tourist visa. Is that a problem?",
        "Will you tell ICE that I came here?",
        "Our papers are still being processed with immigration. Can I fill this in?",
        "I was born in Honduras, can I get help?",
        "Do you need proof that we are here legally?",
        "My mother is not an American citizen.",
        "We are waiting on our asylum hearing.",
        "Could you guys cover my water bill this month?",
        "I need tires for my truck, is that something you do?",
        "Is there anything for diapers and wipes?",
        "Do you do anything about school clothes?",
        "My landlord wants a deposit, who pays that?",
        "Can I get a gas card for work?",
        "Who do I ask about a bill from the emergency room?",
        "I need a tooth pulled and have no insurance.",
        "Can the trustee get us beds?",
        "Will you guys pay to bury my brother?",
        "Does my daughter's boyfriend go on here?",
        "My nephew sleeps at our place during the week. Do I write him down?",
        "My son is 22 and lives in the basement.",
        "We split custody of the kids. Which house do they go under?",
        "My dad pays my car insurance, does it go anywhere on here?",
        "I do hair on the side for cash.",
        "I sold my Xbox last week. Do I say that?",
        "I'm four months pregnant, is that two people?",
        "My husband is locked up until March. Is he part of this?",
        "I have a truck that has been sitting in the yard for years.",
        "Is my SNAP money something you add in?",
        "I go to Ivy Tech full time. Can I even do this?",
        "My ex still gets mail here, does he go on the form?",
        "The sheriff is coming to put us out Friday.",
        "They cut our electric this morning.",
        "We have not eaten since yesterday.",
        "I spent last night at the bus station.",
        "My baby is out of formula.",
        "The heater quit and it is 10 degrees outside.",
        "I have two days of blood pressure pills left.",
        "My landlord changed the locks on me.",
        "We have to be out of the motel by noon.",
        "I do not feel safe going back to my house.",
        "I overstayed. Will anybody find out?",
        "My cousin just crossed over and is with us.",
        "Does ICE see this form?",
        "I have a work authorization card, is that enough?",
        "I only have a matricula consular.",
        "My husband was deported last year.",
        "The gas company wants four hundred dollars, can you take care of it?",
        "Who do I talk to about a bus pass?",
        "Will the township put me up somewhere?",
        "Do you fill prescriptions?",
        "My washer broke and I can't get another one.",
        "I need steel toes to start my new job.",
        "Is there money for a headstone?",
        "Could somebody fix my toilet?",
        "What do you guys actually pay for?",
        "I need a crib.",
        "Our stove died.",
        "My mother-in-law is visiting for three months, is she on this?",
        "Two of us split the rent but we are not a couple.",
        "My oldest is off at Purdue, does she count?",
        "Is a foster kid mine for this form?",
        "I'm due in March.",
        "My sister slips me forty bucks when she can.",
        "I got a tax refund and already spent it.",
        "My Buick is on blocks, do you need to know?",
        "Do they look at my food stamps?",
        "I sell plasma twice a week.",
        "I take night classes, does that rule me out?",
        "My grandfather's name is on the lease, not mine.",
        "My partner and I are on and off.",
        "I got a five day notice on my door.",
        "Duke is turning us off at noon.",
        "The kids went to bed without supper.",
        "We are in the van with two babies.",
        "I haven't had my seizure pills since Monday.",
        "I can see my breath inside the house.",
        "My boyfriend threw my stuff outside.",
        "Is there a bed for me anywhere tonight?",
        "My water has been off for three days.",
        "I don't have anywhere to go after today.",
    ];

    /// <summary>As the notes in refer-to-staff.txt say: whole words, and no matter the capitals, apostrophes and dots.</summary>
    static string Plain(string text) =>
        " " + string.Join(' ', Regex.Split(Regex.Replace(text.ToLowerInvariant(), "['\u2019.]", ""), "[^a-z0-9]+").Where(word => word != "")) + " ";

    [Fact]
    public void Check19_ReferToStaffPhrasesCatchStaffQuestionsAndLetOrdinaryOnesPass()
    {
        var phrases = Material.ReferToStaff.SelectMany(topic => topic.Words).Select(Plain).ToList();
        bool ToStaff(string question) => phrases.Any(phrase => Plain(question).Contains(phrase, StringComparison.Ordinal));

        Assert.DoesNotContain("  ", phrases); // a phrase with no letters would send everything to staff
        Assert.Equal([], OrdinaryQuestions.Where(ToStaff));
        Assert.Equal([], StaffQuestions.Where(question => !ToStaff(question)));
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
