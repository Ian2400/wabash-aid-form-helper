using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;

namespace AidFormHelper;

/// <summary>
/// One part of the helper. A class that implements this is found and started by itself,
/// so a new part is a new folder and this file stays as it is.
/// </summary>
public interface IHelperPart
{
    /// <summary>True for pages residents must never reach.</summary>
    bool StaffOnly { get; }

    void AddPages(WebApplication app);
}

public static class Program
{
    public static async Task Main(string[] args)
    {
        var openWindow = !args.Contains("--no-browser");
        await using var helper = await Helper.StartAsync();

        if (openWindow)
        {
            Helper.OpenEdge(helper.OpeningAddress);
            Console.WriteLine("The form helper is open in Microsoft Edge.");
        }
        else
        {
            Console.WriteLine($"Open this address. It works once: {helper.OpeningAddress}");
        }

        Console.WriteLine("To stop the helper, close this window.");
        await helper.WaitForStopAsync();
    }
}

/// <summary>The running helper: pages for this computer's own browser window and nobody else.</summary>
public sealed class Helper : IAsyncDisposable
{
    readonly WebApplication app;

    Helper(WebApplication app, string address, string openingAddress)
    {
        this.app = app;
        Address = address;
        OpeningAddress = openingAddress;
    }

    /// <summary>For example http://127.0.0.1:50123</summary>
    public string Address { get; }

    /// <summary>The address with its one-time key. The first window to use it is the only one let in.</summary>
    public string OpeningAddress { get; }

    public Task WaitForStopAsync() => app.WaitForShutdownAsync();

    public ValueTask DisposeAsync() => app.DisposeAsync();

    /// <param name="materialFolder">Only tests set this. There is no way to set it when starting the program,
    /// because a resident could then name a folder of their own and be taken for staff.</param>
    /// <param name="alsoLookIn">Tests pass their own assembly to add test parts.</param>
    public static async Task<Helper> StartAsync(string? materialFolder = null, params Assembly[] alsoLookIn)
    {
        // The empty builder reads no settings files or environment variables, so nothing outside
        // this file can open another address. It also writes no logs, which could hold answers.
        var builder = WebApplication.CreateEmptyBuilder(new() { ContentRootPath = AppContext.BaseDirectory });
        builder.Services.AddRoutingCore();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(server =>
        {
            server.AddServerHeader = false;
            server.Listen(IPAddress.Loopback, 0); // 0 asks Windows for a free port
        });

        var app = builder.Build();
        var door = new Door();
        app.Use(door.Check);
        app.UseRouting();

        // Staff keep the approved material up to date. The Windows account residents use cannot change it,
        // so for that account the staff pages are never added at all.
        var isStaff = CanChange(materialFolder ?? Path.Combine(AppContext.BaseDirectory, "material"));
        foreach (var part in FindParts([typeof(Helper).Assembly, .. alsoLookIn]))
        {
            if (isStaff || !part.StaffOnly)
                part.AddPages(app);
        }

        // A fallback, so the part that brings the real first page can simply claim "/".
        app.MapFallback("/", () => Results.Content(PlaceholderPage, "text/html; charset=utf-8"));

        await app.StartAsync();
        door.Address = app.Urls.Single();
        return new Helper(app, door.Address, $"{door.Address}{Door.OpeningPath}?key={door.OneTimeKey}");
    }

    /// <summary>
    /// Opens the finished address in Microsoft Edge, wherever Windows says Edge is installed. The window is private
    /// because an ordinary one keeps page addresses and PDF titles in its history, and Edge can sign itself in
    /// and copy that history to Microsoft.
    /// </summary>
    public static void OpenEdge(string address) =>
        Process.Start(new ProcessStartInfo("msedge.exe", $"--inprivate --new-window \"{address}\"") { UseShellExecute = true });

    /// <summary>Finds out by trying: makes a file that Windows removes as soon as it is closed.</summary>
    static bool CanChange(string folder)
    {
        try
        {
            using var trial = new FileStream(
                Path.Combine(folder, $".access-check-{Guid.NewGuid():N}"),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false; // includes a folder that does not exist
        }
    }

    static IEnumerable<IHelperPart> FindParts(IEnumerable<Assembly> assemblies) =>
        assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IHelperPart)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(type => (IHelperPart)Activator.CreateInstance(type, nonPublic: true)!);

    const string PlaceholderPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>Township aid-form helper: not in use</title>
          <style>body { font: 1.25rem/1.5 sans-serif; max-width: 40rem; margin: 2rem auto; padding: 0 1rem; color: #1a1a1a; background: #fff; }</style>
        </head>
        <body>
          <main>
            <h1>Township aid-form helper</h1>
            <p>This program is still being built. Do not use it for a real application.</p>
            <p>Please ask township staff for the paper form.</p>
          </main>
        </body>
        </html>
        """;
}

/// <summary>Lets in one browser window on this computer and turns everyone else away.</summary>
sealed class Door
{
    public const string OpeningPath = "/open";

    readonly string pass = NewSecret();
    string? oneTimeKey = NewSecret();

    /// <summary>Set once the free port is known. Until then nobody gets in.</summary>
    public string? Address { get; set; }

    public string OneTimeKey => oneTimeKey ?? "";

    public async Task Check(HttpContext context, RequestDelegate next)
    {
        var (request, response) = (context.Request, context.Response);

        // Set as the reply leaves, so no page can loosen them by accident.
        response.OnStarting(() =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers["Referrer-Policy"] = "same-origin";
            return Task.CompletedTask;
        });

        // A web page elsewhere can point its own name at this computer, but its name shows up here.
        // Origin is sent with posted forms and scripts, and shows which page they came from.
        var origin = request.Headers.Origin;
        var ours = Address is not null
            && $"http://{request.Host.Value}" == Address
            && (origin.Count == 0 || origin == Address);

        // The port is in the name because browsers share cookies between ports on one computer.
        var cookieName = $"helper-{context.Connection.LocalPort}";

        if (ours && request.Path == OpeningPath && HttpMethods.IsGet(request.Method) && UseKey(request.Query["key"]))
        {
            response.Cookies.Append(cookieName, pass, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
            });
            response.Redirect("/"); // also takes the used key out of the address bar
            return;
        }

        if (!ours || !Same(request.Cookies[cookieName], pass))
        {
            response.StatusCode = StatusCodes.Status403Forbidden;
            response.ContentType = "text/plain; charset=utf-8";
            await response.WriteAsync("This page only works in the window the form helper opened. Please ask staff for help.");
            return;
        }

        await next(context);
    }

    bool UseKey(string? offered)
    {
        var key = oneTimeKey;
        // The swap makes sure two windows racing with the same key cannot both win.
        return key is not null && Same(offered, key) && Interlocked.CompareExchange(ref oneTimeKey, null, key) == key;
    }

    static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    static bool Same(string? offered, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(offered ?? ""), Encoding.UTF8.GetBytes(expected));
}
