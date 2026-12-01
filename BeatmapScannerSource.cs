using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using IPA.Loader;
using IPA.Utilities;

namespace BeatOrbit;

internal sealed class BeatmapScannerSource
{
    private const int Format = 1;
    private const int MaxArrayLength = 1_000_000;
    private readonly string? _identity;

    internal bool IsAvailable => _identity != null;

    internal BeatmapScannerSource()
    {
        var plugin = PluginManager.GetPluginFromId("BeatmapScanner");
        if (plugin?.Assembly == null || plugin.HVersion < new Hive.Versioning.Version("1.7.0")) return;
        var hash = plugin.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "AnalyzerHash")?.Value;
        if (!string.IsNullOrEmpty(hash))
            _identity = $"{Format}|{hash}";
    }

    internal Task<float[]> ReadAsync(BeatmapKey beatmap, float duration, int segments, bool tech, CancellationToken token)
    {
        const string prefix = "custom_level_";
        var id = beatmap.levelId;
        if (_identity == null || !float.IsFinite(duration) || duration <= 0 ||
            id == null || !id.StartsWith(prefix, StringComparison.Ordinal) || id.Length != prefix.Length + 40)
            return Task.FromResult(Array.Empty<float>());

        var hash = id.Substring(prefix.Length);
        if (!hash.All(Uri.IsHexDigit)) return Task.FromResult(Array.Empty<float>());

        // The Normal entry uses nominal song time, including when the run is sped up or slowed down.
        var key = $"{beatmap.beatmapCharacteristic.serializedName}|{beatmap.difficulty}|Normal";
        var directory = Path.Combine(UnityGame.UserDataPath, "BeatmapScanner", "Cache");
        return Task.Run(() =>
        {
            try
            {
                var identity = Path.Combine(directory, "version.txt");
                if (!File.Exists(identity) || File.ReadAllText(identity) != _identity)
                    return Array.Empty<float>();

                var values = ReadSegments(Path.Combine(directory, hash.ToUpperInvariant() + ".dat"),
                    key, duration, segments, tech, token);
                return File.Exists(identity) && File.ReadAllText(identity) == _identity ? values : Array.Empty<float>();
            }
            catch (IOException) { return Array.Empty<float>(); }
            catch (UnauthorizedAccessException) { return Array.Empty<float>(); }
        }, token);
    }

    private static float[] ReadSegments(string path, string key, float duration, int segments, bool tech, CancellationToken token)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new BinaryReader(file);
        if (file.Length > 128L * 1024 * 1024 || reader.ReadInt32() != Format) return Array.Empty<float>();
        var entries = reader.ReadInt32();
        if (entries is < 1 or > 1024) return Array.Empty<float>();

        for (var i = 0; i < entries; i++)
        {
            token.ThrowIfCancellationRequested();
            var match = reader.ReadString() == key;
            SkipArray(reader, sizeof(double));
            if (!match)
            {
                for (var array = 0; array < 3; array++) SkipArray(reader, sizeof(float));
                continue;
            }

            var times = new float[ReadLength(reader)];
            for (var j = 0; j < times.Length; j++) times[j] = reader.ReadSingle();
            if (tech) SkipArray(reader, sizeof(float));
            if (times.Length == 0 || ReadLength(reader) != times.Length) return Array.Empty<float>();

            var values = new float[segments];
            var hasValue = false;
            for (var j = 0; j < times.Length; j++)
            {
                if ((j & 1023) == 0) token.ThrowIfCancellationRequested();
                var value = reader.ReadSingle();
                var time = times[j];
                if (!float.IsFinite(time) || !float.IsFinite(value) || time < 0 || time > duration || value < 0) continue;
                var segment = Math.Max(0, Math.Min(segments - 1, (int)Math.Ceiling((double)time * segments / duration) - 1));
                values[segment] = Math.Max(values[segment], value);
                hasValue = true;
            }
            return hasValue ? values : Array.Empty<float>();
        }
        return Array.Empty<float>();
    }

    private static int ReadLength(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        return length is >= 0 and <= MaxArrayLength ? length : throw new InvalidDataException("Invalid scanner cache array size.");
    }

    private static void SkipArray(BinaryReader reader, int elementBytes)
    {
        var bytes = (long)ReadLength(reader) * elementBytes;
        if (bytes > reader.BaseStream.Length - reader.BaseStream.Position) throw new EndOfStreamException();
        reader.BaseStream.Seek(bytes, SeekOrigin.Current);
    }
}
