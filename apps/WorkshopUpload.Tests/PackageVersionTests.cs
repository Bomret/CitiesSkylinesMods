using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class PackageVersionTests : TempFolderTests
{
    private string Manifest => Path.Combine(Dir, "package.json");

    [TestMethod]
    public void ReleaseVersionIsReturned()
    {
        File.WriteAllText(Manifest, """{ "name": "naturallighting", "version": "1.2.3" }""");

        var version = Program.ReadPackageVersion(Dir, "naturallighting");

        version.Should().Be(new Version(1, 2, 3));
    }

    [TestMethod]
    public void MissingManifestIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            $"the package manifest is missing: {Manifest}");
    }

    [TestMethod]
    public void WrongPackageNameIsRefused()
    {
        File.WriteAllText(Manifest, """{ "name": "removechirper", "version": "1.2.3" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            $"{Manifest} names package removechirper, not naturallighting");
    }

    [TestMethod]
    public void MissingPackageNameIsRefused()
    {
        File.WriteAllText(Manifest, """{ "version": "1.2.3" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            $"{Manifest} names package , not naturallighting");
    }

    [TestMethod]
    [DataRow("""{ "name": "naturallighting", "version": "" }""")]
    [DataRow("""{ "name": "naturallighting" }""")]
    public void EmptyOrMissingVersionIsRefused(string manifest)
    {
        File.WriteAllText(Manifest, manifest);

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            $"{Manifest} has no version");
    }

    [TestMethod]
    public void PrereleaseIsRefused()
    {
        File.WriteAllText(Manifest, """{ "name": "naturallighting", "version": "1.2.3-beta.1" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            "version 1.2.3-beta.1 is a prerelease; prereleases are not uploaded");
    }

    [TestMethod]
    [DataRow("1.2")]
    [DataRow("one.two.three")]
    public void VersionThatIsNotMajorMinorPatchIsRefused(string text)
    {
        File.WriteAllText(Manifest, $$"""{ "name": "naturallighting", "version": "{{text}}" }""");

        Refusal.ShouldRefuse(
            () => Program.ReadPackageVersion(Dir, "naturallighting"),
            $"{Manifest} version {text} is not major.minor.patch");
    }
}
