using System.Text;
using Typair.Models;
using Typair.Services;

namespace Typair.Tests;

public class PasteTextTests
{
    [Fact]
    public void LimitCountsUtf8BytesBeforeNewLineConversion()
    {
        string text = new string('中', 21844) + "ab\r\n";
        Assert.Equal(65536, Encoding.UTF8.GetByteCount(text));
        Assert.Null(PasteText.ValidateAndNormalize(text, out var normalized));
        Assert.EndsWith("ab\n", normalized);
        Assert.Equal(PasteResult.TextTooLong, PasteText.ValidateAndNormalize(text + "x", out _));
    }

    [Theory]
    [InlineData(null, PasteResult.EmptyText)]
    [InlineData("", PasteResult.EmptyText)]
    [InlineData("a\0b", PasteResult.InvalidControlCharacter)]
    [InlineData("\u001b", PasteResult.InvalidControlCharacter)]
    [InlineData("\b", PasteResult.InvalidControlCharacter)]
    [InlineData("\u007f", PasteResult.InvalidControlCharacter)]
    [InlineData("\u0085", PasteResult.InvalidControlCharacter)]
    public void InvalidTextIsRejectedAsAWhole(string? text, PasteResult expected)
    {
        Assert.Equal(expected, PasteText.ValidateAndNormalize(text, out var normalized));
        Assert.Empty(normalized);
    }

    [Fact]
    public void OnlyCrAndLfAreNormalized()
    {
        const string prefix = "  中👩\u200d💻✈\ufe0f\t\\n\\t";
        const string text = prefix + "\r\n\r\nA\rB\n  ";
        Assert.Null(PasteText.ValidateAndNormalize(text, out var normalized));
        Assert.Equal(prefix + "\n\nA\nB\n  ", normalized);
        Assert.Equal(prefix + "\r\n\r\nA\r\nB\r\n  ", PasteText.ToPlatformNewLines(normalized, "\r\n"));
        Assert.Equal(normalized, PasteText.ToPlatformNewLines(normalized, "\n"));
    }

    [Fact]
    public void WhitespaceIsNotEmpty()
    {
        Assert.Null(PasteText.ValidateAndNormalize("  \t ", out var normalized));
        Assert.Equal("  \t ", normalized);
    }
}
