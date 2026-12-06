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
            "Use the build command to raise a blueprint anywhere the ground allows one. Selecting the blueprint "
            + "offers three towers on its card, each drawn from your remaining deck, and picking one raises that "
            + "tower where the blueprint stood. The tower then drafts the creep it will send, and a tower that has "
            + "not picked its creep is disabled and does nothing.");

        api.AddInstructionsSection("Food, wood, gold",
            "Food is the supply in your header: every tower holds one of it, you start with two, and the cap "
            + "grows on a timer or with wood. Wood also buys star levels (a star makes the tower send one more "
            + "creep each wave). Gold buys experience for the selected tower and rerolls.");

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
            + "spells only in your opponent's zone, and smite only executes a boss. The spell book opens its own "
            + "page of cards, and holds the avatar still until the cancel card, or the book card again, puts the "
            + "page away and gives the move orders back.");

        api.AddInstructionsSection("Tower swap",
            "Every tower carries one swap card: cast it on another of your finished towers to exchange their places. "
            + "One cast starts a 60 second clock that covers every tower you own, so pick the pair worth moving.");

        api.AddInstructionsSection("The boss",
            "Every fifth wave a clone of a creep somebody drafted walks all four mazes at four times size on one "
            + "shared health pool. Any damage to any copy comes off that pool. The team that lands the killing "
            + "blow takes the bounty.");
    }
}
