using System.IO;
using System.Text.Json;

namespace Typair.Services;

internal static class AtomicJson
{
    public static void Write<T>(string path, T value)
    {
        // Keep the temporary file on the same volume and publish only a complete JSON document.
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            {
                JsonSerializer.Serialize(file, value, JsonSerializerOptions.Web);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
