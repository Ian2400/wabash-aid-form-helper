using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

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
    public static Task<int> Main(string[] args) =>
        RunAsync(args, () => Helper.StartAsync(), Helper.OpenEdge, Console.Out, WaitForEnter);

    /// <summary>Everything Main does. Tests pass their own ways to start, open a window, write and wait.</summary>
    internal static async Task<int> RunAsync(
        string[] args, Func<Task<Helper>> start, Action<string> openWindow, TextWriter console, Action waitForEnter)
    {
        var useBrowser = !args.Contains("--no-browser");
        var problem = "The form helper could not start";
        try
        {
            await using var helper = await start();
            if (useBrowser)
            {
                problem = "The form helper could not open Microsoft Edge";
                openWindow(helper.OpeningAddress);
                console.WriteLine("The form helper asked Microsoft Edge to open a window.");
            }
            else
            {
                console.WriteLine($"Open this address. It works once: {helper.OpeningAddress}");
            }

            problem = "The form helper stopped because of a problem";
            console.WriteLine("To stop the helper, close this window.");
            await helper.WaitForStopAsync();
            return 0;
        }
        catch (Exception error)
        {
            // The type only: an error's message could repeat something a person typed.
            console.WriteLine($"{problem}, so please use the paper form and tell the person who looks after this program ({error.GetType().Name}).");
            if (useBrowser) waitForEnter();
            return 1;
        }
    }

    /// <summary>Keeps the message readable when the program was started by double-click.</summary>
    static void WaitForEnter()
    {
        // Started by double-click, the program is alone in its console, which closes as soon as it ends.
        // Started from a command line or a test, someone else is there too and nothing should wait.
        if (Console.IsInputRedirected || GetConsoleProcessList(new uint[2], 2) != 1) return;
        Console.WriteLine("Press Enter to close this window.");
        Console.ReadLine();
    }

    [DllImport("kernel32.dll")]
    static extern uint GetConsoleProcessList(uint[] processes, uint count);
}

/// <summary>The running helper: pages for this computer's own browser window and nobody else.</summary>
public sealed class Helper : IAsyncDisposable
{
    /// <summary>
    /// The title of every PDF the helper makes. Browsers keep PDF titles and page addresses in their history,
    /// so neither may ever hold a name or anything else about a person.
    /// </summary>
    public const string PdfTitle = "Township Form TA-1";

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

    /// <summary>Starts the helper with every part in this program.</summary>
    public static Task<Helper> StartAsync() => StartAsync(FindParts(typeof(Helper).Assembly.GetTypes()));

    /// <param name="parts">Tests name the parts they need, so a new part in the program cannot upset them.</param>
    /// <param name="materialFolder">Only tests set this. There is no way to set it when starting the program,
    /// because a resident could then name a folder of their own and be taken for staff.</param>
    internal static async Task<Helper> StartAsync(IEnumerable<IHelperPart> parts, string? materialFolder = null)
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
        app.Use(Pages.Protect);
        app.Use(door.Check);
        app.UseStaticFiles(); // files in wwwroot, for whoever the door lets in
        app.UseRouting();

        // Staff keep the approved material up to date. The Windows account residents use cannot change it,
        // so for that account the staff pages are never added at all.
        var isStaff = CanChange(materialFolder ?? Path.Combine(AppContext.BaseDirectory, "material"));
        foreach (var part in parts)
        {
            if (isStaff || !part.StaffOnly)
                part.AddPages(app);
        }


        await app.StartAsync();
        door.Address = app.Urls.Single();
        return new Helper(app, door.Address, $"{door.Address}{Door.OpeningPath}?key={door.OneTimeKey}");
    }

    /// <summary>
    /// Asks Microsoft Edge for a private window. An ordinary one keeps page addresses and PDF titles in its history,
    /// and Edge can sign itself in and copy that history to Microsoft. This is only a request: the computer's own
    /// settings can turn private windows off, and this launch has not been tried yet. The office computer's settings
    /// have to be checked before the helper is used.
    /// </summary>
    public static void OpenEdge(string address) =>
        Process.Start(new ProcessStartInfo("msedge.exe", $"--inprivate --new-window \"{address}\"") { UseShellExecute = true });

    /// <summary>
    /// True if this Windows account can add files to the folder and also change and delete the files already there.
    /// It finds out by trying, and changes nothing. A new file alone proves little, because whoever makes a file
    /// can usually change it. A folder that is missing or empty, or any problem at all, means no.
    /// Links are never followed, because one that leads back into the folder would never end. A link inside counts
    /// only as something the account must be able to change too, so that staff can reach the page that names it.
    /// </summary>
    static bool CanChange(string folder)
    {
        try
        {
            var root = new DirectoryInfo(folder);
            if (IsLink(root)) return false; // what it leads to cannot be judged without following it

            var inside = Inside(root).ToList();
            return inside.Any(entry => entry is FileInfo && !IsLink(entry))
                && inside.Where(entry => entry is FileInfo || IsLink(entry)).All(CanChangeAndDelete)
                && inside.Where(entry => entry is DirectoryInfo && !IsLink(entry)).Append(root).All(CanAddTo);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Everything in the folder and the folders in it, hidden ones too. A folder that cannot be read is an error.</summary>
    static IEnumerable<FileSystemInfo> Inside(DirectoryInfo folder)
    {
        var everything = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };
        foreach (var entry in folder.EnumerateFileSystemInfos("*", everything))
        {
            yield return entry;
            if (entry is DirectoryInfo inner && !IsLink(inner))
                foreach (var deeper in Inside(inner)) yield return deeper;
        }
    }

    static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    static bool CanAddTo(FileSystemInfo folder)
    {
        // Windows removes this file as soon as it is closed, even if the program is stopped.
        using var trial = new FileStream(
            Path.Combine(folder.FullName, $".access-check-{Guid.NewGuid():N}"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
        return true;
    }

    static bool CanChangeAndDelete(FileSystemInfo entry)
    {
        // .NET cannot ask for permission to delete without deleting, so this asks Windows directly.
        const uint writeAndDelete = 0x40000000 | 0x00010000;
        const uint openExisting = 3;
        const uint theLinkItself = 0x00200000;
        const uint allowFolder = 0x02000000;
        using var opened = CreateFileW(entry.FullName, writeAndDelete,
            FileShare.ReadWrite | FileShare.Delete, 0, openExisting, theLinkItself | (entry is DirectoryInfo ? allowFolder : 0), 0);
        return !opened.IsInvalid;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(
        string name, uint access, FileShare share, nint security, uint creation, uint flags, nint template);

    internal static IEnumerable<IHelperPart> FindParts(IEnumerable<Type> types) =>
        types
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IHelperPart)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(type => (IHelperPart)Activator.CreateInstance(type,
                // Without the last one, a part's own error would be hidden inside a general one.
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DoNotWrapExceptions,
                binder: null, args: null, culture: null)!);
}

/// <summary>The first page until a part brings the real one. That part can simply claim "/".</summary>
sealed class PlaceholderPart : IHelperPart
{
    public bool StaffOnly => false;

    // A fallback, so any other page at "/" wins.
    public void AddPages(WebApplication app) => app.MapFallback("/", context => Pages.Show(context, StatusCodes.Status200OK,
        "Township aid-form helper: not in use", "Township aid-form helper",
        "This program is still being built. Do not use it for a real application.",
        "Please ask township staff for the paper form."));
}

/// <summary>What every reply has in common, and the few fixed pages the helper itself shows.</summary>
static class Pages
{
    /// <summary>Runs before everything else, so refusals and failures are protected too.</summary>
    public static async Task Protect(HttpContext context, RequestDelegate next)
    {
        var response = context.Response;

        // Set as the reply leaves, so no page can loosen them by accident.
        response.OnStarting(() =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers["Referrer-Policy"] = "same-origin";
            // Added beside any rules a page sets for itself. Browsers then follow both.
            response.Headers.Append("Content-Security-Policy", "frame-ancestors 'self'");
            return Task.CompletedTask;
        });

        try
        {
            await next(context);
        }
        catch (Exception error)
        {
            if (response.HasStarted)
            {
                context.Abort(); // half a page is out already, so end it rather than let it look finished
            }
            else
            {
                response.Clear();
                await Show(context, StatusCodes.Status500InternalServerError,
                    "Something went wrong: township aid-form helper", "Something went wrong",
                    "This page did not work. It is not your fault.",
                    "Please ask a staff member for help.");
                await response.CompleteAsync();
            }

            // Last, because a paused console holds up whoever writes to it, and the person should not wait for that.
            // The type only: the message could hold an answer.
            Console.Error.WriteLine($"A page failed: {error.GetType().Name}");
        }
    }

    /// <summary>Shows a page of fixed words. Never pass in anything a person typed.</summary>
    public static Task Show(HttpContext context, int status, string title, string heading, params string[] paragraphs)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync($$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{{title}}</title>
              <style>body { font: 1.25rem/1.5 sans-serif; max-width: 40rem; margin: 2rem auto; padding: 0 1rem; color: #1a1a1a; background: #fff; }</style>
            </head>
            <body>
              <main>
                <h1>{{heading}}</h1>
                {{string.Concat(paragraphs.Select(paragraph => $"<p>{paragraph}</p>"))}}
              </main>
            </body>
            </html>
            """);
    }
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
            await Pages.Show(context, StatusCodes.Status403Forbidden,
                "Page not available: township aid-form helper", "This page is not available here",
                "It only works in the window the form helper opened.",
                "Please ask a staff member for help.");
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
