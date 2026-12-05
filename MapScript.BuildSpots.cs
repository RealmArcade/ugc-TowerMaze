using System.Numerics;

namespace Realm.Maps;

/// <summary>
/// Every build location the board carries, one coordinate per tower the terrain was authored to hold. Each zone
/// lists its own spots in the order they were placed on the terrain, and a tower raised near one of them snaps to
/// its center, so two towers never stand a hand width apart and a platform fills up one clear slot at a time.
/// </summary>
internal static class BuildSpots
{
    /// <summary>One array per zone, indexed by the zone the match seated the player in.</summary>
    public static readonly Vector2[][] Zones =
    {
        new Vector2[] // zone 1
        {
            new(-67.50f, 75.50f), new(-70.50f, 86.50f), new(-70.50f, 64.50f), new(-51.50f, 72.50f),
            new(-54.50f, 80.50f), new(-31.50f, 71.50f), new(-38.50f, 78.50f), new(-38.50f, 64.50f),
            new(-24.50f, 64.50f), new(-71.50f, 51.50f), new(-79.50f, 54.50f), new(-51.50f, 51.50f),
            new(-26.50f, 51.50f), new(-38.50f, 54.50f), new(-15.50f, 54.50f), new(-67.50f, 31.50f),
            new(-70.50f, 38.50f), new(-51.50f, 27.50f), new(-54.50f, 15.50f), new(-54.50f, 38.50f),
            new(-32.50f, 31.50f), new(-24.50f, 38.50f), new(-38.50f, 38.50f), new(-38.50f, 24.50f),
        },
        new Vector2[] // zone 2
        {
            new(52.50f, 76.50f), new(55.50f, 88.50f), new(55.50f, 64.50f), new(68.50f, 75.50f),
            new(65.50f, 86.50f), new(65.50f, 64.50f), new(32.50f, 71.50f), new(25.50f, 78.50f),
            new(25.50f, 64.50f), new(39.50f, 64.50f), new(28.50f, 51.50f), new(16.50f, 54.50f),
            new(39.50f, 54.50f), new(52.50f, 51.50f), new(73.50f, 51.50f), new(65.50f, 54.50f),
            new(33.50f, 31.50f), new(25.50f, 38.50f), new(39.50f, 24.50f), new(39.50f, 38.50f),
            new(52.50f, 27.50f), new(49.50f, 15.50f), new(49.50f, 38.50f), new(68.50f, 31.50f),
            new(65.50f, 38.50f),
        },
        new Vector2[] // zone 3
        {
            new(52.50f, -27.50f), new(49.50f, -39.50f), new(49.50f, -16.50f), new(33.50f, -32.50f),
            new(25.50f, -39.50f), new(39.50f, -39.50f), new(39.50f, -25.50f), new(68.50f, -32.50f),
            new(65.50f, -25.50f), new(28.50f, -52.50f), new(16.50f, -49.50f), new(39.50f, -49.50f),
            new(52.50f, -52.50f), new(73.50f, -52.50f), new(65.50f, -49.50f), new(32.50f, -72.50f),
            new(25.50f, -65.50f), new(25.50f, -79.50f), new(39.50f, -79.50f), new(52.50f, -77.50f),
            new(49.50f, -65.50f), new(55.50f, -89.50f), new(68.50f, -76.50f), new(65.50f, -65.50f),
            new(65.50f, -87.50f),
        },
        new Vector2[] // zone 4
        {
            new(-51.50f, -27.50f), new(-54.50f, -39.50f), new(-54.50f, -16.50f), new(-67.50f, -32.50f),
            new(-70.50f, -25.50f), new(-32.50f, -32.50f), new(-24.50f, -39.50f), new(-38.50f, -25.50f),
            new(-38.50f, -39.50f), new(-71.50f, -52.50f), new(-79.50f, -49.50f), new(-51.50f, -52.50f),
            new(-26.50f, -52.50f), new(-38.50f, -49.50f), new(-15.50f, -49.50f), new(-67.50f, -76.50f),
            new(-70.50f, -65.50f), new(-70.50f, -87.50f), new(-51.50f, -72.50f), new(-54.50f, -80.50f),
            new(-31.50f, -72.50f), new(-38.50f, -65.50f), new(-38.50f, -79.50f), new(-24.50f, -79.50f),
        },
    };

    /// <summary>Finds a zone’s build locations by index; an index the board never uses answers none.</summary>
    public static Vector2[] Of(int zone) =>
        zone >= 0 && zone < Zones.Length ? Zones[zone] : System.Array.Empty<Vector2>();
}
