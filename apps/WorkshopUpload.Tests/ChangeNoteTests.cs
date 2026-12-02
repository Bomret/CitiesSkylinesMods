using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class ChangeNoteTests
{
    private string _dir = null!;
    private string _changelog = null!;

    [TestInitialize]
    public void CreateFolder()
    {
        _dir = Directory.CreateTempSubdirectory("workshopupload-tests-").FullName;
        _changelog = Path.Combine(_dir, "CHANGELOG.md");
    }

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(_dir, recursive: true);

    [TestMethod]
    public void LinkedHeadingStartsTheNote()
    {
        WriteChangelog("# [naturallighting-v1.4.1](https://example.com/compare) (2026-12-02)");

        var note = ChangeNote.Build(_changelog, "naturallighting", "1.4.1");

        note.Should().StartWith("naturallighting-v1.4.1 (2026-12-02)");
    }

    [TestMethod]
    public void PlainHeadingStartsTheNote()
    {
        WriteChangelog("# naturallighting-v1.4.1 (2026-12-02)");

        var note = ChangeNote.Build(_changelog, "naturallighting", "1.4.1");

        note.Should().StartWith("naturallighting-v1.4.1 (2026-12-02)");
    }

    [TestMethod]
    public void HeadingForAnotherPackageIsRefused()
    {
        WriteChangelog("# removechirper-v1.4.1 (2026-12-02)");

        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            "the newest CHANGELOG.md section is removechirper-v1.4.1, but the package is naturallighting-v1.4.1");
    }

    [TestMethod]
    public void HeadingForAnotherVersionIsRefused()
    {
        WriteChangelog("# [naturallighting-v1.4.0](https://example.com/compare) (2026-11-30)");

        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            "the newest CHANGELOG.md section is naturallighting-v1.4.0, but the package is naturallighting-v1.4.1");
    }

    [TestMethod]
    public void MissingFileIsRefused()
    {
        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            $"{_changelog} is missing");
    }

    [TestMethod]
    public void FileWithoutLevelOneHeadingIsRefused()
    {
        WriteChangelog("## Bug Fixes", "", "* fix the sun");

        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            $"{_changelog} has no version section");
    }

    [TestMethod]
    public void NewestHeadingThatIsNoReleaseHeadingIsRefused()
    {
        WriteChangelog("# Changelog", "", "# naturallighting-v1.4.1 (2026-12-02)");

        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            $"the newest {_changelog} heading is not a release heading: # Changelog");
    }

    [TestMethod]
    public void SectionBecomesParagraphsAndEntriesUpToTheNextRelease()
    {
        WriteChangelog(
            "# naturallighting-v1.4.1 (2026-12-02)",
            "",
            "## Overview",
            "",
            "### Bug Fixes",
            "",
            "* keep sun shafts on",
            "  after loading a second save",
            "- render sun shafts at one quality",
            "",
            "### Features",
            "",
            "* add a tonemapping setting",
            "",
            "# naturallighting-v1.4.0 (2026-11-30)",
            "",
            "### Bug Fixes",
            "",
            "* an older entry");

        var note = ChangeNote.Build(_changelog, "naturallighting", "1.4.1");

        note.Should().Be(
            "naturallighting-v1.4.1 (2026-12-02)\n" +
            "\n" +
            "Bug Fixes\n" +
            "- keep sun shafts on after loading a second save\n" +
            "- render sun shafts at one quality\n" +
            "\n" +
            "Features\n" +
            "- add a tonemapping setting");
    }

    [TestMethod]
    public void EntriesLoseScopePrefixClosesTailAndReferenceGroups()
    {
        WriteChangelog(
            "# naturallighting-v1.4.1 (2026-12-02)",
            "",
            "### Bug Fixes",
            "",
            "* **naturallighting:** keep sun shafts on ([#25](https://example.com/pull/25)) ([78164b5](https://example.com/commit/78164b5)), closes [#24](https://example.com/issues/24) [#22](https://example.com/issues/22)",
            "* **naturallighting:** render sun shafts at one quality",
            "  ([a1b2c3d](https://example.com/commit/a1b2c3d))");

        var note = ChangeNote.Build(_changelog, "naturallighting", "1.4.1");

        note.Should().Be(
            "naturallighting-v1.4.1 (2026-12-02)\n" +
            "\n" +
            "Bug Fixes\n" +
            "- keep sun shafts on\n" +
            "- render sun shafts at one quality");
    }

    [TestMethod]
    public void NoteOfExactlyTheLimitIsReturned()
    {
        // The heading "naturallighting-v1.4.1 (2026-12-02)" is 35 characters, and "\n- " adds 3.
        WriteChangelog("# naturallighting-v1.4.1 (2026-12-02)", "", "* " + new string('a', 1000 - 38));

        var note = ChangeNote.Build(_changelog, "naturallighting", "1.4.1");

        note.Should().HaveLength(1000);
    }

    [TestMethod]
    public void NoteOverTheLimitIsRefused()
    {
        WriteChangelog("# naturallighting-v1.4.1 (2026-12-02)", "", "* " + new string('a', 1402 - 38));

        Refusal.ShouldRefuse(
            () => ChangeNote.Build(_changelog, "naturallighting", "1.4.1"),
            "the change note is 1402 characters, more than the 1000 allowed");
    }

    private void WriteChangelog(params string[] lines) => File.WriteAllLines(_changelog, lines);
}
