namespace Typair.Models;

public enum PasteResult
{
    Pasted,
    CopiedOnly,
    ClipboardWriteFailed,
    Duplicate,
    Paused,
    InvalidMessageId,
    EmptyText,
    TextTooLong,
    InvalidControlCharacter,
    Submitted
}
