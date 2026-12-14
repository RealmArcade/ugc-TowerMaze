using System;
using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

internal static class BuildSpots
{
    private static readonly int[][] Counts =
    [
        [3, 2, 3, 2, 1, 3, 3, 2, 4],
        [3, 3, 2, 3, 1, 2, 4, 2, 3],
        [3, 2, 4, 3, 1, 2, 3, 3, 2],
        [3, 2, 4, 2, 1, 3, 2, 3, 3],
    ];

    public static Vector2[][] PlatformsOf(IGameAPI api, int zone)
    {
        if (zone < 0 || zone >= Counts.Length)
            return Array.Empty<Vector2[]>();

        int[] counts = Counts[zone];
        var platforms = new Vector2[counts.Length][];
        for (int platform = 0; platform < counts.Length; platform++)
        {
            var spots = new List<Vector2>(counts[platform]);
            for (int index = 0; index < counts[platform]; index++)
            {
                string name = Name(zone, platform, index);
                if (!api.HasCoordinate(name))
                {
                    api.BroadcastMessage("Tower Maze: the terrain has no coordinate named " + name + ".");
                    continue;
                }

                Vector3 center = api.GetCoordinate(name).Center;
                spots.Add(new Vector2(center.X, center.Z));
            }

            platforms[platform] = spots.ToArray();
        }

        return platforms;
    }

    private static string Name(int zone, int platform, int index) =>
        $"Zone{zone + 1}_Platform{platform + 1}_Build{index + 1}";
}
