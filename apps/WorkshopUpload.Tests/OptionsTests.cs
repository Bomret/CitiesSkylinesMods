using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class OptionsTests
{
    [TestMethod]
    public void EveryFlagIsRead()
    {
        var options = Program.Options.Parse(
            ["--mod", "mods/NaturalLighting", "--package", "naturallighting", "--item", "3145348939", "--dry-run", "--game-managed", "game/Managed"]);

        options.ModDir.Should().Be(Path.GetFullPath("mods/NaturalLighting"));
        options.Package.Should().Be("naturallighting");
        options.ItemId.Should().Be("3145348939");
        options.DryRun.Should().BeTrue();
        options.GameManaged.Should().Be(Path.GetFullPath("game/Managed"));
    }

    private const string Usage = "usage: --mod <dir> --package <name> --item <id> [--dry-run] [--game-managed <dir>]";

    [TestMethod]
    public void UnknownArgumentIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.Options.Parse(["--mod", "m", "--package", "p", "--item", "1", "--verbose"]),
            $"unknown argument --verbose; {Usage}");
    }

    [TestMethod]
    [DataRow("--mod")]
    [DataRow("--package")]
    [DataRow("--item")]
    public void MissingRequiredArgumentIsRefused(string missing)
    {
        string[] all = ["--mod", "m", "--package", "p", "--item", "1"];
        var index = Array.IndexOf(all, missing);
        var args = all.Where((_, i) => i != index && i != index + 1).ToArray();

        Refusal.ShouldRefuse(() => Program.Options.Parse(args), Usage);
    }

    [TestMethod]
    public void FlagAsLastArgumentIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.Options.Parse(["--mod", "m", "--package", "p", "--item"]),
            $"--item needs a value; {Usage}");
    }

    [TestMethod]
    public void FlagWithEmptyValueIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.Options.Parse(["--mod", "", "--package", "p", "--item", "1"]),
            $"--mod needs a value; {Usage}");
    }

    [TestMethod]
    public void NonDigitItemIdIsRefused()
    {
        Refusal.ShouldRefuse(
            () => Program.Options.Parse(["--mod", "m", "--package", "p", "--item", "31453a"]),
            "item ID 31453a is not a number");
    }

    [TestMethod]
    public void OptionalFlagsDefaultToOff()
    {
        var options = Program.Options.Parse(["--mod", "mods/NaturalLighting", "--package", "naturallighting", "--item", "3145348939"]);

        options.DryRun.Should().BeFalse();
        options.GameManaged.Should().BeNull();
    }
}
