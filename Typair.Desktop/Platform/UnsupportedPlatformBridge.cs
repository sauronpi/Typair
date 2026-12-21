using System.Diagnostics;
using System.Threading.Tasks;
using Typair.Services;

namespace Typair.Desktop.Platform;

internal sealed class UnsupportedPlatformBridge : IPlatformBridge
{
    public ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
    {
        Trace.TraceWarning("当前平台尚未实现剪贴板写入和自动粘贴，仅支持 Windows。");
        return ValueTask.FromResult(false);
    }

    public ValueTask<bool> TryTriggerPasteAsync() => ValueTask.FromResult(false);

    public ValueTask<bool> TryTriggerEnterAsync() => ValueTask.FromResult(false);
}
