namespace WorkshopUpload.Tests;

/// <summary>Gives each test a fresh temporary folder, <see cref="Dir"/>, and deletes it after the test.</summary>
public abstract class TempFolderTests
{
    protected string Dir { get; private set; } = null!;

    [TestInitialize]
    public void CreateFolder() => Dir = Directory.CreateTempSubdirectory("workshopupload-tests-").FullName;

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(Dir, recursive: true);
}
