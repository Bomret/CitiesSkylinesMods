using System.ComponentModel;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace WorkshopUpload;

/// <summary>
/// Uploads a mod's release build to its Steam Workshop item.
/// Usage: <c>--mod &lt;dir&gt; --package &lt;name&gt; --item &lt;id&gt; [--dry-run] [--game-managed &lt;dir&gt;]</c>.
/// Each check refuses with one stderr line and exit code 1. An upload the Web API never confirms exits with 2.
/// </summary>
internal static class Program
{
    private const string SteamAppId = "255710";
    private const string Usage =
        "usage: --mod <dir> --package <name> --item <id> [--dry-run] [--game-managed <dir>]";

    /// <summary>The exit code of a run whose upload the Web API never confirmed, distinct from a failure's 1.</summary>
    private const int UnverifiedExitCode = 2;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PollLimit = TimeSpan.FromMinutes(5);

    /// <summary>The shorter bound after SteamCMD exits non-zero, which mostly means a failed login and no upload.</summary>
    private static readonly TimeSpan FailedSteamCmdPollLimit = TimeSpan.FromMinutes(1);

    private static string? _tempDir;

    private static async Task<int> Main(string[] args)
    {
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => RemoveTempDir());
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => RemoveTempDir());
        try
        {
            await RunAsync(args).ConfigureAwait(false);
            return 0;
        }
        catch (RefusalException e)
        {
            return Fail(e.Message, e.ExitCode);
        }
        catch (Win32Exception e)
        {
            return Fail(e);
        }
        catch (HttpRequestException e)
        {
            return Fail(e);
        }
        catch (TaskCanceledException e)
        {
            return Fail(e);
        }
        catch (IOException e)
        {
            return Fail(e);
        }
        catch (UnauthorizedAccessException e)
        {
            return Fail(e);
        }
        catch (JsonException e)
        {
            return Fail(e);
        }
        catch (BadImageFormatException e)
        {
            return Fail(e);
        }
        catch (InvalidOperationException e)
        {
            return Fail(e);
        }
        finally
        {
            RemoveTempDir();
        }
    }

    private static int Fail(Exception e) => Fail($"{e.GetType().Name}: {e.Message.ReplaceLineEndings(" ")}");

    private static int Fail(string message, int exitCode = 1)
    {
        Console.Error.WriteLine($"workshop: {message}");
        return exitCode;
    }

    private static async Task RunAsync(string[] args)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new RefusalException("the Workshop upload supports macOS only");
        }

        var options = Options.Parse(args);

        var version = ReadPackageVersion(options.ModDir, options.Package);

        var csproj = FindProject(options.ModDir);
        var modName = Path.GetFileNameWithoutExtension(csproj);
        var publishDir = Path.Combine(options.ModDir, "publish");
        var modDll = Path.Combine(publishDir, modName + ".dll");
        RequireFile(modDll, "the release build");
        RequireFile(Path.Combine(publishDir, "PreviewImage.png"), "the release build's preview image");

        var (assemblyVersion, icitiesReference) = ReadAssemblyVersions(modDll);
        if (assemblyVersion.Major != version.Major || assemblyVersion.Minor != version.Minor || assemblyVersion.Build != version.Build)
        {
            throw new RefusalException(
                $"{modName}.dll is version {assemblyVersion.ToString(3)}, but the package is version {version.ToString(3)}");
        }

        if (icitiesReference is null)
        {
            throw new RefusalException($"{modName}.dll references no ICities assembly");
        }

        var managedDir = options.GameManaged ?? EvaluateManagedDllPath(csproj);
        var gameIcities = Path.Combine(managedDir, "ICities.dll");
        if (!File.Exists(gameIcities))
        {
            throw new RefusalException($"the game's ICities.dll is missing: {gameIcities}");
        }

        var (gameIcitiesVersion, _) = ReadAssemblyVersions(gameIcities);
        if (gameIcitiesVersion.Major != icitiesReference.Major || gameIcitiesVersion.Minor != icitiesReference.Minor)
        {
            throw new RefusalException(
                $"{modName}.dll targets ICities {icitiesReference.ToString(2)}, but the installed game has ICities {gameIcitiesVersion.ToString(2)}");
        }

        var changeNote = ToTypographicQuotes(
            ChangeNote.Build(Path.Combine(options.ModDir, "CHANGELOG.md"), options.Package, version.ToString(3)));

        var descriptionPath = Path.Combine(options.ModDir, "SteamWorkshop.md");
        RequireFile(descriptionPath, "the Workshop description");
        var description = ToTypographicQuotes(await File.ReadAllTextAsync(descriptionPath).ConfigureAwait(false));

        _tempDir = Directory.CreateTempSubdirectory("workshop-upload-").FullName;
        var contentDir = Path.Combine(_tempDir, "content");
        if (contentDir.Contains('"', StringComparison.Ordinal))
        {
            throw new RefusalException(
                $"the content folder path holds a straight double quote, which SteamCMD's item file cannot carry: {contentDir}");
        }

        Stage(publishDir, contentDir);

        var vdf = BuildVdf(options.ItemId, contentDir, description, changeNote);
        var vdfPath = Path.Combine(_tempDir, "workshopitem.vdf");
        await File.WriteAllTextAsync(vdfPath, vdf).ConfigureAwait(false);

        if (options.DryRun)
        {
            Console.WriteLine(vdf);
            var stagedFiles = Directory.EnumerateFiles(contentDir, "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(contentDir, file).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)
                .ToList();
            Console.WriteLine($"Staged files ({stagedFiles.Count}):");
            foreach (var file in stagedFiles)
            {
                Console.WriteLine($"  {file}");
            }

            Console.WriteLine($"Dry run: Steam was not contacted, item {options.ItemId} is unchanged.");
            return;
        }

        var steamUser = RequireUploadPrerequisites();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var before = await SteamWebApi.GetDetailsAsync(http, options.ItemId).ConfigureAwait(false);

        var steamCmdExitCode = RunSteamCmd(steamUser, vdfPath);
        await ConfirmUploadAsync(http, options.ItemId, before, description, steamCmdExitCode).ConfigureAwait(false);
    }

    /// <summary>Refuses before any network call when the upload cannot run. Returns the Steam username.</summary>
    private static string RequireUploadPrerequisites()
    {
        var steamUser = Environment.GetEnvironmentVariable("STEAM_USER");
        if (string.IsNullOrWhiteSpace(steamUser))
        {
            throw new RefusalException("STEAM_USER is not set; set it to your Steam username, for example in mise.local.toml");
        }

        var onPath = Array.Exists(
            (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries),
            dir => File.Exists(Path.Combine(dir, "steamcmd")));
        if (!onPath)
        {
            throw new RefusalException("steamcmd is not installed; install it with: brew install --cask steamcmd");
        }

        var steamClients = Process.GetProcessesByName("steam_osx");
        var steamRunning = steamClients.Length > 0;
        foreach (var process in steamClients)
        {
            process.Dispose();
        }

        if (steamRunning)
        {
            throw new RefusalException("the Steam client is running; quit the Steam client first");
        }

        return steamUser;
    }

    /// <summary>
    /// Runs SteamCMD on the operator's terminal. SteamCMD asks for the password and the Steam Guard code
    /// itself; this tool never reads, logs, or stores either.
    /// </summary>
    private static int RunSteamCmd(string steamUser, string vdfPath)
    {
        var start = new ProcessStartInfo("steamcmd") { UseShellExecute = false };
        foreach (var arg in new[] { "+login", steamUser, "+workshop_build_item", vdfPath, "+quit" })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start) ?? throw new RefusalException("cannot start steamcmd");
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>
    /// Polls the Web API until the item's update time moves past <paramref name="before"/>'s or its description
    /// differs from <paramref name="before"/>'s, then compares its description. Steam keeps the update time when an
    /// upload changes only the description, so a changed description also counts as the upload landing. When
    /// SteamCMD exited 0 and the item already held the expected description, nothing changes, so the first read
    /// is compared at once. SteamCMD's exit code is undocumented, so this read-back decides the outcome; a non-zero exit code only
    /// shortens the bound from <see cref="PollLimit"/> to <see cref="FailedSteamCmdPollLimit"/>.
    /// </summary>
    private static async Task ConfirmUploadAsync(HttpClient http, string itemId, WorkshopItemDetails before, string description, int steamCmdExitCode)
    {
        var limit = steamCmdExitCode == 0 ? PollLimit : FailedSteamCmdPollLimit;
        Console.WriteLine(
            $"SteamCMD exited with code {steamCmdExitCode}. Confirming through the Steam Web API, every {PollInterval.TotalSeconds:0} s for up to {limit.TotalMinutes:0} min.");

        var alreadyHeld = steamCmdExitCode == 0 && SteamWebApi.FindDescriptionDifference(before.Description, description) is null;
        var deadline = DateTime.UtcNow + limit;
        while (true)
        {
            WorkshopItemDetails? after = null;
            try
            {
                after = await SteamWebApi.GetDetailsAsync(http, itemId).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                // A failed read counts as no confirmation yet.
            }
            catch (TaskCanceledException)
            {
                // A timed-out read counts as no confirmation yet.
            }
            catch (RefusalException)
            {
                // A read without the item's details counts as no confirmation yet.
            }
            catch (JsonException)
            {
                // A malformed read counts as no confirmation yet.
            }
            catch (InvalidOperationException)
            {
                // A read of an unexpected shape counts as no confirmation yet.
            }

            if (after is not null && (alreadyHeld || after.TimeUpdated > before.TimeUpdated || after.Description != before.Description))
            {
                var difference = SteamWebApi.FindDescriptionDifference(after.Description, description);
                if (difference is not null)
                {
                    throw new RefusalException(
                        $"item {itemId} was updated, but its live description differs from SteamWorkshop.md with its quotes converted: {difference}; fix the live description");
                }

                Console.WriteLine(
                    $"Confirmed: item {itemId} was updated and its description matches SteamWorkshop.md with its quotes converted.");
                return;
            }

            if (DateTime.UtcNow + PollInterval > deadline)
            {
                throw new RefusalException(
                    $"upload result unverified: SteamCMD exited with code {steamCmdExitCode} and neither item {itemId}'s update time nor its description changed within {limit.TotalMinutes:0} min; check the item page",
                    UnverifiedExitCode);
            }

            await Task.Delay(PollInterval).ConfigureAwait(false);
        }
    }

    internal static Version ReadPackageVersion(string modDir, string package)
    {
        var path = Path.Combine(modDir, "package.json");
        RequireFile(path, "the package manifest");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var name = json.RootElement.TryGetProperty("name", out var n) ? n.GetString() : null;
        var text = json.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
        if (name != package)
        {
            throw new RefusalException($"{path} names package {name}, not {package}");
        }

        if (string.IsNullOrEmpty(text))
        {
            throw new RefusalException($"{path} has no version");
        }

        if (text.Contains('-', StringComparison.Ordinal))
        {
            throw new RefusalException($"version {text} is a prerelease; prereleases are not uploaded");
        }

        if (!Version.TryParse(text, out var version) || version.Build < 0)
        {
            throw new RefusalException($"{path} version {text} is not major.minor.patch");
        }

        return version;
    }

    private static string FindProject(string modDir)
    {
        var projects = Directory.GetFiles(modDir, "*.csproj");
        if (projects.Length != 1)
        {
            throw new RefusalException($"{modDir} holds {projects.Length} project files, expected 1");
        }

        return projects[0];
    }

    private static void RequireFile(string path, string what)
    {
        if (!File.Exists(path))
        {
            throw new RefusalException($"{what} is missing: {path}");
        }
    }

    /// <summary>Reads an assembly's own version and its ICities reference without loading it.</summary>
    private static (Version Own, Version? ICities) ReadAssemblyVersions(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        Version? icities = null;
        foreach (var handle in metadata.AssemblyReferences)
        {
            var reference = metadata.GetAssemblyReference(handle);
            if (metadata.StringComparer.Equals(reference.Name, "ICities"))
            {
                icities = reference.Version;
            }
        }

        return (metadata.GetAssemblyDefinition().Version, icities);
    }

    private static string EvaluateManagedDllPath(string csproj)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[] { "msbuild", csproj, "-nologo", "-getProperty:ManagedDLLPath" })
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start) ?? throw new RefusalException("cannot start dotnet msbuild");
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        var path = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0 || path.Length == 0)
        {
            throw new RefusalException($"cannot evaluate ManagedDLLPath of {csproj}; pass --game-managed <dir>");
        }

        return path;
    }

    /// <summary>Copies <paramref name="source"/> into <paramref name="target"/>, skipping every name that starts with a dot.</summary>
    internal static void Stage(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            var name = Path.GetFileName(file);
            if (!name.StartsWith('.'))
            {
                File.Copy(file, Path.Combine(target, name));
            }
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            var name = Path.GetFileName(dir);
            if (!name.StartsWith('.'))
            {
                Stage(dir, Path.Combine(target, name));
            }
        }
    }

    /// <summary>The SteamCMD <c>workshop_build_item</c> file. It carries no title, preview or visibility key, so Steam keeps those.</summary>
    internal static string BuildVdf(string itemId, string contentDir, string description, string changeNote)
    {
        var vdf = new StringBuilder();
        vdf.Append("\"workshopitem\"\n{\n");
        AppendPair(vdf, "appid", SteamAppId);
        AppendPair(vdf, "publishedfileid", itemId);
        AppendPair(vdf, "contentfolder", contentDir);
        AppendPair(vdf, "changenote", changeNote);
        AppendPair(vdf, "description", description);
        vdf.Append("}\n");
        return vdf.ToString();
    }

    private static void AppendPair(StringBuilder vdf, string key, string value)
    {
        vdf.Append('\t').Append(Quote(key)).Append("\t\t").Append(Quote(value)).Append('\n');
    }

    /// <summary>Wraps <paramref name="value"/> in quotes. SteamCMD's item file reader processes no escape sequences, so nothing is escaped.</summary>
    internal static string Quote(string value) => "\"" + value + "\"";

    /// <summary>
    /// Replaces each straight double quote with a typographic one. The item file cannot carry a straight quote
    /// inside a value. An opening quote goes at the start of the text, after a whitespace character, or after
    /// <c>(</c>, <c>[</c> or <c>{</c>. A closing quote goes everywhere else. Every other character stays as it is,
    /// so the length stays the same.
    /// </summary>
    internal static string ToTypographicQuotes(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '"')
            {
                result.Append(text[i]);
                continue;
            }

            var opens = i == 0 || char.IsWhiteSpace(text[i - 1]) || text[i - 1] is '(' or '[' or '{';
            result.Append(opens ? '“' : '”');
        }

        return result.ToString();
    }

    private static void RemoveTempDir()
    {
        var dir = Interlocked.Exchange(ref _tempDir, null);
        if (dir is not null && Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    internal sealed record Options(string ModDir, string Package, string ItemId, bool DryRun, string? GameManaged)
    {
        public static Options Parse(string[] args)
        {
            string? mod = null;
            string? package = null;
            string? item = null;
            string? gameManaged = null;
            var dryRun = false;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--mod": mod = Value(args, ref i); break;
                    case "--package": package = Value(args, ref i); break;
                    case "--item": item = Value(args, ref i); break;
                    case "--game-managed": gameManaged = Path.GetFullPath(Value(args, ref i)); break;
                    case "--dry-run": dryRun = true; break;
                    default: throw new RefusalException($"unknown argument {args[i]}; {Usage}");
                }
            }

            if (mod is null || package is null || item is null)
            {
                throw new RefusalException(Usage);
            }

            if (item.Length == 0 || !item.All(char.IsAsciiDigit))
            {
                throw new RefusalException($"item ID {item} is not a number");
            }

            return new Options(Path.GetFullPath(mod), package, item, dryRun, gameManaged);
        }

        private static string Value(string[] args, ref int i)
        {
            if (i + 1 >= args.Length || args[i + 1].Length == 0)
            {
                throw new RefusalException($"{args[i]} needs a value; {Usage}");
            }

            return args[++i];
        }
    }
}
