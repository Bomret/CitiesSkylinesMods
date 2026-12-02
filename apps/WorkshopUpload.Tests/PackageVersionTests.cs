using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class PackageVersionTests
{
    private string _dir = null!;
    private string _manifest = null!;

    [TestInitialize]
    public void CreateFolder()
    {
        _dir = Directory.CreateTempSubdirectory("workshopupload-tests-").FullName;
        _manifest = Path.Combine(_dir, "package.json");
    }

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(_dir, recursive: true);

    [TestMethod]
    public void ReleaseVersionIsReturned()
    {
        File.WriteAllText(_manifest, """{ "name": "naturallighting", "version": "1.2.3" }""");

        var version = Program.ReadPackageVersion(_dir, "naturallighting");

        version.Should().Be(new Version(1, 2, 3));
    }

    [TestMethod]
    public void MissingManifestIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            $"the package manifest is missing: {_manifest}");
    }

    [TestMethod]
    public void WrongPackageNameIsRefused()
    {
        File.WriteAllText(_manifest, """{ "name": "removechirper", "version": "1.2.3" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            $"{_manifest} names package removechirper, not naturallighting");
    }

    [TestMethod]
    public void MissingPackageNameIsRefused()
    {
        File.WriteAllText(_manifest, """{ "version": "1.2.3" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            $"{_manifest} names package , not naturallighting");
    }

    [TestMethod]
    [DataRow("""{ "name": "naturallighting", "version": "" }""")]
    [DataRow("""{ "name": "naturallighting" }""")]
    public void EmptyOrMissingVersionIsRefused(string manifest)
    {
        File.WriteAllText(_manifest, manifest);

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            $"{_manifest} has no version");
    }

    [TestMethod]
    public void PrereleaseIsRefused()
    {
        File.WriteAllText(_manifest, """{ "name": "naturallighting", "version": "1.2.3-beta.1" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            "version 1.2.3-beta.1 is a prerelease; prereleases are not uploaded");
    }

    [TestMethod]
    [DataRow("1.2")]
    [DataRow("one.two.three")]
    public void VersionThatIsNotMajorMinorPatchIsRefused(string text)
    {
        File.WriteAllText(_manifest, $$"""{ "name": "naturallighting", "version": "{{text}}" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(_dir, "naturallighting"),
            $"{_manifest} version {text} is not major.minor.patch");
    }
}
