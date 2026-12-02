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
/// Each check refuses with one stderr line and a non-zero exit code.
/// </summary>
internal static class Program
{
    private const string SteamAppId = "255710";
    private const string Usage =
        "usage: --mod <dir> --package <name> --item <id> [--dry-run] [--game-managed <dir>]";

    private static string? _tempDir;

    private static int Main(string[] args)
    {
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => RemoveTempDir());
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => RemoveTempDir());
        try
        {
            Run(args);
            return 0;
        }
        catch (RefusalException e)
        {
            return Fail(e.Message);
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

    private static int Fail(string message)
    {
        Console.Error.WriteLine($"workshop: {message}");
        return 1;
    }

    private static void Run(string[] args)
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

        var changeNote = ChangeNote.Build(Path.Combine(options.ModDir, "CHANGELOG.md"), options.Package, version.ToString(3));

        var descriptionPath = Path.Combine(options.ModDir, "SteamWorkshop.md");
        RequireFile(descriptionPath, "the Workshop description");
        var description = File.ReadAllText(descriptionPath);

        _tempDir = Directory.CreateTempSubdirectory("workshop-upload-").FullName;
        var contentDir = Path.Combine(_tempDir, "content");
        var stagedFiles = new List<string>();
        Stage(publishDir, contentDir, string.Empty, stagedFiles);

        var vdf = BuildVdf(options.ItemId, contentDir, description, changeNote);
        var vdfPath = Path.Combine(_tempDir, "workshopitem.vdf");
        File.WriteAllText(vdfPath, vdf);

        if (options.DryRun)
        {
            Console.WriteLine(vdf);
            Console.WriteLine($"Staged files ({stagedFiles.Count}):");
            foreach (var file in stagedFiles)
            {
                Console.WriteLine($"  {file}");
            }

            Console.WriteLine($"Dry run: Steam was not contacted, item {options.ItemId} is unchanged.");
            return;
        }

        throw new RefusalException("a real upload is not available yet; run with --dry-run");
    }

    private static Version ReadPackageVersion(string modDir, string package)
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
    private static void Stage(string source, string target, string relative, List<string> stagedFiles)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (!name.StartsWith('.'))
            {
                File.Copy(file, Path.Combine(target, name));
                stagedFiles.Add(relative + name);
            }
        }

        foreach (var dir in Directory.GetDirectories(source).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);
            if (!name.StartsWith('.'))
            {
                Stage(dir, Path.Combine(target, name), relative + name + "/", stagedFiles);
            }
        }
    }

    /// <summary>The SteamCMD <c>workshop_build_item</c> file. It carries no title, preview or visibility key, so Steam keeps those.</summary>
    private static string BuildVdf(string itemId, string contentDir, string description, string changeNote)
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

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static void RemoveTempDir()
    {
        var dir = Interlocked.Exchange(ref _tempDir, null);
        if (dir is not null && Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed record Options(string ModDir, string Package, string ItemId, bool DryRun, string? GameManaged)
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
            if (i + 1 >= args.Length)
            {
                throw new RefusalException($"{args[i]} needs a value; {Usage}");
            }

            return args[++i];
        }
    }
}
