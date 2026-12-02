using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class StageTests : TempFolderTests
{
    private string Source => Path.Combine(Dir, "publish");
    private string Target => Path.Combine(Dir, "content");

    [TestMethod]
    public void FilesAndFoldersAreCopiedAndDotNamesSkippedAtEveryDepth()
    {
        Write("NaturalLighting.dll", "dll");
        Write(".DS_Store", "top dot file");
        Write(".git/config", "top dot folder");
        Write("Assets/Shaders/macOS/shaders", "bundle");
        Write("Assets/.DS_Store", "nested dot file");
        Write("Assets/.cache/stale", "nested dot folder");
        Write("Assets/Locales/en.json", "{}");
        var sourceBefore = Snapshot(Source);

        Program.Stage(Source, Target);

        Snapshot(Target).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["NaturalLighting.dll"] = "dll",
            ["Assets/Shaders/macOS/shaders"] = "bundle",
            ["Assets/Locales/en.json"] = "{}",
        });
        Directory.EnumerateDirectories(Target, "*", SearchOption.AllDirectories)
            .Select(dir => Path.GetRelativePath(Target, dir).Replace(Path.DirectorySeparatorChar, '/'))
            .Should().BeEquivalentTo("Assets", "Assets/Shaders", "Assets/Shaders/macOS", "Assets/Locales");
        Snapshot(Source).Should().BeEquivalentTo(sourceBefore);
    }

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(Source, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(
            file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'),
            File.ReadAllText);
}
