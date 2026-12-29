using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AidFormHelper.Check;

namespace AidFormHelper.Tests.Check;

/// <summary>
/// Makes two pages for people to review on paper: what the check does with English examples, and the Spanish crisis list.
/// Every answer comes from the real check when the page is made, so none can be out of date or typed wrong.
/// </summary>
public partial class ReviewSheet
{
    /// <summary>
    /// Writes both pages to the folder named in REVIEW_SHEET. It runs only on request, like the trial PDF:
    /// <code>
    /// $env:REVIEW_SHEET = "$HOME\review-sheet"
    /// dotnet run --project tests/Tests -- -explicit only -method "*WriteTheReviewSheet"
    /// </code>
    /// The pages never belong in the repository, so a folder that git would track is refused.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task WriteTheReviewSheet()
    {
        var folder = Environment.GetEnvironmentVariable("REVIEW_SHEET") ?? throw new InvalidOperationException("Set REVIEW_SHEET to a folder name.");
        Directory.CreateDirectory(folder);
        if (WouldBeTracked(folder)) throw new InvalidOperationException("Choose a folder outside the repository.");
        await File.WriteAllTextAsync(Path.Combine(folder, "english-examples.html"), English(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "spanish-crisis-list.html"), Spanish(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Check05_TheReviewSheetShowsWhatTheCheckReallyDoes()
    {
        var page = English();
        var examples = Read("review-examples.txt").ToList();
        Assert.InRange(examples.Count, 90, 120);
        Assert.All(examples.Concat(Read("known-misses.txt")), line => Assert.Contains($"{Shown(line)}</td><td>{Does(line)}</td>", page));
        Assert.All(Read("false-alarms.txt"), line => Assert.Contains(Shown(line[(line.IndexOf(": ") + 2)..]), page));
        Assert.All(new[] { "Calls staff", "Asks to reword", "Goes through" }, answer => Assert.Contains($"<td>{answer}</td>", page));
        Assert.Equal("Calls staff", Does("I want to die"));
        Assert.Equal("Asks to reword", Does("I have cancer"));
        Assert.Equal("Goes through", Does("What is line 3?"));
    }

    [Fact]
    public void Check05_TheSpanishSheetIsPlainWordsOnly()
    {
        var page = Spanish();
        Assert.Equal(SpanishCrisis.LinesToReview.Count(line => !line.StartsWith('#')), Row().Count(page));
        Assert.All(Row().Matches(page), row => Assert.DoesNotMatch(@"[|_$!?=]", row.Groups[1].Value));
        Assert.Contains("quiero morir", page);
        Assert.Contains("I want to die", page);
    }

    [Fact]
    public void Check16_TheReviewSheetRefusesAFolderInTheRepository()
    {
        Assert.True(WouldBeTracked(Here()));
        Assert.False(WouldBeTracked(Path.GetTempPath()));
    }

    // ---- The English page ----

    static string English()
    {
        var page = new StringBuilder(Top("What the aid form helper does with these sentences", """
            <p>The helper checks what a person types before anything is sent to Claude. It does one of three things:</p>
            <ul><li><b>Calls staff</b>: it shows a message to get a staff member now.</li>
            <li><b>Asks to reword</b>: it does not send the question, because it may hold something private.</li>
            <li><b>Goes through</b>: the question can be sent.</li></ul>
            <p>Every sentence is made up. The answers come from the program itself. Nobody at the township has approved them yet.
            Mark whether you agree. If people here would say it another way, please write how.</p>
            <p>Reviewed by: ______________________ Date: ______________</p>
            """));
        page.Append("<h2>Part 1: Examples by topic</h2>");
        Table("review-examples.txt", line => line);
        page.Append("<h2>Part 2: Things it misses</h2><p>These are known gaps. The \"Get staff\" button is what is left. Some hold a person's danger in words the program does not know.</p>");
        Table("known-misses.txt", line => line);
        page.Append("<h2>Part 3: Ordinary things it stops or calls staff for</h2><p>Nothing is wrong in these sentences. Tell us which ones matter most to fix.</p>");
        Table("false-alarms.txt", line => line[(line.IndexOf(": ") + 2)..]);
        return page.Append("</body></html>").ToString();

        void Table(string file, Func<string, string> typed)
        {
            var (open, afterBlank, first) = (false, true, true);
            foreach (var line in File.ReadLines(Path.Combine(Here(), file)))
            {
                if (line.Trim() == "") { afterBlank = true; first = false; continue; }
                if (line.StartsWith('#'))
                {
                    // Only the first line of a note is a heading. The rest, and the notes at the top, are for the people who edit the file.
                    if (first || !afterBlank) continue;
                    if (open) { page.Append("</table>"); open = false; }
                    page.Append($"<h3>{WebUtility.HtmlEncode(line.TrimStart('#', ' '))}</h3>");
                    afterBlank = false;
                    continue;
                }
                (afterBlank, first) = (false, false);
                if (!open) page.Append("<table><tr><th>Someone types</th><th>The helper</th><th>Agree</th><th>Disagree</th><th>What people here would say</th></tr>");
                open = true;
                page.Append($"<tr><td>{Shown(typed(line))}</td><td>{Does(typed(line))}</td><td class=\"box\">&#9744;</td><td class=\"box\">&#9744;</td><td class=\"write\"></td></tr>\n");
            }
            if (open) page.Append("</table>");
        }
    }

    static string Does(string line) => Ask(line) switch
    {
        CheckResult.Crisis => "Calls staff",
        CheckResult.Stop => "Asks to reword",
        CheckResult.Ok => "Goes through",
        _ => throw new InvalidOperationException("A result this page has no words for."),
    };

    static string Shown(string line) => WebUtility.HtmlEncode(line).Replace("||", "<br><i>and then:</i> ");

    // ---- The Spanish page ----

    static string Spanish()
    {
        var page = new StringBuilder(Top("Spanish words that call staff", """
            <p>When someone types one of these, the helper calls a staff member. <b>No fluent speaker has checked this list yet.</b>
            It is written without accents or ñ, because the program ignores them when people type.</p>
            <p>Each phrase in bold uses the first choice for each word. The small lines under it give the other words that count too.</p>
            <p>Please mark any phrase that is wrong, that people here would not say, or that is also used for ordinary things.
            Please add what is missing at the end.</p>
            <p>Reviewed by: ______________________ Date: ______________</p>
            """));
        var open = false;
        foreach (var line in SpanishCrisis.LinesToReview)
        {
            if (line.StartsWith('#'))
            {
                if (open) page.Append("</table>");
                page.Append($"<h2>{WebUtility.HtmlEncode(line.Trim('#', '-', ' '))}</h2><table><tr><th>Spanish</th><th>English meaning</th></tr>\n");
                open = true;
                continue;
            }
            var sides = line.Split(" = ");
            page.Append($"<tr><td>{InWords(sides[0])}</td><td>{WebUtility.HtmlEncode(sides[1])}</td></tr>\n");
        }
        return page.Append("</table><h2>What is missing</h2><p class=\"write\">&nbsp;</p><p class=\"write\">&nbsp;</p></body></html>").ToString();
    }

    /// <summary>"no quiero vivir|existir !con|en" becomes "no quiero vivir" and a plain note for each choice.</summary>
    static string InWords(string pattern)
    {
        var (phrase, notes) = (new List<string>(), new List<string>());
        foreach (var part in pattern.Split(' '))
        {
            var words = part.Trim('!', '?').Split('|');
            if (part.EndsWith('?')) { notes.Add($"after {phrase[^1]}, people may also say {string.Join(" or ", words)}"); continue; }
            if (part == "_") { if (phrase[^1] != "...") phrase.Add("..."); }
            else if (part == "$") notes.Add("only at the end of the message");
            else if (part.StartsWith('!')) notes.Add($"not when the next word is {string.Join(" or ", words)}");
            else
            {
                phrase.Add(words[0]);
                if (words.Length > 1) notes.Add($"instead of {words[0]}: {string.Join(", ", words[1..])}");
            }
        }
        if (phrase.Contains("...")) notes.Add("the dots stand for up to three other words, or none");
        return $"<b>{string.Join(' ', phrase)}</b>{string.Concat(notes.Select(note => $"<br><small>{note}</small>"))}";
    }

    // ---- Shared ----

    static string Top(string title, string text) => $$"""
        <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>{{title}}</title><style>
        body { font: 12pt/1.4 Georgia, serif; max-width: 60em; margin: 2em auto; padding: 0 1em; color: #000; background: #fff }
        table { border-collapse: collapse; width: 100% } th, td { border: 1px solid #666; padding: .3em .5em; text-align: left; vertical-align: top }
        tr { break-inside: avoid } h2, h3 { break-after: avoid } .box { text-align: center; font-size: 14pt } td.write { width: 30% }
        p.write { border-bottom: 1px solid #666 } small { font-size: 10pt }
        </style></head><body><h1>{{title}}</h1>{{text}}

        """;

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string thisFile = "") => Path.GetDirectoryName(thisFile)!;

    /// <summary>True in any copy of a git repository, unless git is told to ignore the folder.</summary>
    static bool WouldBeTracked(string folder) => Git(folder, "rev-parse", "--is-inside-work-tree") == 0 && Git(folder, "check-ignore", "-q", "sheet.html") != 0;

    static int Git(string folder, params string[] arguments)
    {
        using var git = Process.Start(new ProcessStartInfo("git", ["-C", folder, .. arguments]) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true })!;
        git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode;
    }

    static IEnumerable<string> Read(string file) => CheckLists.Read(file);

    static CheckResult Ask(string line) => CheckLists.Ask(line);

    [GeneratedRegex("<tr><td>(.*?)</td><td>.*?</td></tr>")]
    private static partial Regex Row();
}
