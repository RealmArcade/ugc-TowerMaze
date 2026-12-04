using Realm.MapAPI;

namespace Realm.Maps;

/// <summary>The rules page the help panel opens on.</summary>
public partial class MapScript
{
    private void AddInstructions(IGameAPI api)
    {
        api.AddInstructionsSection("Tower Maze",
            "Four identical mazes in a ring. You defend yours and send creeps down somebody else's. "
            + "The only way to lose is to let too many creeps leave your maze alive.");

        api.AddInstructionsSection("Drafting",
            "Pick a tower on a free pedestal, then pick the creep that tower will send. A tower that has not "
            + "picked its creep is disabled and does nothing. Your current tower options are listed in chat, "
            + "numbered to match the three draft buttons on the pedestal.");

        api.AddInstructionsSection("Food, wood, gold",
            "Food is spent to place towers: one is granted free on a timer, and more can be bought with wood. "
            + "Wood also buys star levels (a star makes the tower send one more creep each wave). Gold buys "
            + "experience for the selected tower and rerolls.");

        api.AddInstructionsSection("Traits and recipes",
            "Every creep you bind adds its faction to your board permanently. Each tower's ability stays off "
            + "until you have drafted the factions its recipe asks for; the recipe is written on the tower's card. "
            + "Your counts are on the leaderboard board.");

        api.AddInstructionsSection("Leaks and lives",
            "A creep that reaches the end of your road leaks, costs your team lives, and pays its owner a small "
            + "bounty, then teleports into the next maze on the circuit. Every lap makes the next leak hurt more. "
            + "Lives come back slowly while you stay leak free.");

        api.AddInstructionsSection("The shrine",
            "Your builder avatar carries a spell book of ten spells and one smite. They all draw on one mana bar, "
            + "so the real choice is which moment you spend it on. Defence lands in your zone, the two offence "
            + "spells only in your opponent's zone, and smite only executes a boss.");

        api.AddInstructionsSection("The boss",
            "Every fifth wave a clone of a creep somebody drafted walks all four mazes at four times size on one "
            + "shared health pool. Any damage to any copy comes off that pool. The team that lands the killing "
            + "blow takes the bounty.");
    }
}
