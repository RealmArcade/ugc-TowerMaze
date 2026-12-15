using Realm.MapAPI;

namespace Realm.Maps;

public partial class MapScript
{
    private void AddInstructions(IGameAPI api)
    {
        api.AddInstructionsSection("Tower Maze",
            "Four identical mazes in a ring. You defend yours and send soldiers down somebody else's. "
            + "The only way to lose is to let too many soldiers leave your maze alive.");

        api.AddInstructionsSection("Drafting",
            "Use the build command to raise a blueprint anywhere the ground allows one. Its card shows the first "
            + "three soldiers of a shuffled list of all thirty. Picking one raises that soldier on the spot - it "
            + "stands up immediately, no site and no waiting. That single pick is the whole draft: one soldier, "
            + "one choice. A blueprint costs no wood to place. Each reroll shows the next three names on the list "
            + "for 5 wood, and every reroll on the same blueprint costs 5 wood more than the last.");

        api.AddInstructionsSection("Your soldier",
            "A drafted soldier does two jobs with the same stats. It stands where you raised it, forever, and "
            + "fights whatever comes down your maze with its own damage, reach and attack speed; nothing can hurt "
            + "it while it stands guard, and it cannot be walked off its pad. Every wave, it also sends a clone of "
            + "itself down the maze of the opponent you are pointed at, and those clones carry the same health, "
            + "armour, speed, passive and ability into the enemy's maze.");

        api.AddInstructionsSection("Food, wood, gold",
            "Food is the supply in your header: every blueprint and every tower holds one of it, and you start with two. It never arrives "
            + "on its own - your builder's buy food card is the only way to get more. The first purchase costs 100 gold, "
            + "each later one costs the last price plus 25 and then a quarter more, rounded up to the next 50 gold, and "
            + "every purchase is two more food, up to a maximum of 24, where the buy food card turns off. Gold also pays "
            + "for the towers you raise: each tower costs 40 gold. The builder can also spend 100 gold on a random item: "
            + "it goes into the builder's inventory, and the purchase is refused when the inventory is full. Wood pays "
            + "for rerolls, swaps and merges: a reroll starts at 5 wood, a swap costs 50 wood, and a merge costs 100 wood.");

        api.AddInstructionsSection("Traits and recipes",
            "Every soldier you draft adds its faction to your board permanently. Each soldier's ability stays off "
            + "until you have drafted the factions its recipe asks for, and the recipe is written on its card. "
            + "The ability then rides the swings of that soldier and of every clone it sends. Your counts are on "
            + "the leaderboard board.");

        api.AddInstructionsSection("Leaks and lives",
            "A clone that reaches the end of your road leaks, costs your team lives, and pays its owner a small "
            + "bounty, then teleports into the next maze on the circuit. Every lap makes the next leak hurt more. "
            + "Lives come back slowly while you stay leak free.");

        api.AddInstructionsSection("The shrine",
            "Your builder avatar carries a spell book of ten spells and one smite. They all draw on one mana bar, "
            + "so the real choice is which moment you spend it on. Defence lands in your zone, the two offence "
            + "spells only in your opponent's zone, and smite only executes a boss. The spell book opens its own "
            + "page of cards until the close spell book card puts the page away. The avatar can still move while "
            + "the book is open.");

        api.AddInstructionsSection("Soldier swap",
            "Every soldier carries one swap card: cast it on another of your finished soldiers to exchange their "
            + "places for 50 wood. One cast starts a 60 second clock that covers every soldier you own, so pick the pair "
            + "worth moving.");

        api.AddInstructionsSection("Tower merge",
            "Every finished tower carries one merge card. Cast it on another of your finished towers of the same type "
            + "and level: that tower is consumed, its population comes back, and the tower you cast from rises to three "
            + "times that level. 1x + 1x makes 3x, and 3x + 3x makes 9x, which is the highest level. Merging costs "
            + "100 wood, and a tower never gains experience: only a merge raises its level. Each level raises the tower's "
            + "stats and the clone it sends each wave, but never the number of clones. 1x holds one inventory slot, 3x "
            + "holds two, and 9x holds all six.");

        api.AddInstructionsSection("Selling a tower",
            "Every finished tower carries one sell card. It destroys that tower, frees its food and pays back 75% "
            + "of the gold paid for it. A merge carries its price over: a 3x tower holds two towers and a 9x tower "
            + "holds four, so selling a merged tower returns two or four towers' gold.");

        api.AddInstructionsSection("The boss",
            "Every fifth wave a clone of a soldier somebody drafted walks all four mazes at four times size on one "
            + "shared health pool. Any damage to any copy comes off that pool. The team that lands the killing "
            + "blow takes the bounty.");
    }
}
