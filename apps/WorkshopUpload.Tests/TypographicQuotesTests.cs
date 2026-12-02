using AwesomeAssertions;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class TypographicQuotesTests
{
    [TestMethod]
    [DataRow("\"start", "“start")]
    [DataRow("a \"space", "a “space")]
    [DataRow("a\t\"tab", "a\t“tab")]
    [DataRow("a\n\"newline", "a\n“newline")]
    [DataRow("(\"paren", "(“paren")]
    [DataRow("[\"bracket", "[“bracket")]
    [DataRow("{\"brace", "{“brace")]
    public void QuoteAtStartOrAfterWhitespaceOrOpeningBracketOpens(string text, string expected)
    {
        Program.ToTypographicQuotes(text).Should().Be(expected);
    }

    [TestMethod]
    [DataRow("letter\"", "letter”")]
    [DataRow("end.\"", "end.”")]
    [DataRow("**bold**\"", "**bold**”")]
    [DataRow("\"\"", "“”")]
    public void QuoteEverywhereElseCloses(string text, string expected)
    {
        Program.ToTypographicQuotes(text).Should().Be(expected);
    }

    [TestMethod]
    public void TextWithoutStraightQuotesIsUnchanged()
    {
        const string text = "It's a “typographic” line\twith 'single' quotes\nand\r\nline endings.";

        Program.ToTypographicQuotes(text).Should().Be(text);
    }

    [TestMethod]
    public void EveryOtherCharacterAndTheLengthStay()
    {
        const string text = "Set **\"Sun shafts\"** to \"on\" (see \"Settings\").";

        var result = Program.ToTypographicQuotes(text);

        result.Should().Be("Set **”Sun shafts”** to “on” (see “Settings”).");
        result.Should().HaveLength(text.Length);
    }
}
