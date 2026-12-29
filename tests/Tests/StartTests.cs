using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace AidFormHelper.Tests;

/// <summary>Takes over the placeholder first page.</summary>
sealed class OpenTestPart : IHelperPart
{
    public bool StaffOnly => false;

    public void AddPages(WebApplication app)
    {
        app.MapGet("/", () => "test part");
        app.MapPost("/", () => "posted");
        app.MapGet("/fails", string () => throw new InvalidOperationException("Testy McSample 000-12-3456"));
        app.MapGet("/fails-halfway", async (HttpResponse response) =>
        {
            await response.WriteAsync("half a page");
            await response.Body.FlushAsync();
            throw new InvalidOperationException("Testy McSample");
        });
    }
}

sealed class StaffTestPart : IHelperPart
{
    public bool StaffOnly => true;

    public void AddPages(WebApplication app) => app.MapGet("/staff-test", () => "staff");
}

sealed class BrokenPart : IHelperPart
{
    public BrokenPart() => throw new FormatException("Testy McSample");

    public bool StaffOnly => false;

    public void AddPages(WebApplication app) { }
}

public class StartTests
{
    static readonly IHelperPart[] TestParts = [new OpenTestPart(), new StaffTestPart()];

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    static HttpClient NewWindow() => new(new SocketsHttpHandler { UseProxy = false });

    static async Task<HttpStatusCode> Get(HttpClient window, string address) =>
        (await window.GetAsync(address, Stop)).StatusCode;

    [Fact]
    public async Task Start_ThePlaceholderGivesWayToAPartWithTheFirstPage()
    {
        await using var alone = await Helper.StartAsync([new PlaceholderPart()]);
        using var window = NewWindow();
        Assert.Contains("Do not use it for a real application", await window.GetStringAsync(alone.OpeningAddress, Stop));

        await using var withPart = await Helper.StartAsync([new PlaceholderPart(), new OpenTestPart()]);
        Assert.Equal("test part", await window.GetStringAsync(withPart.OpeningAddress, Stop));
    }

    [Fact]
    public async Task Start_TheProgramFindsItsOwnParts()
    {
        var found = Helper.FindParts([typeof(StartTests), typeof(IHelperPart), typeof(StaffTestPart), typeof(OpenTestPart)]);
        Assert.Equal([typeof(OpenTestPart), typeof(StaffTestPart)], found.Select(part => part.GetType()));

        // Whichever part has the first page, there is one only if the program found it.
        await using var helper = await Helper.StartAsync();
        using var window = NewWindow();
        Assert.Equal(HttpStatusCode.OK, await Get(window, helper.OpeningAddress));
    }

    [Fact]
    public async Task Check16_LocalOnly_OnlyTheOpenedWindowGetsIn()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var opened = NewWindow();
        using var other = NewWindow();

        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, helper.Address));
        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, helper.Address + "/open"));
        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, helper.Address + "/open?key=wrong"));

        Assert.Equal(HttpStatusCode.OK, await Get(opened, helper.OpeningAddress));
        var reply = await opened.GetAsync(helper.Address, Stop);
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        Assert.True(reply.Headers.CacheControl!.NoStore);

        // The address works once, so copying it into another window does not help.
        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, helper.OpeningAddress));
        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, helper.Address));
    }

    [Fact]
    public async Task Check16_LocalOnly_TwoWindowsRacingWithOneKeyCannotBothWin()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            using var window = NewWindow();
            return await Get(window, helper.OpeningAddress);
        }));
        Assert.Single(results, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Check16_LocalOnly_TheCookieIsHiddenFromScriptsAndOtherSites()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var window = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });
        var reply = await window.GetAsync(helper.OpeningAddress, Stop);

        var cookie = Assert.Single(reply.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.DoesNotContain("expires", cookie); // gone when the browser closes
        Assert.DoesNotContain("max-age", cookie);
        Assert.Equal("/", reply.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("attacker.example", null)]
    [InlineData("localhost", null)]
    [InlineData(null, "http://attacker.example")]
    [InlineData(null, "http://127.0.0.1:1")]
    [InlineData(null, "null")]
    [InlineData("127.0.0.1.", null)]
    [InlineData("[::1]", null)]
    [InlineData("127.1", null)]
    [InlineData(null, "https://127.0.0.1")]
    [InlineData(null, "http://localhost")]
    public async Task Check16_LocalOnly_PagesElsewhereAreRefusedEvenWithTheCookie(string? host, string? origin)
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var window = NewWindow();
        Assert.Equal(HttpStatusCode.OK, await Get(window, helper.OpeningAddress));

        async Task<HttpStatusCode> Post(string? fromHost, string? fromOrigin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, helper.Address);
            if (fromHost is not null) request.Headers.Host = $"{fromHost}:{new Uri(helper.Address).Port}";
            if (fromOrigin is not null) request.Headers.Add("Origin", fromOrigin);
            return (await window.SendAsync(request, Stop)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Post(null, helper.Address));
        Assert.Equal(HttpStatusCode.Forbidden, await Post(host, origin));
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    [InlineData("POST")]
    public async Task Check16_LocalOnly_OnlyAGetUsesTheKey(string method)
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var other = NewWindow();
        using var request = new HttpRequestMessage(new HttpMethod(method), helper.OpeningAddress);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.SendAsync(request, Stop)).StatusCode);

        using var window = NewWindow();
        Assert.Equal(HttpStatusCode.OK, await Get(window, helper.OpeningAddress));
    }

    [Fact]
    public async Task Check16_LocalOnly_OtherComputersCannotConnect()
    {
        // A common way to open a web program to the network. It must have no effect here.
        Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://0.0.0.0:0");
        Environment.SetEnvironmentVariable("Kestrel__Endpoints__Other__Url", "http://0.0.0.0:0");
        try
        {
            await using var helper = await Helper.StartAsync(TestParts);
            var port = new Uri(helper.Address).Port;

            var listening = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(l => l.Port == port);
            Assert.Equal(IPAddress.Loopback, Assert.Single(listening).Address);

            // This computer's own network addresses are the ones other computers would use.
            foreach (var address in (await Dns.GetHostAddressesAsync(Dns.GetHostName(), Stop)).Where(a => !IPAddress.IsLoopback(a)))
            {
                using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                await Assert.ThrowsAsync<SocketException>(() => socket.ConnectAsync(address, port, Stop).AsTask());
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
            Environment.SetEnvironmentVariable("Kestrel__Endpoints__Other__Url", null);
        }
    }

    [Fact]
    public async Task Start_FilesInWwwrootAreServedOnlyBehindTheDoor()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        var file = helper.Address + "/about.txt";
        using var opened = NewWindow();
        using var other = NewWindow();
        await Get(opened, helper.OpeningAddress);

        var reply = await opened.GetAsync(file, Stop);
        Assert.Contains("never put staff-only", await reply.Content.ReadAsStringAsync(Stop));
        Assert.True(reply.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.Forbidden, await Get(other, file));
    }

    [Fact]
    public async Task Start_RefusalsAndFailuresShowAnAccessiblePageWithEveryProtection()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var opened = NewWindow();
        using var other = NewWindow();
        await Get(opened, helper.OpeningAddress);

        foreach (var (reply, status, title) in new[]
        {
            (await other.GetAsync(helper.Address, Stop), HttpStatusCode.Forbidden, "Page not available"),
            (await opened.GetAsync(helper.Address + "/fails", Stop), HttpStatusCode.InternalServerError, "Something went wrong"),
        })
        {
            Assert.Equal(status, reply.StatusCode);
            Assert.Equal("text/html", reply.Content.Headers.ContentType!.MediaType);
            Assert.True(reply.Headers.CacheControl!.NoStore);
            Assert.Equal("nosniff", Assert.Single(reply.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("same-origin", Assert.Single(reply.Headers.GetValues("Referrer-Policy")));
            Assert.Equal("frame-ancestors 'self'", Assert.Single(reply.Headers.GetValues("Content-Security-Policy")));

            var page = await reply.Content.ReadAsStringAsync(Stop);
            Assert.Contains("<html lang=\"en\">", page);
            Assert.Contains($"<title>{title}", page);
            Assert.Matches("(?s)<main>.*ask a staff member.*</main>", page);
            Assert.DoesNotContain("McSample", page);
        }
    }

    /// <summary>A console someone has paused, for example by clicking in it: whoever writes to it waits.</summary>
    sealed class PausedConsole : StringWriter
    {
        public ManualResetEventSlim Resumed { get; } = new();

        public ManualResetEventSlim Written { get; } = new();

        public override void WriteLine(string? value)
        {
            Resumed.Wait();
            base.WriteLine(value);
            Written.Set();
        }
    }

    [Fact]
    public async Task Start_APageFailureReachesThePersonFirstAndIsLoggedByTypeOnly()
    {
        var before = Console.Error;
        var log = new PausedConsole();
        Console.SetError(log);
        try
        {
            await using var helper = await Helper.StartAsync(TestParts);
            using var window = NewWindow();
            window.Timeout = TimeSpan.FromSeconds(5);
            await Get(window, helper.OpeningAddress);
            try
            {
                var reply = await window.GetAsync(helper.Address + "/fails", Stop);
                Assert.Contains("ask a staff member", await reply.Content.ReadAsStringAsync(Stop));
            }
            finally
            {
                log.Resumed.Set();
            }
            Assert.True(log.Written.Wait(TimeSpan.FromSeconds(5), Stop));
        }
        finally
        {
            Console.SetError(before);
        }
        Assert.Contains("A page failed: InvalidOperationException", log.ToString());
        Assert.DoesNotContain("McSample", log.ToString());
    }

    [Fact]
    public async Task Start_APageThatFailsHalfwayNeverLooksFinished()
    {
        await using var helper = await Helper.StartAsync(TestParts);
        using var window = NewWindow();
        await Get(window, helper.OpeningAddress);
        await Assert.ThrowsAsync<HttpRequestException>(() => window.GetStringAsync(helper.Address + "/fails-halfway", Stop));
    }

    [Fact]
    public async Task Start_APartThatCannotBeMadeIsReportedByItsOwnError()
    {
        var (result, shown, _) = await Run([], () => Helper.StartAsync(Helper.FindParts([typeof(BrokenPart)])));
        Assert.Equal(1, result);
        Assert.Contains("(FormatException)", shown);
    }

    static async Task<(int Result, string Shown, int Waits)> Run(
        string[] args, Func<Task<Helper>> start, Action<string>? openWindow = null)
    {
        using var console = new StringWriter();
        var waits = 0;
        var result = await Program.RunAsync(args, start, openWindow ?? (_ => { }), console, () => waits++);
        return (result, console.ToString(), waits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_AFailureToStartIsOnePlainSentence(bool noBrowser)
    {
        var (result, shown, waits) = await Run(noBrowser ? ["--no-browser"] : [],
            () => throw new InvalidOperationException("Testy McSample"));

        Assert.Equal(1, result);
        Assert.Equal(noBrowser ? 0 : 1, waits); // stays readable after a double-click, never holds up a script
        Assert.StartsWith("The form helper could not start", Assert.Single(shown.Split('\n', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Contains("InvalidOperationException", shown);
        Assert.DoesNotContain("McSample", shown);
    }

    [Fact]
    public async Task Start_AMissingEdgeIsOnePlainSentence()
    {
        var (result, shown, waits) = await Run([], () => Helper.StartAsync(TestParts),
            _ => throw new System.ComponentModel.Win32Exception(2, "msedge.exe not found"));

        Assert.Equal((1, 1), (result, waits));
        Assert.StartsWith("The form helper could not open Microsoft Edge", Assert.Single(shown.Split('\n', StringSplitOptions.RemoveEmptyEntries)));
        Assert.DoesNotContain("msedge.exe", shown);
    }

    [Fact]
    public async Task Check26_StaffPagesHidden()
    {
        var folder = Directory.CreateTempSubdirectory("helper-test-");
        try
        {
            async Task<(HttpStatusCode Open, HttpStatusCode Staff)> Visit(string materialFolder)
            {
                await using var helper = await Helper.StartAsync(TestParts, materialFolder);
                using var window = NewWindow();
                return (await Get(window, helper.OpeningAddress), await Get(window, helper.Address + "/staff-test"));
            }

            var shown = (HttpStatusCode.OK, HttpStatusCode.OK);
            var hidden = (HttpStatusCode.OK, HttpStatusCode.NotFound);

            Assert.Equal(hidden, await Visit(folder.FullName)); // empty
            var missing = Path.Combine(folder.FullName, "missing");
            Assert.Equal(hidden, await Visit(missing));
            Assert.False(Directory.Exists(missing));

            var inner = folder.CreateSubdirectory("documents");
            var file = new FileInfo(Path.Combine(inner.FullName, "approved.txt"));
            File.WriteAllText(file.FullName, "approved words");
            var written = new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc);
            file.LastWriteTimeUtc = written;
            Assert.Equal(hidden, await Visit(file.FullName)); // a file where the folder should be

            Assert.Equal(shown, await Visit(folder.FullName));
            // The access check changed nothing and left nothing behind.
            Assert.Equal(["approved.txt", "documents"],
                folder.GetFileSystemInfos("*", SearchOption.AllDirectories).Select(item => item.Name).Order());
            Assert.Equal("approved words", File.ReadAllText(file.FullName));
            file.Refresh();
            Assert.Equal(written, file.LastWriteTimeUtc);

            // Someone has it open in a program that lets nobody else write.
            using (file.Open(FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Equal(hidden, await Visit(folder.FullName));

            // Each way of holding back one right from this same Windows account.
            var me = WindowsIdentity.GetCurrent().User!;
            foreach (var held in new[] { FileSystemRights.WriteData, FileSystemRights.Delete })
            {
                // Windows also allows deleting a file through its folder, so that way is closed as well.
                using var fileRule = Deny(file, held, me);
                using var folderRule = Deny(inner, FileSystemRights.DeleteSubdirectoriesAndFiles, me);
                Assert.Equal(hidden, await Visit(folder.FullName));
            }
            using (Deny(inner, FileSystemRights.CreateFiles, me))
                Assert.Equal(hidden, await Visit(folder.FullName));

            var tucked = new FileInfo(Path.Combine(folder.FullName, "tucked-away.txt"));
            File.WriteAllText(tucked.FullName, "approved words");
            Assert.Equal(shown, await Visit(folder.FullName));

            // A folder this account cannot look into might hold files it cannot change, whatever else it can change.
            using (Deny(inner, FileSystemRights.ListDirectory, me))
                Assert.Equal(hidden, await Visit(folder.FullName));

            tucked.Attributes = FileAttributes.Hidden | FileAttributes.ReadOnly;
            Assert.Equal(hidden, await Visit(folder.FullName));
            tucked.Attributes = FileAttributes.Normal;
            tucked.Delete();

            Assert.Equal(shown, await Visit(folder.FullName)); // every rule above was taken away again
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Check26_StaffPagesShown_WhenALinkInTheMaterialLeadsBackOrElsewhere()
    {
        var place = Directory.CreateTempSubdirectory("helper-test-");
        var links = new List<string>();
        string Link(string link, DirectoryInfo target)
        {
            Cmd($"mklink /J \"{link}\" \"{target.FullName}\"");
            links.Add(link);
            return link;
        }

        try
        {
            async Task<HttpStatusCode> StaffPage(string materialFolder)
            {
                await using var helper = await Helper.StartAsync(TestParts, materialFolder);
                using var window = NewWindow();
                Assert.Equal(HttpStatusCode.OK, await Get(window, helper.OpeningAddress));
                return await Get(window, helper.Address + "/staff-test");
            }

            var me = WindowsIdentity.GetCurrent().User!;
            var material = place.CreateSubdirectory("material");
            var inner = material.CreateSubdirectory("documents");
            File.WriteAllText(Path.Combine(inner.FullName, "approved.txt"), "approved words");

            // One link leads back into the folder and never ends. The other leads to a file this account cannot change.
            var elsewhere = place.CreateSubdirectory("elsewhere");
            var outside = new FileInfo(Path.Combine(elsewhere.FullName, "outside.txt"));
            File.WriteAllText(outside.FullName, "not material");
            var loop = Link(Path.Combine(inner.FullName, "loop"), material);
            Link(Path.Combine(material.FullName, "away"), elsewhere);
            using (Deny(outside, FileSystemRights.WriteData, me))
                Assert.Equal(HttpStatusCode.OK, await StaffPage(material.FullName));
            Assert.Equal(["approved.txt", "loop"], inner.GetFileSystemInfos().Select(entry => entry.Name).Order());

            // The visit account may change nothing, and a link must not help it.
            using (Deny(inner, FileSystemRights.CreateFiles, me))
                Assert.Equal(HttpStatusCode.NotFound, await StaffPage(material.FullName));
            using (Deny(new FileInfo(Path.Combine(inner.FullName, "approved.txt")), FileSystemRights.WriteData, me))
                Assert.Equal(HttpStatusCode.NotFound, await StaffPage(material.FullName));

            // Nothing but a link is no material, even if this account may change what it leads to.
            var onlyLink = place.CreateSubdirectory("only-link");
            Link(Path.Combine(onlyLink.FullName, "documents"), elsewhere);
            Assert.Equal(HttpStatusCode.NotFound, await StaffPage(onlyLink.FullName));

            // The material folder is itself a link, so what it holds cannot be judged.
            var asLink = Link(Path.Combine(place.FullName, "as-link"), elsewhere);
            Assert.Equal(HttpStatusCode.NotFound, await StaffPage(asLink));

            // A link this account may not take away. Windows also allows that through the folder, so both ways are closed.
            using (Deny(inner, FileSystemRights.DeleteSubdirectoriesAndFiles, me))
            {
                Assert.Equal(HttpStatusCode.OK, await StaffPage(material.FullName));
                Cmd($"icacls \"{loop}\" /deny *{me}:(D) /L");
                try
                {
                    Assert.Equal(HttpStatusCode.NotFound, await StaffPage(material.FullName));
                }
                finally
                {
                    Cmd($"icacls \"{loop}\" /reset /L");
                }
            }
        }
        finally
        {
            links.ForEach(Directory.Delete); // the links only, first, because .NET cannot remove a folder that holds one
            place.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Check26_StaffPagesHidden_WhenTheOnlyFileIsALink()
    {
        var place = Directory.CreateTempSubdirectory("helper-test-");
        try
        {
            async Task<HttpStatusCode> StaffPage()
            {
                await using var helper = await Helper.StartAsync(TestParts, Path.Combine(place.FullName, "material"));
                using var window = NewWindow();
                await Get(window, helper.OpeningAddress);
                return await Get(window, helper.Address + "/staff-test");
            }

            var material = place.CreateSubdirectory("material");
            var outside = new FileInfo(Path.Combine(place.FullName, "outside.txt"));
            File.WriteAllText(outside.FullName, "not material");
            try
            {
                File.CreateSymbolicLink(Path.Combine(material.FullName, "link.txt"), outside.FullName);
            }
            catch (IOException)
            {
                Assert.Skip("This Windows account may not make links to files.");
            }

            Assert.Equal(HttpStatusCode.NotFound, await StaffPage());

            // With a real file beside it, only the link itself has to be changeable, not the file it leads to.
            File.WriteAllText(Path.Combine(material.FullName, "approved.txt"), "approved words");
            using (Deny(outside, FileSystemRights.WriteData, WindowsIdentity.GetCurrent().User!))
                Assert.Equal(HttpStatusCode.OK, await StaffPage());
        }
        finally
        {
            place.Delete(recursive: true);
        }
    }

    /// <summary>Windows' own commands, for what .NET cannot do: links that need no special rights, and rights on a link itself.</summary>
    static void Cmd(string command)
    {
        using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c {command}")
        {
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        })!;
        run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        Assert.Equal(0, run.ExitCode);
    }

    /// <summary>
    /// What Windows often gives ordinary accounts in a new folder: add files and do anything with one's own,
    /// but only read what others put there.
    /// </summary>
    [Fact]
    public async Task Check26_StaffPagesHidden_FromAnAccountThatCanOnlyAddFiles()
    {
        var folder = Directory.CreateTempSubdirectory("helper-test-");
        var file = new FileInfo(Path.Combine(folder.FullName, "approved.txt"));
        File.WriteAllText(file.FullName, "approved words");
        var me = WindowsIdentity.GetCurrent().User!;
        var addOnly = new DirectorySecurity();
        addOnly.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        addOnly.AddAccessRule(new(me, FileSystemRights.ReadAndExecute | FileSystemRights.CreateFiles, AccessControlType.Allow));
        addOnly.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null), FileSystemRights.FullControl,
            InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit, PropagationFlags.InheritOnly, AccessControlType.Allow));
        var readOnly = new FileSecurity();
        readOnly.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        readOnly.AddAccessRule(new(me, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        var (folderBefore, fileBefore) = (folder.GetAccessControl(), file.GetAccessControl());
        try
        {
            file.SetAccessControl(readOnly);
            folder.SetAccessControl(addOnly);

            // This account really can add a file, change it and delete it.
            var own = Path.Combine(folder.FullName, "own.txt");
            File.WriteAllText(own, "mine");
            File.AppendAllText(own, " still");
            File.Delete(own);

            await using var helper = await Helper.StartAsync(TestParts, folder.FullName);
            using var window = NewWindow();
            Assert.Equal(HttpStatusCode.OK, await Get(window, helper.OpeningAddress));
            Assert.Equal(HttpStatusCode.NotFound, await Get(window, helper.Address + "/staff-test"));
        }
        finally
        {
            Restore(folder, folderBefore);
            Restore(file, fileBefore);
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Holds one right back until disposed.</summary>
    static Undo Deny(FileSystemInfo item, FileSystemRights right, SecurityIdentifier account)
    {
        FileSystemSecurity access = item is DirectoryInfo folder ? folder.GetAccessControl() : ((FileInfo)item).GetAccessControl();
        var rule = new FileSystemAccessRule(account, right, AccessControlType.Deny);
        access.AddAccessRule(rule);
        Save(item, access);
        return new Undo(() =>
        {
            access.RemoveAccessRuleSpecific(rule);
            Save(item, access);
        });
    }

    static void Restore(FileSystemInfo item, FileSystemSecurity before)
    {
        // Marks the saved copy as changed, so Windows writes all of it back.
        before.SetSecurityDescriptorBinaryForm(before.GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
        Save(item, before);
    }

    static void Save(FileSystemInfo item, FileSystemSecurity access)
    {
        if (item is DirectoryInfo folder) folder.SetAccessControl((DirectorySecurity)access);
        else ((FileInfo)item).SetAccessControl((FileSecurity)access);
    }

    sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
