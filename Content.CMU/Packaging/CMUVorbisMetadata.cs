using System.Security.Cryptography;
using System.Text.Json;
using NVorbis;

namespace Content.Packaging;

/// <summary>Read the expected server lengths from the original OGGs, independently of the ZIP.</summary>
internal static class CMUVorbisMetadata
{
    public static void Write(string source, string output)
    {
        var metadata = new Dictionary<string, object>(StringComparer.Ordinal);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var path in Directory.EnumerateFiles(source, "*.ogg", options))
        {
            var name = Path.GetRelativePath(source, path).Replace(Path.DirectorySeparatorChar, '/');
            using var stream = File.OpenRead(path);
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
            stream.Position = 0;

            // Match Robust.Shared.Audio.AudioLoading.AudioLoaderOgg.LoadAudioMetadata.
            using var reader = new VorbisReader(stream, false);
            reader.Initialize();
            metadata.Add(name, new { sha256, seconds = reader.TotalTime.TotalSeconds });
        }

        File.WriteAllText(output, JsonSerializer.Serialize(metadata));
    }
}
