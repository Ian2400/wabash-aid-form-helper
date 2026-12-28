using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace AidFormHelper.Tests;

/// <summary>Added without touching Program.cs or a project file. It takes over the placeholder first page.</summary>
sealed class OpenTestPart : IHelperPart
{
    public bool StaffOnly => false;

    public void AddPages(WebApplication app)
    {
        app.MapGet("/", () => "test part");
        app.MapPost("/", () => "posted");
        app.MapGet("/fails", string () => throw new InvalidOperationException("Testy McSample 000-12-3456"));
    }
}

sealed class StaffTestPart : IHelperPart
{
    public bool StaffOnly => true;

    public void AddPages(WebApplication app) => app.MapGet("/staff-test", () => "staff");
}

public class StartTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    static HttpClient NewWindow() => new(new SocketsHttpHandler { UseProxy = false });

    static async Task<HttpStatusCode> Get(HttpClient window, string address) =>
        (await window.GetAsync(address, Stop)).StatusCode;

    [Fact]
    public async Task Start_ShowsAPlaceholderUntilAPartBringsTheFirstPage()
    {
        await using var alone = await Helper.StartAsync();
        using var window = NewWindow();
        var page = await window.GetStringAsync(alone.OpeningAddress, Stop);
        Assert.Contains("Do not use it for a real application", page);

        await using var withPart = await Helper.StartAsync(null, typeof(StartTests).Assembly);
        Assert.Equal("test part", await window.GetStringAsync(withPart.OpeningAddress, Stop));
    }

    [Fact]
    public async Task Check16_LocalOnly_OnlyTheOpenedWindowGetsIn()
    {
        await using var helper = await Helper.StartAsync(null, typeof(StartTests).Assembly);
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
        await using var helper = await Helper.StartAsync();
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
        await using var helper = await Helper.StartAsync();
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
        await using var helper = await Helper.StartAsync(null, typeof(StartTests).Assembly);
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
        await using var helper = await Helper.StartAsync();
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
            await using var helper = await Helper.StartAsync();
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
        await using var helper = await Helper.StartAsync();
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
        await using var helper = await Helper.StartAsync(null, typeof(StartTests).Assembly);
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

    [Fact]
    public async Task Start_APageFailureIsLoggedByTypeOnly()
    {
        var before = Console.Error;
        using var log = new StringWriter();
        Console.SetError(TextWriter.Synchronized(log));
        try
        {
            await using var helper = await Helper.StartAsync(null, typeof(StartTests).Assembly);
            using var window = NewWindow();
            await Get(window, helper.OpeningAddress);
            await Get(window, helper.Address + "/fails");
        }
        finally
        {
            Console.SetError(before);
        }
        Assert.Contains("A page failed: InvalidOperationException", log.ToString());
        Assert.DoesNotContain("McSample", log.ToString());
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
        var (result, shown, waits) = await Run([], () => Helper.StartAsync(),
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
                await using var helper = await Helper.StartAsync(materialFolder, typeof(StartTests).Assembly);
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

            Assert.Equal(shown, await Visit(folder.FullName)); // every rule above was taken away again
        }
        finally
        {
            folder.Delete(recursive: true);
        }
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

            await using var helper = await Helper.StartAsync(folder.FullName, typeof(StartTests).Assembly);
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
