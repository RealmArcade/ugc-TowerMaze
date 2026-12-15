using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private void AddInstructions(IGameAPI api)
    {
        api.AddInstructionsSection("Tower Maze",
            "Four identical mazes. You defend yours while simultaneously putting pressure on your enemy."
            + "You lose by leaking too many soldiers from your maze.");

        api.AddInstructionsSection("Drafting",
            "Use the build command to raise a blueprint on a platform. Pick a soldier to summon from its random draft.");

        api.AddInstructionsSection("Your soldiers",
            "A drafted soldier does two jobs. It stands and attacks incoming enemies (like a 'Tower'), and "
            + "it sends a clone of itself down the maze of the next opponent's maze (like a 'Creep').");

        api.AddInstructionsSection("Supply, wood, gold",
            "Purchase food to allocate more tower slots. Not leaking for an entire wave increases your streak count. "
            + "Streaking increases your gold income. Unspent resources also grant interest. "
            + "Spend resources on towers, equippable items, re-rolling items & towers, & swapping tower positions");

        api.AddInstructionsSection("Traits and recipes",
            "Every soldier you draft adds its faction to your board permanently. Each soldier's ability is disabled "
            + "until you have drafted the factions its recipe asks for, and the recipe is written on its card. "
            + "The ability then rides the swings of that soldier and of every clone it sends. Your counts are on "
            + "the leaderboard board.");

        api.AddInstructionsSection("Leaks and lives",
            "A creep that reaches the end of your road leaks, costs your team lives, and pays its owner a small "
            + "bounty. Every lap from the same creep penalizes you more. "
            + "Lives come back slowly while you stay leak free.");

        api.AddInstructionsSection("Spell Book",
            "Your builder avatar carries a spell book of offensive and defensive spells to rescue your maze or force your enemy to leak.");

        api.AddInstructionsSection("Tower positioning",
            "Some platforms have longer contact with the maze road than others, affecting a unit's attack time. Some platforms are larger than others, allowing more units to gain a benefit from an aura radius. "
            + "Creeps are grouped by platform when spawning into your enemy base. Consider both offensive and defensive positioning when placing your towers. Position can be corrected via 'merge', 'swap', or 'sell' buttons.");

        api.AddInstructionsSection("Tower merge",
            "Matching towers can be merged to increase their power and unlock their inventory slots. Both the type and hero level must match. "
            + "2x Level 1 towers becomes Level 3. 2x Level 3 towers becomes Level 9. Max level is 9.");

        api.AddInstructionsSection("The boss",
            "Every fifth wave is a boss encounter. It's cloned to all mazes but shares the same health pool, taking simultaneous damage from all players. "
            + "The team that lands the killing blow takes the bounty. Your smite spell can execute if timed correctly.");
    }
}
