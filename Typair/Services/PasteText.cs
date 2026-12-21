using System;
using System.Text;
using Typair.Models;

namespace Typair.Services;

public static class PasteText
{
    // Count the decoded payload before folding CRLF pairs into a single character.
    public static PasteResult? ValidateAndNormalize(string? text, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrEmpty(text))
            return PasteResult.EmptyText;
        if (Encoding.UTF8.GetByteCount(text) > 65536)
            return PasteResult.TextTooLong;

        foreach (char c in text)
        {
            if (char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
                return PasteResult.InvalidControlCharacter;
        }

        normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        return null;
    }

    public static string ToPlatformNewLines(string normalizedText, string newLine) =>
        normalizedText.Replace("\n", newLine, StringComparison.Ordinal);
}
