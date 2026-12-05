using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Every build location the board carries, one terrain coordinate per tower the terrain was authored to hold. Each
/// zone names its platforms <c>Zone#_Platform#_Build#</c> in the order they were placed on the terrain, and a tower
/// raised near one of them snaps to its center, so two towers never stand a hand width apart and a platform fills up
/// one clear slot at a time.
/// </summary>
internal static class BuildSpots
{
    /// <summary>How many build coordinates each of a zone’s nine platforms carries, so a gap in the terrain is reported rather than skipped.</summary>
    private static readonly int[][] Counts =
    [
        [3, 2, 3, 2, 1, 3, 3, 2, 4], // zone 1
        [3, 3, 2, 3, 1, 2, 4, 2, 3], // zone 2
        [3, 2, 4, 3, 1, 2, 3, 3, 2], // zone 3
        [3, 2, 4, 2, 1, 3, 2, 3, 3], // zone 4
    ];

    /// <summary>Finds a zone’s build locations by reading its authored coordinates; an index the board never uses answers none.</summary>
    public static Vector2[] Of(IGameAPI api, int zone)
    {
        if (zone < 0 || zone >= Counts.Length)
            return [];

        int[] counts = Counts[zone];
        var spots = new List<Vector2>();
        for (int platform = 0; platform < counts.Length; platform++)
        {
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
        }

        return spots.ToArray();
    }

    /// <summary>The coordinate a zone’s spot is authored under, such as <c>Zone1_Platform2_Build3</c>.</summary>
    private static string Name(int zone, int platform, int index) =>
        $"Zone{zone + 1}_Platform{platform + 1}_Build{index + 1}";
}
