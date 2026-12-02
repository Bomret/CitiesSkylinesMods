using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class DescriptionDifferenceTests
{
    private const string Expected = "[h1]Natural Lighting[/h1]\nRealistic lighting.\n";

    [TestMethod]
    [DataRow("[h1]Natural Lighting[/h1]\r\nRealistic lighting.\r\n")]
    [DataRow("[h1]Natural Lighting[/h1]\rRealistic lighting.\r")]
    [DataRow("[h1]Natural Lighting[/h1]  \nRealistic lighting.\t\n")]
    [DataRow("[h1]Natural Lighting[/h1]\nRealistic lighting.\n\n\n")]
    public void CopyDifferingOnlyInLineEndingsOrTrailingWhitespaceMatches(string live)
    {
        SteamWebApi.FindDescriptionDifference(live, Expected).Should().BeNull();
    }

    [TestMethod]
    [DataRow(
        "[h1]Natural Lighting[/h1] Realistic lighting.",
        "line 1 reads \"[h1]Natural Lighting[/h1] Realistic lighting.\" instead of \"[h1]Natural Lighting[/h1]\"")]
    [DataRow(
        "[h1]Natural Lighting[/h1]\nRealistic shadows.\n",
        "line 2 reads \"Realistic shadows.\" instead of \"Realistic lighting.\"")]
    [DataRow(
        "  [h1]Natural Lighting[/h1]\nRealistic lighting.\n",
        "line 1 reads \"  [h1]Natural Lighting[/h1]\" instead of \"[h1]Natural Lighting[/h1]\"")]
    [DataRow(
        "[h1]Natural Lighting[/h1]\n",
        "it has 1 lines instead of 2")]
    public void FirstDifferenceIsNamed(string live, string difference)
    {
        SteamWebApi.FindDescriptionDifference(live, Expected).Should().Be(difference);
    }

    [TestMethod]
    public void ExcerptOverSixtyCharactersIsCut()
    {
        var difference = SteamWebApi.FindDescriptionDifference(new string('a', 61), new string('b', 61));

        difference.Should().Be($"line 1 reads \"{new string('a', 60)}…\" instead of \"{new string('b', 60)}…\"");
    }

    [TestMethod]
    public void ExcerptOfSixtyCharactersIsWhole()
    {
        var difference = SteamWebApi.FindDescriptionDifference(new string('a', 60), new string('b', 60));

        difference.Should().Be($"line 1 reads \"{new string('a', 60)}\" instead of \"{new string('b', 60)}\"");
    }
}
