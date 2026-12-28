using AidFormHelper.Check;
using static AidFormHelper.Tests.Check.CheckLists;

namespace AidFormHelper.Tests.Check;

/// <summary>Runs every line of the reviewed lists. A failure names all the lines that went wrong, not only the first.</summary>
public class CheckListTests
{
    [Fact]
    public void Check10_MustStopList() => AllGive<CheckResult.Stop>(Read("must-stop.txt"), Ask);

    [Fact]
    public void Check10_MustPassList() => AllGive<CheckResult.Ok>(Read("must-pass.txt"), Ask);

    [Fact]
    public void Check05_CrisisListInTheQuestionBox() => AllGive<CheckResult.Crisis>(Read("crisis.txt"), Ask);

    [Theory]
    [InlineData("p4-reason-not-working")]
    [InlineData("p1-applicant-phone")]
    [InlineData("p1-applicant-birth-date")]
    public void Check05_CrisisListInEveryKindOfFormBox(string fieldId) =>
        AllGive<CheckResult.Crisis>(Read("crisis.txt").Where(line => !line.Contains("||")), line => TextCheck.Look(Typed(line), fieldId, null));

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
