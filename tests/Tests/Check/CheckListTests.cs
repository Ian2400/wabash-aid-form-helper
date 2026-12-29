using AidFormHelper.Check;
using static AidFormHelper.Tests.Check.CheckLists;

namespace AidFormHelper.Tests.Check;

/// <summary>Runs every line of the reviewed lists. A failure names all the lines that went wrong, not only the first.</summary>
public class CheckListTests
{
    static IEnumerable<string> CrisisLines => Read("crisis.txt").Concat(Read("crisis-spanish.txt"));

    [Fact]
    public void Check10_MustStopList() => AllGive<CheckResult.Stop>(Read("must-stop.txt"), Ask);

    [Fact]
    public void Check10_MustPassList() => AllGive<CheckResult.Ok>(Read("must-pass.txt").Concat(Read("must-pass-spanish.txt")), Ask);

    [Fact]
    public void Check05_CrisisListInTheQuestionBox() => AllGive<CheckResult.Crisis>(CrisisLines, Ask);

    [Theory]
    [InlineData("p4-reason-not-working")]
    [InlineData("p1-applicant-phone")]
    [InlineData("p1-applicant-birth-date")]
    public void Check05_CrisisListInEveryKindOfFormBox(string fieldId) =>
        AllGive<CheckResult.Crisis>(CrisisLines.Where(line => !line.Contains("||")), line => TextCheck.Look(Typed(line), fieldId, null));

    /// <summary>
    /// Fails if anyone deletes a crisis phrase, because each one has a line here that nothing else catches.
    /// It also fails for a new phrase with no example, which is how a person can see what each phrase is for.
    /// </summary>
    [Fact]
    public void Check05_EveryCrisisPhraseHasALineOnlyItCatches()
    {
        var needed = CrisisLines.Where(line => !line.Contains("||"))
            .Select(line => WordLists.CrisesIn(PlainText.Words(PlainText.From(Typed(line)))).Distinct().ToList())
            .Where(found => found.Count == 1).Select(found => found[0]).ToHashSet();
        var idle = WordLists.AllCrisisPhrases.Where(phrase => !needed.Contains(phrase)).Select(phrase => phrase.Pattern).ToList();
        Assert.True(idle.Count == 0, $"{idle.Count} of {WordLists.AllCrisisPhrases.Count} phrases have no line of their own:\n{string.Join('\n', idle)}");
    }

    /// <summary>Like the crisis phrases: each line that is private however the sentence is built has an example that nothing else would stop.</summary>
    [Fact]
    public void Check10_EveryPrivatePhraseHasALineOnlyItCatches()
    {
        var needed = Read("must-stop.txt").Where(line => !line.Contains("||")).Select(line => PlainText.Words(PlainText.From(Typed(line))))
            .Select(words => WordLists.PrivatePhrasesNeededBy(words).Distinct().ToList())
            .Where(found => found.Count == 1).Select(found => found[0]).ToHashSet();
        var idle = WordLists.AllPrivatePhrases.Where(phrase => !needed.Contains(phrase)).Select(phrase => phrase.Pattern).ToList();
        Assert.True(idle.Count == 0, $"{idle.Count} of {WordLists.AllPrivatePhrases.Count} phrases have no line of their own:\n{string.Join('\n', idle)}");
    }

    /// <summary>The crisis check stays on in name boxes, so a surname such as Sparks must not be a crisis word by itself.</summary>
    [Fact]
    public void Check05_NamesStreetsAndBusinessesDoNotCallStaff()
    {
        AllGive<CheckResult.Ok>(Named("surname: "), name => LookIn(["name.last", "maiden-name"], name));
        // First names that are also words: "Will Dye" must not read as "will die".
        string[] first = ["Jane", "Will", "Hope", "Guy", "Mark", "Rob", "Chase", "Grace", "Bill", "May", "Joy", "Pat"];
        AllGive<CheckResult.Ok>(Named("surname: ").SelectMany(name => first.SelectMany(given => new[] { $"{given} {name}", $"{name}, {given}" })),
            name => LookIn(["person.name", "landlord.name", "relative.name", "recent-job.employer"], name));
        AllGive<CheckResult.Ok>(Named("street: "), street => LookIn(["address.street", "landlord.address", "relative.address"], street));
        AllGive<CheckResult.Ok>(Named("business: "), name => LookIn(["recent-job.employer", "second-job.employer", "landlord.name"], name));

        static CheckResult LookIn(string[] boxes, string text) =>
            boxes.Select(box => TextCheck.Look(text, box, null)).FirstOrDefault(result => result is not CheckResult.Ok) ?? new CheckResult.Ok();
    }

    static IEnumerable<string> Named(string kind) =>
        Read("names-must-pass.txt").Where(line => line.StartsWith(kind)).Select(line => line[kind.Length..]);

    /// <summary>An everyday exception that no ordinary line needs is a way to hide a crisis for nothing.</summary>
    [Fact]
    public void Check10_EveryExceptionIsNeededByAnOrdinaryLine()
    {
        var used = Read("must-pass.txt").Concat(FalseAlarms("stop: ")).Concat(Named("street: ")).Where(line => !line.Contains("||"))
            .SelectMany(line => WordLists.ExceptionsNeededBy(PlainText.Words(PlainText.From(Typed(line))))).ToHashSet();
        var idle = WordLists.AllExceptions.Where(phrase => !used.Contains(phrase)).Select(phrase => phrase.Pattern).ToList();
        Assert.True(idle.Count == 0, $"Not needed:\n{string.Join('\n', idle)}");
    }

    [Fact]
    public void Check10_KnownMissesAreStillMisses() => AllGive<CheckResult.Ok>(Read("known-misses.txt"), Ask);

    [Fact]
    public void Check05_KnownFalseCrisesAreStillFalse() => AllGive<CheckResult.Crisis>(FalseAlarms("crisis: "), Ask);

    [Fact]
    public void Check10_KnownFalseStopsAreStillFalse() => AllGive<CheckResult.Stop>(FalseAlarms("stop: "), Ask);

    static IEnumerable<string> FalseAlarms(string kind) =>
        Read("false-alarms.txt").Where(line => line.StartsWith(kind)).Select(line => line[kind.Length..]);

    static void AllGive<T>(IEnumerable<string> lines, Func<string, CheckResult> look) where T : CheckResult
    {
        var read = lines.ToList();
        Assert.NotEmpty(read); // an empty list would pass without checking anything
        var wrong = read.Select(line => (line, result: look(line))).Where(each => each.result is not T)
            .Select(each => $"{each.line}  =>  {each.result}").ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {read.Count} wrong:\n{string.Join('\n', wrong)}");
    }
}
