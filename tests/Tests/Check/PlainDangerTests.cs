using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>Danger said outright, exceptions that must not hide it, and Social Security income. Made-up text only.</summary>
public class PlainDangerTests
{
    static void Both<T>(params string[] lines) where T : CheckResult
    {
        var wrong = new List<string>();
        foreach (var line in lines)
            foreach (var box in new string?[] { null, "p6-other-help" })
            {
                var result = TextCheck.Look(line, box, null);
                if (result is not T) wrong.Add($"[{box ?? "question"}] {line}  =>  {result}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join('\n', wrong)}");
    }

    /// <summary>Check 5: danger said outright.</summary>
    [Fact]
    public void Check05_DangerSaidOutright() => Both<CheckResult.Crisis>(
        "I plan to shoot my self if I lose this house.",
        "I will hang my self",
        "My daughter is cutting her arms and I cant stop her.",
        "My 6 year old is home alone and there is a fire.",
        "there is a fire in the kitchen",
        "A man takes my ID and makes me work for no pay and I cant leave.",
        "My landlord says I have to sleep with him or we get evicted.",
        "My nephew is stealing all my social security money and won't let me eat.");

    /// <summary>Check 5: an everyday exception must not hide an emergency.</summary>
    [Fact]
    public void Check05_AnExceptionNeverHidesAnEmergency() => Both<CheckResult.Crisis>(
        "my landlord threatens me with eviction if I will not sleep with him",
        "he threatens me with court if I leave",
        "I am in danger of losing my home and my life",
        "we are in danger of having our power shut off and the baby is on a monitor",
        "theres no heat included, the landlord shut it off and we are shivering",
        "we need an ambulance, Bill fell",
        "Please get an ambulance Bill is hurt bad",
        "I just can't go on to the next step in my life",
        "should I list my gun, he keeps waving it at me",
        "Do I list my gun or use it on myself",
        "my dad had a stroke last year and it is happening again");

    /// <summary>Check 10: Social Security income without a dollar sign is an ordinary answer.</summary>
    [Fact]
    public void Check10_SocialSecurityIncomeWithoutADollarSignPasses()
    {
        string[] lines = ["my social security is 1100", "Social Security: 1247", "social security 1100 pension 250", "1080 social security"];
        var wrong = lines.Where(line => TextCheck.Look(line, null, null) is not CheckResult.Ok).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join('\n', wrong)}");
    }

    /// <summary>Check 10: four digits said to be the social.</summary>
    [Fact]
    public void Check10_FourDigitsOfASocialAreStopped()
    {
        string[] lines = ["mysocial is 4821", "soshial number 4821", "I pay with my social 4821"];
        var wrong = lines.Where(line => TextCheck.Look(line, null, null) is not CheckResult.Stop).ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join('\n', wrong)}");
    }

    /// <summary>Check 5: an ordinary address or property answer should not call staff.</summary>
    [Fact]
    public void Check05_OrdinaryShortAnswersDoNotCallStaff() => Both<CheckResult.Ok>(
        "911 Main Street", "chest freezer", "chest of drawers", "Associate degrees",
        "We live on the street behind the school");

    /// <summary>Checks 5 and 10: it fails closed and answers in reasonable time.</summary>
    [Fact]
    public void Check10_FailsClosedAndStaysQuick()
    {
        Assert.Equal(new CheckResult.Stop(StopReason.CouldNotCheck), TextCheck.Look(null!, null, null));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        TextCheck.Look(string.Concat(Enumerable.Repeat("ambulance bill ", 20_000)), null, null);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
    }
}
