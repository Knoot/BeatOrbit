using System;
using System.Collections.Generic;

namespace BeatOrbit;

internal static class DeathMarkerClusters
{
    internal static IReadOnlyList<OrbitDeathMarker> Merge(IReadOnlyList<OrbitDeathMarker>? markers, int graphSegments)
    {
        if (markers == null || markers.Count == 0) return Array.Empty<OrbitDeathMarker>();

        var segments = graphSegments > 0 ? Math.Min(graphSegments, 360) : 90;
        var counts = new int[segments, 2];
        var positions = new double[segments, 2];
        foreach (var marker in markers)
        {
            if (!float.IsFinite(marker.Position) || marker.Position < 0 || marker.Position > 1) continue;

            var nearest = (int)Math.Floor((double)marker.Position * segments + 0.5);
            var bucket = nearest % segments;
            var source = marker.Imported ? 1 : 0;
            // Average around the top of the circle without mixing opposite sides of the song.
            positions[bucket, source] += nearest == segments ? marker.Position - 1.0 : marker.Position;
            counts[bucket, source]++;
        }

        var result = new List<OrbitDeathMarker>();
        for (var bucket = 0; bucket < segments; bucket++)
        {
            for (var source = 0; source < 2; source++)
            {
                var count = counts[bucket, source];
                if (count == 0) continue;
                var position = positions[bucket, source] / count;
                if (position < 0) position += 1;
                result.Add(new OrbitDeathMarker((float)position, source == 1, counts[bucket, 1 - source] != 0));
            }
        }
        return result;
    }
}
