using System.Diagnostics;
using System.Threading.Tasks;
using Typair.Services;

namespace Typair.Desktop.Platform;

internal sealed class UnsupportedPlatformBridge : IPlatformBridge
{
    public ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
    {
        Trace.TraceWarning("当前平台尚未实现剪贴板写入和自动粘贴，目前支持 Windows 和 macOS。");
        return ValueTask.FromResult(false);
    }

    public ValueTask<bool> TryTriggerPasteAsync() => ValueTask.FromResult(false);

    public ValueTask<bool> TryTriggerEnterAsync() => ValueTask.FromResult(false);
}
