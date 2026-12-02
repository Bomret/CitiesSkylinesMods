using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class StageTests
{
    private string _dir = null!;
    private string _source = null!;
    private string _target = null!;

    [TestInitialize]
    public void CreateFolder()
    {
        _dir = Directory.CreateTempSubdirectory("workshopupload-tests-").FullName;
        _source = Path.Combine(_dir, "publish");
        _target = Path.Combine(_dir, "content");
    }

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(_dir, recursive: true);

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
        var sourceBefore = Snapshot(_source);

        Program.Stage(_source, _target);

        Snapshot(_target).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["NaturalLighting.dll"] = "dll",
            ["Assets/Shaders/macOS/shaders"] = "bundle",
            ["Assets/Locales/en.json"] = "{}",
        });
        Directory.EnumerateDirectories(_target, "*", SearchOption.AllDirectories)
            .Select(dir => Path.GetRelativePath(_target, dir).Replace(Path.DirectorySeparatorChar, '/'))
            .Should().BeEquivalentTo("Assets", "Assets/Shaders", "Assets/Shaders/macOS", "Assets/Locales");
        Snapshot(_source).Should().BeEquivalentTo(sourceBefore);
    }

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(_source, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(
            file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'),
            File.ReadAllText);
}
