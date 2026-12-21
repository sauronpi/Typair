using System.Threading.Tasks;

namespace Typair.Services;

public interface IPlatformBridge
{
    ValueTask<bool> TryWriteClipboardAsync(string normalizedText);
    ValueTask<bool> TryTriggerPasteAsync();
    ValueTask<bool> TryTriggerEnterAsync();
}
