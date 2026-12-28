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

            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), await Visit(folder.FullName));
            Assert.Empty(folder.GetFileSystemInfos()); // the access check left nothing behind

            var missing = Path.Combine(folder.FullName, "missing");
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), await Visit(missing));
            Assert.False(Directory.Exists(missing));

            var file = Path.Combine(folder.FullName, "material");
            File.WriteAllText(file, "not a folder");
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), await Visit(file));
            File.Delete(file);

            // The same Windows account, now only allowed to read the folder, as the residents' account will be.
            var access = folder.GetAccessControl();
            var readOnly = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
                FileSystemRights.CreateFiles, AccessControlType.Deny);
            access.AddAccessRule(readOnly);
            folder.SetAccessControl(access);
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), await Visit(folder.FullName));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
