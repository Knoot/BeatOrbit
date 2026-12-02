using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IPA.Loader;
using IPA.Utilities;

namespace BeatOrbit;

internal sealed class BeatmapScannerSource
{
    private const int Format = 1;
    private const int MaxArrayLength = 1_000_000;
    private const int MaxKeyBytes = 1024;
    private const int ChunkSize = 1024;
    private readonly string? _identity;

    internal bool IsAvailable => _identity != null;

    internal BeatmapScannerSource(PluginMetadata? plugin, Assembly? assembly)
    {
        if (assembly == null || plugin == null || plugin.HVersion < new Hive.Versioning.Version("1.7.0")) return;
        var hash = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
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
            catch (InvalidDataException) { return Array.Empty<float>(); }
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

        var target = Encoding.UTF8.GetBytes(key);
        Span<byte> keyBuffer = stackalloc byte[MaxKeyBytes];
        for (var i = 0; i < entries; i++)
        {
            token.ThrowIfCancellationRequested();
            // BinaryWriter prefixes the UTF-8 byte count as a 7-bit encoded integer.
            var length = (int)reader.ReadByte();
            if ((length & 0x80) != 0)
                length = (length & 0x7f) | (reader.ReadByte() << 7);
            if (length > MaxKeyBytes || length > file.Length - file.Position)
                return Array.Empty<float>();
            var keyBytes = keyBuffer.Slice(0, length);
            for (var read = 0; read < length;)
            {
                var count = file.Read(keyBytes.Slice(read));
                if (count == 0) throw new EndOfStreamException();
                read += count;
            }
            var match = keyBytes.SequenceEqual(target);
            SkipArray(reader, sizeof(double));
            if (!match)
            {
                for (var array = 0; array < 3; array++) SkipArray(reader, sizeof(float));
                continue;
            }

            var timeCount = ReadArrayLength(reader, sizeof(float));
            var timeStart = file.Position;
            file.Seek((long)timeCount * sizeof(float), SeekOrigin.Current);
            if (tech) SkipArray(reader, sizeof(float));
            if (timeCount == 0 || ReadArrayLength(reader, sizeof(float)) != timeCount) return Array.Empty<float>();
            var valueStart = file.Position;

            // Read matching chunks from the two arrays on the same open file.
            Span<float> times = stackalloc float[ChunkSize];
            var values = new float[segments];
            var hasValue = false;
            for (var start = 0; start < timeCount; start += ChunkSize)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(ChunkSize, timeCount - start);
                var offset = (long)start * sizeof(float);
                file.Position = timeStart + offset;
                for (var j = 0; j < count; j++) times[j] = reader.ReadSingle();
                token.ThrowIfCancellationRequested();

                file.Position = valueStart + offset;
                for (var j = 0; j < count; j++)
                {
                    var value = reader.ReadSingle();
                    var time = times[j];
                    if (!float.IsFinite(time) || !float.IsFinite(value) || time < 0 || time > duration || value < 0) continue;
                    var segment = Math.Max(0, Math.Min(segments - 1, (int)Math.Ceiling((double)time * segments / duration) - 1));
                    values[segment] = Math.Max(values[segment], value);
                    hasValue = true;
                }
            }
            return hasValue ? values : Array.Empty<float>();
        }
        return Array.Empty<float>();
    }

    private static int ReadArrayLength(BinaryReader reader, int elementBytes)
    {
        var length = reader.ReadInt32();
        if (length is < 0 or > MaxArrayLength) throw new InvalidDataException("Invalid scanner cache array size.");
        if ((long)length * elementBytes > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new EndOfStreamException();
        return length;
    }

    private static void SkipArray(BinaryReader reader, int elementBytes)
    {
        var bytes = (long)ReadArrayLength(reader, elementBytes) * elementBytes;
        reader.BaseStream.Seek(bytes, SeekOrigin.Current);
    }
}
