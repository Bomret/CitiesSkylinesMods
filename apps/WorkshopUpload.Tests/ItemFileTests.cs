using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class ItemFileTests
{
    [TestMethod]
    public void ItemFileHoldsExactlyTheUploadKeysInOrder()
    {
        var vdf = Program.BuildVdf("3145348939", "/tmp/content", "the description", "the change note");

        vdf.Should().Be(
            "\"workshopitem\"\n" +
            "{\n" +
            "\t\"appid\"\t\t\"255710\"\n" +
            "\t\"publishedfileid\"\t\t\"3145348939\"\n" +
            "\t\"contentfolder\"\t\t\"/tmp/content\"\n" +
            "\t\"changenote\"\t\t\"the change note\"\n" +
            "\t\"description\"\t\t\"the description\"\n" +
            "}\n");
        vdf.Should().NotContain("title").And.NotContain("previewfile").And.NotContain("visibility");
    }

    [TestMethod]
    public void ItemFileWritesEveryValueVerbatim()
    {
        var vdf = Program.BuildVdf("3145348939", @"C:\mods\content", "first line\nback\\slash “typographic”", "the change note");

        vdf.Should().Be(
            "\"workshopitem\"\n" +
            "{\n" +
            "\t\"appid\"\t\t\"255710\"\n" +
            "\t\"publishedfileid\"\t\t\"3145348939\"\n" +
            "\t\"contentfolder\"\t\t\"C:\\mods\\content\"\n" +
            "\t\"changenote\"\t\t\"the change note\"\n" +
            "\t\"description\"\t\t\"first line\nback\\slash “typographic”\"\n" +
            "}\n");
    }

    [TestMethod]
    [DataRow("plain")]
    [DataRow(@"C:\mods\content")]
    [DataRow("first line\nsecond line")]
    [DataRow("“typographic”")]
    public void QuoteWrapsTheValueAndEscapesNothing(string value)
    {
        Program.Quote(value).Should().Be("\"" + value + "\"");
    }
}
