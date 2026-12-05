using System.Numerics;
using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>
/// Every build location the board carries, one terrain coordinate per tower the terrain was authored to hold. Each zone
/// names its own spots <c>Zone#_Build_#</c> in the order they were placed on the terrain, and a tower raised near one
/// of them snaps to its center, so two towers never stand a hand width apart and a platform fills up one clear slot at
/// a time.
/// </summary>
internal static class BuildSpots
{
    /// <summary>How many build coordinates each zone carries, so a gap in the terrain is reported rather than skipped.</summary>
    private static readonly int[] Counts = [24, 25, 25, 24];

    /// <summary>Finds a zone’s build locations by reading its authored coordinates; an index the board never uses answers none.</summary>
    public static Vector2[] Of(IGameAPI api, int zone)
    {
        if (zone < 0 || zone >= Counts.Length)
            return [];

        var spots = new List<Vector2>(Counts[zone]);
        for (int index = 0; index < Counts[zone]; index++)
        {
            string name = Name(zone, index);
            if (!api.HasCoordinate(name))
            {
                api.BroadcastMessage("Tower Maze: the terrain has no coordinate named " + name + ".");
                continue;
            }

            Vector3 center = api.GetCoordinate(name).Center;
            spots.Add(new Vector2(center.X, center.Z));
        }

        return spots.ToArray();
    }

    /// <summary>The coordinate a zone's spot is authored under, such as <c>Zone1_Build_A</c>.</summary>
    private static string Name(int zone, int index) => $"Zone{zone + 1}_Build_{(char)('A' + index)}";
}
