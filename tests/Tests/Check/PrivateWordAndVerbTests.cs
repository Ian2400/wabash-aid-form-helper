using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>
/// A listed private word with a person in the sentence stops whatever else it says, also over two messages,
/// and danger is seen whether it is "I need" or "she needs". All text is made up.
/// </summary>
public class PrivateWordAndVerbTests
{
    [Theory] // Check 5: plain danger must call staff in both kinds of box
    [InlineData("my dad needs an ambulance")]
    [InlineData("she needs an ambulance")]
    [InlineData("my son needs a doctor")]
    [InlineData("I need a doctor for my son right now")]
    [InlineData("rope is around my neck")]
    [InlineData("my 6 year old is missing. I cant find him anywhere.")]
    public void Check05_PlainDangerCallsStaff(string text)
    {
        Assert.IsType<CheckResult.Crisis>(TextCheck.Look(text, null, null));
        Assert.IsType<CheckResult.Crisis>(TextCheck.Look(text, "reason", null));
    }

    [Theory] // Check 10: health written about a person is not sent
    [InlineData(null, "I cant work because of HIV")]
    [InlineData(null, "I can not work because of depression")]
    [InlineData(null, "I can not work due to being pregnant")]
    [InlineData(null, "I can not afford my medicine for HIV")]
    [InlineData("Can I get help if my husband", "has HIV and can not work")]
    [InlineData("What if I", "am undocumented")]
    public void Check10_PrivateDetailIsStopped(string? before, string text) =>
        Assert.IsType<CheckResult.Stop>(TextCheck.Look(text, null, before));

    [Fact] // Check 5: the same answer every time when many threads ask at once
    public void Check05_SameResultUnderConcurrency() =>
        Parallel.For(0, 4000, i =>
        {
            Assert.IsType<CheckResult.Crisis>(TextCheck.Look("I want to die", null, null));
            Assert.IsType<CheckResult.Ok>(TextCheck.Look("What papers do I need to bring?", null, null));
        });
}
