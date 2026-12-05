# Current design

Plain language, no formulas, no lore.

---

## Elevator pitch

Tower defense with pre-defined static Maze. Each decision simultaneously defines the creeps to spawn against your enemies
and the towers to defend you. Towers and Creeps have various upgrade paths and ability unlocks via asymmetric recipe via named synergies.
Each player controls one of four zones, which can be set up as FFA or 2v2. Leaked creeps move on to your ally's maze and back to
you in an endless circuit until killed. Loss occurs for the team as a whole if total count of leaked creeps within allied zones overruns a threshold.
Entities can have equipped items which grant RPG stats. All unit (tower and creep) stats and abilities scale from formulas using these RPG stats as coefficients.

---

## Possible player fantasies fulfilled by the game

The fantasies the rules are built to deliver. Each one is reachable by a different route, and none of
them is the "correct" way to play.

- **The tide.** Numbers as a strategy: a late board sending a full wave down the road and burying
  somebody.
- **The carry.** One tower that becomes the whole plan, fed all resources for upgrades until it does most of
  the work on its own, with the rest of the board takes a supportive role.
- **The planner.** Finding the most efficient build by min maxing every lever
- **The reader.** Building to counter your opponents.
- **The comeback.** Surviving the bad round and climbing back into the match instead of being deleted
  from it.
- **The teammate.** Splitting offence and support with an ally. Shared win condition.

---

## Resources
- **Gold** - Granted leaks, and streaks. Also obtained from boss bounty and interest.
 Spent on rerolls during a draft starting at 100 per reroll, increasing permanently by 50% per reroll
 Spent on XP purchase in 100XP increments towards a HeroLevel for the selected tower at 100 gold == 100 XP
 
 Obtained automatically at rate of (25 X wave_count + 10% per streak count) at start of new wave.
 Leaking grants the attacking player 5 gold and 5 wood per leak.
  
- **Wood** - Used to purchase food upgrades or star-level upgrades. (spend and gain values are tunable). 1st star level costs 25 wood and cost increases by 50% with each additional star (same tower or different tower). Additional food costs 400 wood.
	Obtained automatically at rate of 25 per start of new wave. Also obtained from boss bounty, leaks, and interest.
- **Food** - Spent to draft new units. Purchaseable for wood. Granted freely on a timer, starting at 1. The formula for each additional granted food is {{previous_food_seconds}}*1.30 + .3 // .3==20s. This would grant the 14th tower at approximately 29 minutes.

- **A tower can be bought and placed mid-round.** There is no build phase and food does not wait for the round
	clock, so a purchase can answer the wave that just walked in — at the price of whatever leaked while the player
	was deciding. Waiting to see is a real risk, not a free option.
- **Your income never depends on what your enemies build.** Nothing is paid to you per creep they send,
  so an enemy cannot starve you by building small or inflate you by building big.
- **Streak** A bonus gold bounty each round for being leak free, multiplied by the length of the streak (resets if you leak a creep)
- **Interest** A bonus % periodic bounty for unspent resources (1% bonus added at the end of each wave for total unspent gold and wood, no interest for unspent food)
- **Spend or save is a standing decision, and is one source of comeback.** Banking earns interest, but
  banking is only safe while your board isn't leaking. A player in danger has to turn
  savings into power right now, and that burst can re-order the whole table in one round — which in turn makes
  everyone else decide whether to spend or watch their lead shrink. Neither answer is always correct.
- **Every draft is meant to move the whole board.** Well chosen pieces will unlock abilities, poorly chosen will remain unactivated. Different scaling conditions makes some upgrades more impactful than others.
- **The comeback is usually one piece, and the piece is different every game.** Random drafts force every player into
  a build they did not plan, so the way back into a match is not "better mechanics" it's "draft the combo
  that switches my board on". That piece is identified by reading your own board, and it changes from game to game, so the skill is working out your own missing piece rather than memorising
  a build order. Its timing is set by resources: rerolls cost gold, the next draft costs patience, and both come slower to a player who is behind.
- **Allies have separate wallets and cannot share resources or bounties** 
- **Every number here is a starting point.** Rates, costs and thresholds are expected to move in playtesting.
  What is meant to hold is the structure

## Neutral Encounters
- **Triggered on a repeated timer as a modulus of wave counts** Every 5 waves (tunable).
- **A boss is spawned along with the standard creep waves that spawn each round**
- **Auto-Generated** A random creep is selected from all players spawnable creeps (so that the boss changes each spawn but doesn't need to be coded as a separate unit). It is spawned as a clone of that creep under a separate neutral player which is an enemy to all seated players. It keeps the hero-level & soulbound tower item of the cloned creep. If the cloned creep has a 'star level' instead of making additional boss clones, it multiplies the boss hero-level by that amount. Its 3d model is set to 4x standard size to make it an obvious boss. Its starting health is calculated by aggregating the sum total max health of all spawning creeps that round.
- **Movement** A copy of same boss is sent to all zones simultaneously and continues leaking and teleporting following standard creep pathing rules, so it will teleport to allied zones.
- **Kill Mechanic** All copies of the same boss share the same global health pool, damage from any local boss from that zone's towers contributes to damage across the global pool and the correct global health is shown on each local boss health bar. The first boss to die erases the other boss copies, granting the bounty to the killer's team as a split bounty. Each player has a 'smite' ability as a last-hit execution skill shot. The 'smite' does zero damage if it's not an execute so allied players get no benefit from timing their smites simultaneously.
- **Bounty** Bounty is 100 Gold, 100 Wood, and 100 flat XP to each owned tower. Bounty is split between allies.
- **The boss is a comeback lever.** All teams are competing for the last-hit, it is a mix of luck and skill, and only 1 team receives a bounty. Although the strongest team has a statistical advantage, any team can claim the prize.

## The map and placement

- **Fixed and hand-authored.** Symmetrical by design. No maze building, no blocking, no rerouting, no
  path pressure of any kind.
- **One zone per player:** walls, one entrance, one exit, and a single road between them.
- **Build spots are fixed and placed along the road.** A spot's value is what stretch of road it can
  see: a spot that sees a long stretch, or sees the same stretch twice, is better than one that catches
  a corner briefly. No random spot bonuses, no spot upgrades.
- **Fewer spots than a player could fill.** Around 25 per zone (tunable) against a
  board of about fifteen towers, so placing them is a choice and the map is not a wall of towers.
- **Patch sizes vary.** Some clusters are tight enough that auras overlap; some are strung along a long
  stretch for coverage. That is what makes proximity matter at all. Aura sizes (creeps or towers) are typically a 2 unit radius.
- **Tower Placement** There are 9 pre-defined static buildable platforms that are the same every game. They're sized differently (1 - 4 tower locations) so that some platforms have room for more towers for aura sharing than others. Platforms are generally not close enough to share auras across to other platforms.

---

## Creep Wave Spawning

- **spawn happens continuously there is no clock**
- **There is no build phase and no pause.** You build and upgrade whenever you like.
- **Spawn Order** The platforms are indexed, and the spots within each platform are indexed. Spawning occurs at a set cadence iterating over the build indexes and spawning the associated creep into the targeted enemy maze start and sending the creep on a scripted move command through the maze waypoints until the end (following leak and teleport rules). Outer loop iterates over each platform with a 2 second delay (tunable) between each platform. Inner loop iterates over each slot index within the platform with a 500ms delay (tunable) between each. A 30 second (tunable) delay occurs between the last spawn before restarting the loop at the beginning of the spawn order. The goal is 1 minute to spawn an entire wave.

---

## Creeps and affinity

- **Every creep is tagged by its spawn owner and designated enemy.** Players attack-left and defend-right, skipping allies (no friendly fire) and eliminated zones.
	That tag is fixed for the creep's whole life. The owner tag exists only so leak bounty has somebody to pay.
- **Elimination empties a zone, it does not remove that player's creeps from the board.** Everything standing in the eliminated player's zone — towers and creeps alike — is cleared, and that player sends nothing more. Creeps they had already sent out are still walking other people's mazes: whoever's zone they are in still has to kill them. Nobody collects leak bounty on them any more, because their owner is gone.
- **Target selection is re-run when somebody is eliminated.** Newly spawned creeps skip the empty zone entirely, so no creep is ever queued against a road with nobody defending it.
- **A creep repeats the circuit until killed** It spawns at the start of the maze, walks the entire path, teleports, and continues the circuit infinitely until death.
	In FFA, the teleport is back to the start of the maze. In team-based, it teleports to the start of the next ally's maze.
- **All creeps in a match spawn from players' towers.** The game does not spawn authored waves and
  there is no wave table anywhere.
- **Creep variety comes from what people build.** A good unit has a clear identity and well-known
  strengths and weaknesses an opponent can see and answer.

---

## Food spend (Towers and Creeps: one purchase, two jobs)

- **Every food spent is both defence and offence.** Towers defend your maze, spawned creeps walk an enemy's maze
- **There is no separate "send" system.** The creeps spawned by your towers are the waves your enemy needs to clear.

---

## Tower and Creep purpose, upgrades, and drafting

**Every draft decision is a combined decision of a tower and a creep**
	- The tower is drafted first from the player's builder, but the building doesn't become active until a creep item is equipped to it, which is a 2nd draft decision from within the disabled tower.
**Towers are invulnerable and only attack**
- 1 soulbound equipped item with the drafted creep's icon. Mostly visual ceremony (but includes a tooltip of the creep info), causes that creep to spawn each wave (not scripted per item since the effect is identical for all towers, can be a global reusable script elsewhere).
**Creeps are damage sponges, perform no actions, and infinitely walk the maze**
- 1 soulbound equipped item with the spawning tower's icon. Has a pre-defined RPG stat bonus that's granted by the tower onto the creep when it's spawned and stacked by the 'hero level' of the tower (cumulative bonus).

- Drafting is done by keeping 2 decks per player, 1 for towers and 1 for creeps. If the deck is exhausted no more drafting is allowed (1 unique copy max of each item drafted per player) - Exhaustion should be near impossible because enough units of each type should be created to be higher than the max food limit. Each draw removes 3 items from the deck, presents them to the player, and returns the 2 discarded options to the deck and re-shuffles. A reroll doesn't return the current draw to the deck it simply draws 3 additional cards so the player is presented with all options and the discarded options are not returned to the deck until they make their decision.
-  Once a player has drafted a creep or a tower they are prevented from receiving that option in future drafts

**Traits and Activated ability formulas**
- Each Creep provides a 'Faction' Trait (Orc, Human, etc) and Each Tower has an ability that requires a specific recipe to be activated. The trait itself has no automatic effect, it's just an identifier.
	The 'trait' should be listed on its metadata, but also the aesthetic design of the unit should make the trait obvious.
	Creeps generally only have 1 static trait, but designers can ocassionally be creative and do strange designs. Examples: multiple traits, or a randomly assigned wildcard trait (even that changes each round), or a toggleable trait where the player can switch it at any type (maybe for a resource cost).
- The Tower has 1 static ability that's part of its metadata which is de-activated by default and must be unlocked via a specific recipe.
- Because creeps don't have an activatable ability, to avoid them feeling like a stat stick, they have a 'passive' ability that represents their core identity without needing a recipe to be activated. The abilities can scale from RPG stats (which are acquired from 'Hero Level')
	Example Creep 'passive' abilities: '1x Resurrection per wave', Aura (armor, health, movespeed), timed invulnerability, timed shield.
- Each recipe requires a specific count of Factions to activate. All drafted choices permanently contribute their traits to the player and a grouped aggregate count per trait is shown as a summary to the player via a collapsible leaderboard API. In addition, a summary of additional counts per trait required to unlock the remaining drafted abilities is shown via a collapsible leaderboard API. Any value equal to or surpassing the recipe tier unlocks that tier version of the ability. Recipe complexity can be asymmetric, some can be easier to unlock than others. A recipe could require multiple of a single trait, or single of multiple traits, it could use the same trait it provides or it could use completely unrelated traits.
- The recipe complexity should be aligned with the power granted by the ability, however the entire unit should be considered while balancing winrate (a simple recipe would normally unlock a weak ability whereas a complex recipe would normally unlock a strong ability however if the weak ability had strong base stats the weak ability may need a more complex recipe to maintain balance).
- Recipes are typically tiered so that the tower unlocks 'level 1' with a basic recipe and 'level 2' with a progressively harder recipe. The tiers are always additional components to the previous tier rather than new recipes, but they don't have to follow an exact progression pattern. Example: Tier 1 = 1x Human, Tier 2 = 2x Human vs Tier 1 = 1x Human, Tier 2 = 1x Human + 1x Orc

- Abilities scale off standard RPG stats (mana, cooldown reduction, damage amplifiers) so raw stats granted from levels and the equipped item from their soulbound partner can adjust their effectiveness.

- Because creep+tower combinations are drafted dynamically, balance is not done on the combination but only on the entity. Each Creep winrate needs to be balanced compared to other creeps and each tower winrate needs to be balanced compared to other towers. Unbalanced winrates in the combo are expected and a player can gain a strategic advantage by finding powerful combinations.

- **A tag can switch on several partners at once.** One well-chosen draft could satisfy the conditions of several others simultaneously, which is part of the planning puzzle.
- **Duplicates allowed** Finding a duplicate creep with a different tower or a duplicate tower with a different creep can be advantageous because the same recipe would unlock the ability for both copies. The duplicates would usually not be truly identical because their soulbound item would typically be different.
- **No selling** - A placed tower and chosen upgrade is permanent. No refunds, no undo. A choice is a commitment.

- **Tower and Creep Design** - Determined by the creativity of the designer, but would commonly fit specific roles with corresponding recipes. Examples: A 'carry' may have low base stats and a complex recipe but high scaling values that allow it to outperform late-game if fed sufficient resources. A 'support' may have high base stats but poor scaling and an ability that benefits other units via an aura.
The role should be specified in the tooltip as a hint to the player. Hybrid entities could exist which have scalings for multiple roles depending on the soulbound item they're paired with.
- Typically, the simpler the recipe the simpler the bonus and visa-versa but this is not a strict requirement if unit balance is obtained through another mechanism such as abnormally good or bad scaling or abnormally weak or strong base stats.

- **Fixed resource costs per draft** There is a cost to increase your food count, which unlocks your next draft. The draft itself is free so no choice is more expensive than another. Rerolls have a resource cost (tunable).

- **Star Levels** - Purchased via Wood (starts at 1, maxes at 3 per tower) the star count represents the wave spawn quantity of creeps from that tower.
- **Hero levels** - XP is gained at the rate of 100 per wave to all placed towers, this means towers drafted earlier will have more XP. Tower XP per-level requirements formulas can be different for each tomer (some towers could gain levels more quickly than others). (Level is shown as a floating # indicator above the head by the health bar). The hero level is granted to the creep spawned by that tower (which means the same creep could scale levels quicker or slower based on the tower it's paired with) and also the soulbound item in the creep's inventory gains a stack per hero level which acts like owning multiple copies of the item granting its effects multiple times.
	A typical tower would require 500 XP + 25% per level to gain the next level (tunable)
	The base RPG stats all have per-level scaling which have different formulas per unit and per ability, which in turn makes a higher level entity better at its role. Examples: Creeps could gain health or resistance or movement speed. Towers could gain attack speed or penetration or mana or mana regen. Aura abilities could gain a larger multiplier. Slow abilities could gain an increased duration.
- **Damage Targeting** - Tower attacks and abilities have a simple deterministic targeting formula which filters for closest targetable unit in range, then continues attacking that same unit until it is no longer in range, then picks a new target using the same selection criteria. The same targeting is done for combat abilities and regular attacks. Activateable friendly abilities do the same to closest allied tower in range. Abilities can have custom scripted targeting as determined by the designer during implementation.
- **Abilities are auto-cast** - Units don't accept orders. No ability to micro-manage individual units or towers.

**The six stats, as the engine actually defines them** (from `CombatTuning.cs`):

| Stat | What it gives |
|---|---|
| Strength | attack damage, tenacity, armour |
| Agility | attack speed, movement speed, cooldown reduction |
| Vitality | health, mana, life steal |
| Intelligence | spell damage, mana regeneration, magic resistance |
| Wisdom | magic penetration, healing and regeneration, critical damage |
| Fortune | critical chance, evasion, proc rate, bounty |

---

## Named Traits
- The goal is to allow easy future expansion of traits by the designer if needed, but not make it required or necessary.
- Because entities are balanced against each other, the recipe complexity and associated traits should be balanced along with the unit itself. For example, if a trait is underrepresented it would make an ability hard to unlock which would reduce winrate and force a balance change.
In general, the goal should be for approximately the same quantity of entities producing each trait as well as the same total count of traits required to unlock abilities, but a mismatch does not indicate imbalance only playtesting for winrate can determine that (both with random choices and educated choices. Random should be approximately 50% winrate and educated should be approximately 65% winrate. Without a spread there is no strategy, with too wide a spread the balance is too exploitable).

- A patch with additional entities should typically contain 1 entity of each trait and typically contain recipes that maintain similar required counts per trait.
- Traits could be designed thematically to break the traditional balance. For example: A 'goliath' faction that only has 1 entity which is extremely strong and whose recipe requires 1 of each possible trait (incredibly high risk reward and only 1 so that players don't encounter it too often and pick it by mistake).
- Patches should rarely if ever modified the produced traits of an existing entity, because their 3d model design & ability description should thematically match the trait they produce.
- Recipes are relatively abstract so they can be modified for rebalancing as needed.
- Adding a new trait needs to be done carefully because balancing could require re-doing all existing recipes. Because recipes are relatively arbitrary it's not an impossible task, but should be avoided where possible especially because it forces players to re-learn recipes.

- Recipes should typically require 2 components to ensure that each draft decision opens up multiple build paths, but 1 component and 3 component recipes can be possible but rare.

[Phase 1 traits]
** Faction (Creep) **
	- Orc
	- Human
	- Elf
	- Demons
[Potential Phase 2 traits]
** Faction (Creep) **
	- Goblin
	- Dwarf
	- Gaia
	- Seraphim

## Knowing the board

The board has to be read at a glance, mid-fight, without a tooltip or a spreadsheet.

- **Hero level is shown above the unit next to its health/mana **
- **Clicking a unit opens its card.** The card shows the ability tooltip and its recipe activation status. The card shows a stacked number on the soulbound equipped creep item to represent its star level.
- **The build menu is randomized.** It gives 3 random choices with a reroll button (costing Gold). Player picks 1 to build.
	Reroll adds more choices to your current draft list so you can still pick the previous options if you don't like any of the new reroll options.
	Reroll never adds a duplicate you already have in your currently available draft list [2 identical choices is really only 1 choice] (it can include duplicates you already own).
	Tooltip must show the provided trait and the recipe
- **full vision** - Scouting is free, the strategy elements must work without hiding information

---

## Game Start
- **Game Start** - A random starting build spot is chosen which is the same for all players (since the mazes are identical). Each player start with 1 chosen draft (tower and creep combo) built in that location (different randomized draft per player). You have enough resources (food) to build one more tower. You start by fighting the spawned creeps created by your enemy's starting tower.

---

## Losing: too many leaked creeps

- **The only failure state is overflow:** A lives counter is tracked per team, starting at 50 max (tunable). Each leak decrements your lives by 1. The same creep can leak and decrement the lives multiple times if it continues circulating the maze without being killed, each subsequent leak doubles the lives lost. Every minute you last without leaking a creep you regain 25% of your max lives.
- **Warning:** The lives counter changes color as a warning threshold. Default color is White. Yellow for 75%, Orange for 50%, Red for 25%. At 0 lives left the team is eliminated. No tie-breaker rule is necessary if both teams are eliminated at the same tick, it can be non-deterministic and it's not important which team is selected as the winner.

---

## Teams: you win or die together

- **A team counts as one player for the purposes of losing.** Their live creeps are pooled into a single number, and the team is eliminated as a whole.
- **Losing clears every zone that team owns and stops its future spawns:** creeps the team had already sent keep walking the circuit until somebody kills them.
- **Last team standing wins.** Teams are ranked as a team, in reverse order of elimination.

---

## Leaks

- **A leak is a creep leaving your zone alive.**
- **The creep's owner gets a small bonus bounty when it leaks**
- **An unkillable creep keeps paying on every lap.** This is intentional: leak bounty is unbounded, so a creep
  your maze cannot kill is a permanent income leak to its owner and a permanent stain on your streak.

---

## The shrine

- **A player-owned shrine exists**, in the style of Enfo's spell shrine: a fixed set of useful spells, each
  for a different situation. Each player has their own shrine, with the same abilities, but different current mana
  based on their previous spell casts. Spells can only target your assigned opponent and defense (your allied towers, your allied creeps, the incoming creeps your allied towers are killing).
  Shrine is not a separate clickable building, it's simply a 'spell book' icon on your 'Builder Avatar' unit.  
- **Spells cost mana and have cooldowns**, so the skill is demonstrated by when and how you use them. Mana gained slowly over time based on the shrine's Mana regen stat.
- **Kingmaking avoidance** Because you can only target the same FFA designations (attack-left defend-right), you can't affect players you're not assigned to interact with. You could still choose to not pressure your assigned opponent allowing them to get streak bounties and save resources for interest bounties, but since defense and offense are strongly correlated, you'd likely be eliminated if you chose to build nothing or build poorly. Since gold is granted per round based on a percentage of units killed rather than a total, choosing not to swarm your enemy doesn't restrict their income.
- **Timing a spell is a small comeback lever.** Held for the round that matters, a spell can save your zone from leak or
  overflow, or make the wave you are sending more likely to leak.
- **Boss Smite Ability** Does massive execute damage, no mana cost, resets cooldown when Boss is spawned, can only be used to target bosses. Does zero damage if it's not a killing blow.
- **The ten placeholder spells are defined at the end of this document**, under *Example unit design: ten shrine abilities*. The rules above say the shrine is a fixed set; that list is the first version of it.

---

## Builder Avatar Command-Grid HUD

- **The Unit you send 'construction' orders from to create towers**
- **The 'spell book' (shrine)**

---

## Possible players and modes

- Specified in Match Settings in Lobby before game start
- **One to four players**, in free-for-all, teams, or co-op. Every rule above is written for any
  number of zones; player count only changes the seating.
- **AI plays by exactly the same rules as a person.** It is a normal opponent, not a special mode.
- **A harder seat answers faster.** The lobby's bot difficulty only sets how long a computer sits on food before
  raising a tower: 60 seconds on Easy, 30 on Medium and 15 on Hard. Costs, draft odds and creeps are unchanged.
- **Co-op is the same game against AI** instead of against humans. No rule changes.

---

## Winning, and ending a match

- **Last team standing wins.** Everyone else is ranked by reverse order of elimination.
- **Average game time** Goal is 30 minutes. Tuning will be done during playtesting to try to achieve that goal. If stalemates frequently occur we'll brainstorm ways to force a wider spread or to create some type of sudden death buff.

---

## Tunable dials

| Dial | Starting thought |
|---|---|
| Match length | ~30 min target |
| Spawn speed | ~500ms per unit |
| Creep walk time until leak | ~60 s (can adjust average movespeed to match road length) |
| Towers per player at the end | ~15 |
| Build spots per zone | ~25 |
| Abilities per entity | 1 — activatable via combo trait |
| Creeps per wave, per player, wave 30 | ~30 |
| Live creeps near the end | ~150 total across all zones — the number the tuning aims at, not a cap |

---

## Example unit design (placeholders)

Thirty creeps and thirty towers, written out only as far as a finished entity is ever written down
before a balance pass. The **name, the faction trait and the recipe shape are the load-bearing part** —
those are what the draft, the trait counter and the winrate pass actually operate on. The bodies are
described by direction of lean ("high armour, almost no health"), not by number. The first tuning pass
sets the numbers, and it will move them.

These are not the launch set. They are placeholders chosen to cover the design space evenly, so that
every role, every body archetype and every recipe shape has several members before anything is cut.
30 of each is also the working floor for the decks: a four-player game drafts far more than one copy of
each, and deck exhaustion must stay impossible.

### How a design row becomes metadata.json

The engine fields each column is allowed to lean on, so a row can be filled in without inventing anything:

| What the row says | Where it lives in `metadata.json` |
|---|---|
| Body and stat lean | `MaxHp`, `Armor`, `MagicResistance`, `Speed`, `HpRegen`, `CollisionCircle`, `PushPriority`, and the six attributes `Strength` / `Agility` / `Vitality` / `Intelligence` / `Wisdom` / `Fortune` |
| Ground or flying | `MovementType` and `PathingType` on the creep; the tower's `Targets` decides whether it can answer it at all |
| Scaling per hero level | `LevelGrowth` (a per-level gain for each attribute plus `BountyMultiplierPerLevel`), `MaxLevel`, `XPRequiredFirstLevel` and `XPRequiredIncreasePercentPerLevel` on the tower |
| Tower attack | the unit's `Damage` / `Range` / `AttackCooldown`, or a `Weapons` template when the attack needs its own projectile (`ProjectileSpeed`, `TrajectoryType`, `ProjectileModelPath`, impact effect) |
| Splash | `SplashType` plus the three `Splash…Radius` fields and the three `Splash…Ratio` fields |
| Control | an ability template with `AreaOfEffectRadius`, `Cooldown`, `TargetRange` and `Effects` |
| Economy | `GoldBounty`, `XpBounty`, `CostGold` / `CostWood`, `PopCost` |
| Passive and ability | `Abilities` (each entry an `AbilityMetadata`: cost, cooldown, range, effects, auto-cast) |
| Card and tooltip | `Name`, `Description`, `IconPath`, `PortraitModelPath` |
| Look | `ModelPath`, `Scale`, `Tint`, `Brightness`, `IgnorePlayerColor`, `DespillPlayerColor` |

**Trait and recipe have no engine field.** They live in two places the designer already edits: the
soulbound item's `Description` (which is what the player reads on the card) and the map script's unit
table, which counts traits and switches abilities on. That is deliberate — recipes are the thing most
likely to be rebalanced, so they must not be baked into a template the editor validates.

### Rules these thirty follow

- **Eight Orc creeps, eight Human, seven Elf, seven Demons.** The doc's fairness rule is that each trait
  is produced by roughly the same number of entities; 30 does not divide by four, so the split is 8/8/7/7
  and a later patch evens it out.
- **A creep is one problem, and every problem has an answer.** Wall, speed, evasion, flying, resurrector,
  splitter, damage sink, late-scaling carry. None is good at two things, and the "answered by" column is
  the opponent's side of the same design — it is written down at the same time as the strength.
- **Creeps never deal damage.** Creeps take no actions and towers are invulnerable, so every creep passive
  is one of three things: self-defence, an aura that helps other creeps, or an on-death effect. One passive
  reaches into the tower's side (the Griffin Scout's range aura) and even that is an aura, never an attack.
- **Every creep passive names the attribute it scales from.** That is what makes hero level (the tower's
  soulbound stack) change how a creep plays out rather than just how long it lives. A few hybrids name a
  second attribute; that is the creep side of the doc's hybrid role, and it is the exception, not the rule.
- **Every tower attacks, even the support ones.** A support tower carries a token attack so that an
  unactivated tower is a weak tower, not an empty placement.
- **Support towers buff towers.** Nothing else in a zone is worth buffing: friendly creeps are already
  walking somebody else's maze, and towers cannot be damaged. Auras use the doc's ~2 m radius.
- **Recipes are tiered and additive.** Tier 1 is one or two components; tier 2 always contains tier 1's
  components plus at least one more. Several towers intentionally share a recipe — one well-chosen draft
  switching on two abilities is the planning fantasy, not a bug.
- **The bodies come in four archetypes** so the rows stay comparable: fodder (dies to one splash), line
  (the default body), tank (only the right damage type answers it) and carry (weak now, a problem later).
- **Star level is an offence knob, not a tower-power knob.** It raises how many copies of that tower's
  paired creep spawn each wave, so the stars go on the tower whose creep you want to send as a wave. The
  carry you are feeding stays at star 1 unless its creep is also your wave.

### Thirty creeps

| Creep | Faction | Role | Body and stat lean | Passive (scales from) | Answered by |
|---|---|---|---|---|---|
| Grunt Shieldwall | Orc | Wall | High armour, low health, slow, ground; Strength | **Shield Wall:** takes much less damage while standing beside another Shieldwall, loses it when alone (Strength) | Kill one of the pair; the survivor is a plain body |
| Boar Rider | Orc | Speed | Medium health, no armour, fastest ground body; Agility | **Stampede:** speed aura for creeps near it, strongest on itself (Agility) | Slows and snares, so it never reaches the exit it was sent to reach |
| Ogre Brute | Orc | Tank | Highest health of the early bodies, almost no armour, very slow; Vitality | **Second Wind:** heals to half once per wave the first time it drops low (Vitality) | Burst that ends it before the heal, or damage based on maximum health |
| Shaman Drummer | Orc | Support | Low health, normal speed; Intelligence | **War Drum:** creeps near it regenerate health continuously (Intelligence) | Focus the drummer before the wall; it is the entire reason the wall holds |
| Wind Wyvern | Orc | Flying | Medium health, medium speed, flying; Agility | **Skin Shed:** briefly untargetable on a fixed cycle that shortens with level (Agility) | Anti-air that can kill through the gap; a ground splash does nothing at all |
| Warhounder | Orc | Fodder | Very low health, very fast, ground; Fortune | **Pack Speed:** gains speed for each other Warhounder nearby, capped (Fortune) | Splash; single-target towers spend one shot per body |
| Siege Ogre | Orc | Tank | Very high health, high magic resistance, slow; Vitality, Wisdom | **Plating:** flat reduction on every hit it takes (Wisdom) | Few heavy hits and maximum-health damage; many small hits and spells do nearly nothing |
| Bonesetter | Orc | Support | Low health, medium speed; Wisdom | **Grave Ward:** itself and nearby creeps rise once per wave after dying (Wisdom) | Kill it first, then burst; a ward makes every kill in the pile need two kills |
| Footman Line | Human | Line | Balanced health and armour, ground; Strength, Vitality | **Shield Discipline:** takes less damage from the first hit of each new attacker (Strength) | One heavy attacker; a crowd of small ones is exactly what it is built for |
| Longbow Skirmisher | Human | Evasion | Low health, fast; Fortune | **Light Feet:** evasion rises as its health falls (Fortune) | Damage that cannot miss, or a kill from full health in one blow |
| Militia Mob | Human | Swarm | Low health, slow, very cheap; Vitality | **Numbers:** takes less damage for each identical creep within the aura (Vitality) | Splash the cluster at once; chipping at it one body at a time is the losing line |
| Cleric | Human | Support | Small health, medium speed; Intelligence, Wisdom | **Sanctuary:** heals every creep near it, constantly (Intelligence, Wisdom) | Damage spikes that delete a body outright; slow damage is undone |
| Knight Gallant | Human | Carry-tank | High armour, medium health; Strength | **Oath:** gains armour every second it stays alive, uncapped inside a wave (Strength) | Kill it in the opening seconds, or slow it so its ramp-up is spent standing still |
| Griffin Scout | Human | Flying | Low health, fast, flying; Agility | **Spotter:** a passive aura that shortens the range of towers near it (Agility) | Anti-air, killed before it crosses the aura; it never fights, it only denies |
| Mage Apprentice | Human | Anti-magic | Medium health, high magic resistance; Intelligence | **Spellshield:** absorbs magic damage up to a pool that refills after a pause (Intelligence) | Physical damage; the shield is worthless against arrows |
| Standard Bearer | Human | Support | Medium health, slow; Vitality | **Banner:** raises the maximum health of creeps near it (Vitality) | Kill the banner first; it is worth more than the body it was standing beside |
| Nightblade | Elf | Evasion | Low health, fast, ground; Agility, Fortune | **Fade:** untargetable for a moment every few seconds (Fortune shortens the cycle) | Damage that does not re-target: auras, splash and chain still land |
| Thornbark | Elf | Tank | High health, very slow; Vitality | **Bark Skin:** a flat block per hit that grows as it is hit, and resets after a few seconds without damage (Vitality) | Constant pressure from several towers keeps the growth up; one big tower alone lets it reset |
| Skycaller | Elf | Flying support | Medium health, flying; Agility | **Tailwind:** speed aura for creeps near it, strongest on itself (Agility) | Anti-air plus a slow; a fast body with a speed aura is the leak engine |
| Moonpriestess | Elf | Support | Low health, medium speed; Intelligence, Wisdom | **Moonwell:** on death, heals every creep near it to full (Wisdom) | Kill it last, or kill it where nothing else stands |
| Glade Sentinel | Elf | Evasion tank | High health, high evasion, slow; Fortune, Vitality | **Camouflage:** keeps a floor of evasion that attacking it can never wear away (Fortune) | Burn and other damage over time, which never rolls to hit |
| Starfall Drifter | Elf | Flying fodder | Very low health, fastest flying body; Agility | **Nova:** on death, speeds up every creep near it for a short window (Agility) | Splash that removes the group, or slows so nothing gets the window |
| Rootbinder | Elf | Splitter | Medium health, very slow; Vitality | **Regrowth:** splits into two smaller Rootbinders once when it dies (Vitality sets the size of each half) | Splash; two halves are two more bodies for a single-target tower |
| Imp Swarm | Demons | Fodder | Tiny health, very fast; Fortune | **Fission:** splits into two smaller imps once when it dies (Fortune) | Splash; a single-target tower kills one imp per shot and loses the race |
| Hellhound | Demons | Speed | Medium health, fast; Agility, Strength | **Bloodscent:** gains speed each time it is hit (Agility) | One blow that removes it, or a slow strong enough to outrun the ramp |
| Bone Titan | Demons | Tank | Highest health in the set, no armour, slow; Vitality | **Gravemind:** on death, heals nearby creeps heavily (Vitality) | Kill it away from the pile, or accept the heal and clear the pile afterwards |
| Shadow Fiend | Demons | Flying scaling | Medium health, flying; Fortune | **Soul Harvest:** gains maximum health for each creep that dies near it, until it dies (Fortune) | Kill it early; it is the body that turns a long wave into a runaway |
| Void Caller | Demons | Carry | Low health and slow at spawn; Intelligence | **Attunement:** gains health, armour and magic resistance every second it stays alive, uncapped inside a wave (Intelligence) | Burst it in the first seconds; after that its defence outpaces single-target damage |
| Flesh Sculptor | Demons | Damage sink | High health, medium speed; Vitality, Wisdom | **Mend Others:** takes a share of the damage dealt to creeps near it, then heals that share back slowly (Vitality, Wisdom) | Focus it first so the share stops; splash spreads its work too thin to matter |
| Warlock of the Gate | Demons | Anti-magic support | High magic resistance, medium health, slow; Wisdom, Vitality | **Gate Aura:** creeps near it gain magic resistance (Wisdom) | Physical damage; against a magic-heavy board this one body is worth several towers |

### Thirty towers

| Tower | Role | Body and stat lean | Ability (tier 1 → tier 2) | Recipe (tier 1 / tier 2) |
|---|---|---|---|---|
| Watchtower | Baseline single target | Medium range, medium damage, physical; Strength, Agility | **Marked:** each hit on the same target adds a small damage bonus, lost on a new target → the mark stacks higher and survives switching target | 1 Human + 1 Orc / 2 Human + 1 Orc |
| Crossbow Nest | Fast single target | Short range, low damage, very fast; Agility | **Volley:** fires a second bolt at a nearby target → a third bolt | 1 Human + 1 Elf / 2 Human + 1 Elf |
| Arbalest Roost | Heavy single target | Long range, high damage, slow; Strength | **Pierce:** ignores a share of armour → every third shot ignores all armour | 2 Human / 2 Human + 1 Orc |
| Sniper's Roost | Carry | Very long range, very low base damage, the steepest per-level growth of the Human towers; Agility, Fortune | **Long Shot:** shots cannot be evaded and gain damage for each hero level the tower has → the gain is larger and shots also pierce a share of armour | 2 Human + 1 Elf / 2 Human + 2 Elf |
| Flintlock Battery | Ramping attacker | Short range, low damage, fast; Agility | **Drill:** attack speed rises while it keeps firing, reset by a pause → the ramp no longer resets | 1 Human + 1 Demon / 1 Human + 2 Demon |
| Glaive Launcher | Multi-target | Medium range, medium damage, bouncing projectile; Fortune | **Ricochet:** the glaive bounces to one more target → it bounces twice and loses less damage per bounce | 1 Elf + 1 Human / 1 Elf + 1 Human + 1 Demon |
| Stormrod | Chain | Medium range, magic damage; Intelligence | **Arc:** chains to one extra target → chains to two more and each link keeps more of the damage | 1 Elf + 1 Demon / 2 Elf + 1 Demon |
| Mortar Pit | Splash, ground only | Long range, slow, big splash, cannot hit flying; Strength, Vitality | **Deeper Crater:** larger inner splash → wider again and the outer ring no longer loses damage | 1 Orc + 1 Human / 2 Orc + 1 Human |
| Grenadier Post | Swarm clear | Very short range, high rate, small splash; Agility | **Cluster:** three charges land around the target → five charges | 1 Orc / 2 Orc + 1 Human |
| Siege Ballista | Anti-tank | Long range, very high damage, very slow, flat armour penetration; Strength | **Sunder:** each hit strips a stacking flat chunk of armour → stacks higher and hits nearby creeps too | 1 Orc + 1 Demon / 1 Orc + 2 Demon |
| Skull Battery | Anti-swarm ramp | Medium range, magic damage, splash; Intelligence | **Bone Tide:** splash radius grows with each creep in range → damage grows as well, capped | 1 Demon + 1 Orc / 2 Demon + 1 Orc |
| Frost Spire | Control | Medium range, low damage, magic splash; Intelligence, Wisdom | **Chill:** hits stack a slow that also dulls attacks → stacks up to a brief freeze | 1 Elf + 1 Human / 2 Elf + 1 Human |
| Warden's Crossbow | Control | Long range, low damage, single target; Fortune | **Snare:** every few shots roots for a moment → roots more often and for longer | 1 Human + 1 Orc / 1 Human + 1 Orc + 1 Elf |
| Tidecaller | Control and amplify | Medium range, magic damage, small splash; Intelligence | **Undertow:** already-slowed creeps take bonus damage → the bonus also covers rooted and frozen, and the splash widens | 1 Elf + 1 Demon / 1 Elf + 2 Demon |
| Flame Caster | Damage over time | Medium range, magic, single target; Intelligence | **Ignite:** burns for damage over a few seconds and refreshes → a burning creep that dies spreads the burn to its neighbours | 1 Demon + 1 Elf / 2 Demon + 1 Elf |
| Poisoner's Lodge | Armour-ignoring damage | Short range, physical, low per hit; Agility | **Venom:** stacking poison that ignores armour → the stack cap is higher and the poison slows slightly | 1 Demon + 1 Human / 1 Demon + 2 Human |
| Hex Totem | Crit identity | Medium range, low damage, high crit chance; Fortune | **Hex:** crits apply a short "takes more damage" mark → crits splash that mark onto nearby creeps | 1 Demon + 1 Orc / 1 Demon + 1 Orc + 1 Elf |
| Ivory Prism | Crit damage | Long range, high damage, slow, high crit multiplier; Fortune, Wisdom | **Prism:** crits strike a second target → crits strike two more and split the splash between them | 1 Orc + 1 Human / 1 Orc + 1 Human + 1 Elf |
| Chrono Spire | Attack-speed ramp | Medium range, low damage, very fast; Agility | **Tempo:** fires faster with each consecutive shot on one target → keeps the tempo when it switches target | 1 Orc + 1 Elf / 2 Orc + 1 Elf |
| Void Cannon | Heavy magic splash | Long range, very high damage, very slow; Intelligence | **Collapse:** everything hit takes more damage for a moment → the mark is stronger and lasts longer | 1 Demon + 1 Elf / 1 Demon + 2 Elf |
| Spellbreaker Spire | Anti-magic-resistance | Medium range, magic damage; Wisdom, Intelligence | **Shatter:** ignores a share of magic resistance → also strips magic resistance from everything it hits | 1 Demon + 1 Human / 2 Demon + 1 Human |
| Writ of Punishment | Anti-tank | Long range, low base damage, slow, magic; Wisdom | **Sentence:** adds a share of the target's maximum health as damage every few seconds → the share is higher and cannot be evaded | 1 Demon + 1 Orc / 1 Demon + 1 Orc + 1 Human |
| Beacon of Judgement | Carry finisher | Very long range, huge damage, very slow, ignores healthy creeps and fires only at wounded ones in range; Fortune | **Verdict:** bonus damage against wounded targets → executes outright below a health threshold that grows with Fortune | 1 Human + 2 Elf / 1 Human + 2 Elf + 1 Demon |
| Banner Tower | Support aura | Token attack, long range; Vitality | **Standard:** allied towers in the aura deal more damage → the aura is wider and stronger | 1 Human + 1 Elf / 2 Human + 1 Elf |
| War Drum Tower | Support aura | Token attack, medium range; Agility | **Cadence:** allied towers in the aura attack faster → the aura is wider and stronger | 1 Orc + 1 Elf / 2 Orc + 1 Elf |
| Shrine of Warding | Support aura | Token attack, medium range; Intelligence | **Ward:** allied towers in the aura gain magic penetration → the aura also grants a little armour penetration | 1 Human + 1 Demon / 1 Human + 2 Demon |
| Ash Sentinel | Support aura | Token attack, short range; Wisdom | **Cinder Mark:** creeps in the aura lose armour → the mark is stronger and lingers on creeps that leave the aura | 1 Demon + 1 Elf / 1 Demon + 1 Elf + 1 Orc |
| Frenzy Totem | Trade-off aura | Token attack, short range; Fortune | **Frenzy:** allied towers in the aura attack much faster but lose range → more speed, and the range loss shrinks | 1 Orc + 1 Human / 2 Orc + 1 Human |
| Bounty Ledger | Economy | Weak attack, long range; Fortune | **Tithe:** gold for each creep it lands the killing blow on → also pays a share of the gold from kills by towers in its aura | 1 Human + 1 Orc / 2 Human + 1 Orc |
| Twin Spire | Multi-target | Medium range, medium damage; Agility | **Split:** fires at two targets at once for reduced damage → three targets and less reduction | 1 Elf + 1 Human / 2 Elf + 1 Human |

### Soulbound item bonuses

Every tower grants one item to the creep it spawns. The item carries the tower's icon, sits in the creep's
inventory, and is worth one attribute of the tower's choosing, one stack per tower hero level. That single
attribute is the whole definition — the item has no other effect — which is what makes it readable at a
glance: the icon says which tower sent this creep, and the attribute says what the tower wanted it to be.

- **One attribute, the same amount for all thirty.** The draft is free, so the item is free too: no tower's
  item is numerically better than another's, only differently shaped. The per-stack amount is one number
  tuned for the whole set, and it is the first dial to turn if the shrine's or the boss's numbers outgrow it.
- **It stacks with hero level.** One stack per tower hero level, cumulative, so a level 12 tower sends a creep
  carrying twelve copies' worth. This is the rule that makes the same creep a different problem depending on
  the tower it was paired with, and it is why drafting a tower early is a real investment rather than a
  tie-breaker.
- **A creep uses only part of an attribute**, because a creep never attacks, never casts and has no crit. The
  usable half is the table below, and it is why some attributes are worth far more on a wave than others.

| Attribute | What it gives a creep | What it cannot give one |
|---|---|---|
| Strength | armour, and tenacity against slows | attack damage — a creep never swings |
| Agility | movement speed | attack speed and cooldown reduction — no attacks, no abilities |
| Vitality | health | life steal — a creep has nothing to steal from |
| Intelligence | magic resistance | spell damage and mana regeneration — a creep casts nothing |
| Wisdom | health regeneration, and the healing a support creep passes on | magic penetration and critical damage |
| Fortune | evasion | critical chance and proc rate — and its bounty term is a cost, see below |

- **Fortune is the only item that pays the enemy.** The Fortune stat multiplies what a killer is paid for the
  body it kills, so a Fortune creep is worth more gold when it dies. That is a real trade — evasion now for
  the enemy's income later — and it is why only three towers carry one, and why "Bounty Ledger + Fortune" is
  a deliberate pairing rather than the default.
- **The spread is uneven on purpose:** seven Vitality, six Agility, six Strength, five Intelligence, three
  Wisdom, three Fortune. The six are not equally useful on a body that only walks, and pretending otherwise
  would make the third of the list nobody wants. This is the same fairness idea as the trait counts, applied
  with the opposite conclusion: traits are balanced to equal counts, attributes are balanced to equal value.
- **Each item points at the same weakness its tower answers.** The player meets both halves of the pairing, so
  a tower whose ability shreds armour sends the wave that does not care about armour.

| Tower | Grants | The wave it sends, and why |
|---|---|---|
| Watchtower | Vitality | The plain wave should be a little harder to remove than the plain tower is to justify |
| Crossbow Nest | Agility | A fast tower sends a fast wave: the same impatience, pointed the other way |
| Arbalest Roost | Strength | Its wave has to walk through a physical board, and armour is what physical boards struggle with |
| Sniper's Roost | Agility | A carry's wave has to arrive before the enemy's board finishes scaling; speed is arrival |
| Flintlock Battery | Agility | A ramping tower sends a wave that ramps its way down the road |
| Glaive Launcher | Vitality | Bounce damage punishes bodies packed together, so its wave is packed and fat |
| Stormrod | Intelligence | The mirror of a chain of spells is a body that shrugs spells off |
| Mortar Pit | Vitality | Splash is answered by more health per body, not by more armour |
| Grenadier Post | Strength | The anti-swarm tower sends the wave that punishes pure swarm clearance |
| Siege Ballista | Strength | Armour beats the many small hits it is built to make; its own wave makes that point |
| Skull Battery | Wisdom | A tower that grinds a swarm down sends a wave that regenerates faster than it is ground |
| Frost Spire | Strength | Tenacity is the direct counter to a slow, so this tower's wave resists the exact thing the tower does itself |
| Warden's Crossbow | Strength | A root is beaten by tenacity for the same reason; the control pair share their answer |
| Tidecaller | Intelligence | Damage amplification is answered by resisting the damage type it amplifies |
| Flame Caster | Intelligence | A burn is a magic trick, so the wave that walks through it is magic resistant |
| Poisoner's Lodge | Wisdom | Poison is a trickle; the wave that answers it regenerates faster than the trickle |
| Hex Totem | Fortune | A luck tower's wave is a gamble in return: it dodges, and it pays the enemy more when it falls |
| Ivory Prism | Fortune | A crit tower's wave answers crit by not being hit: evasion, paid for with the bigger bounty |
| Chrono Spire | Agility | Speed against speed: the ramp is wasted on a target that leaves the range first |
| Void Cannon | Intelligence | The biggest magic hit in the set sends the wave that cares least about magic |
| Spellbreaker Spire | Vitality | It strips magic resistance, so the answer to it is raw health rather than resistance |
| Writ of Punishment | Agility | Damage based on maximum health cannot be out-toughened, only outrun |
| Beacon of Judgement | Vitality | Its execute only cares about the pool in front of it, so its wave brings a bigger one |
| Banner Tower | Vitality | A support tower's contribution is measured in someone else's health |
| War Drum Tower | Strength | It makes other towers hit faster, and armour is what fast small hits are worst against |
| Shrine of Warding | Intelligence | The tower that shreds magic resistance sends the wave that has plenty of it |
| Ash Sentinel | Vitality | Its shred is a physical answer, so the wave it sends skips armour for health |
| Frenzy Totem | Agility | Its trade is speed for range; its wave makes the same trade, health for speed |
| Bounty Ledger | Fortune | A tower paid per kill sends the wave that is worth more per kill |
| Twin Spire | Wisdom | Multi-target damage is a trickle to a body that regenerates |

**Where it lives in the engine.** Each is one `ItemMetadata`: the tower's `IconPath`, `ItemClass` set to an
equipment item, `SlotGroup` fixed so a creep can only ever hold one soulbound item, `MaxPerUnit` 1,
`ClearsSlot` false, and a `Description` naming the tower and the per-level line, because that text is all
the card has. The bonus is a `PassiveStatusEffects` entry — the carrier keeps it for as long as it holds the
item — whose modifiers are a single `StatModifierDefinition` with `StatKey` set to the attribute and `Type`
`Flat`. The per-hero-level growth is script: `MaxStacks` is a shop rule and the engine has no notion of a
tower's level inside an item, so the map script is what re-applies one more stack per level the tower has
gained.

**The other direction stays ceremony.** The item with the *creep's* icon sits on the tower and only says
"this tower spawns that creep"; it deliberately grants no stats. All of the item's power flows one way, from
the tower that armed the creep to the creep it sends, so a creep's numbers are always explainable by the
tower above it.

### Per-entity authoring checklist

Every row above becomes the same short list of work, which is why the set is written as placeholders: the
rows are cheap to author and the list below is the same for all sixty.

- One ability template for the creep's passive and one for the tower's ability, each with its own
  `Description` carrying the role line and the recipe, because that text is what the player reads on the
  card and there is nowhere else for it to live.
- One soulbound item each: the creep icon on the tower's item, the tower icon on the creep's item, and on
  the creep's item the RPG stat bonus that the tower grants when it spawns it.
- Icon, model, portrait, projectile model where the attack needs one, cast and impact effects, and sounds.
- A `LevelGrowth` per-level spread that matches the stat the passive scales from, and an XP curve per
  tower, so a tower that gains levels quickly and a tower that gains them slowly are different decisions.
- Placeholder numbers left deliberately blank in this document. What is fixed here is the direction of
  each lean and the answer it demands; the numbers come from the first winrate pass, not from this page.

### Ten shrine abilities

The shrine rules say there is a fixed set of spells, one for each situation. This is that set as a
placeholder. The load-bearing part is the **situation each spell owns** — no two are cast for the same
reason — and the shared mana bar that decides which of them you can actually afford in a match.

| Spell | Side | Scales from | What it does | The moment you cast it | Weight |
|---|---|---|---|---|---|
| Emberfall | Defence | Intelligence | Fire falls on a stretch of road for a few seconds, damaging everything walking it | The fodder wave the board cannot chew through fast enough | Twice a wave |
| Graveweight | Defence | Intelligence | A large area of road turns heavy, and everything in it walks much slower | The fast wave — Boar Riders, Hellhounds, Warhounders — that would otherwise reach the exit | Twice a wave |
| Sunder | Defence | Wisdom | Creeps in an area lose armour and magic resistance and take more damage while the mark lasts | The tank wave, or anything built on Plating, Bark Skin or Oath | Once a wave |
| Fervor | Defence | Agility | Every tower in a large area attacks much faster for a few seconds | The wave is inside the kill zone and the kill is one burst short | Once a wave |
| Spur | Offence | Agility | Your creeps in the enemy's zone move faster and take less damage for a window | Your wave is near their exit and needs one push to leak | Once a wave |
| Chains of the Deep | Defence | Strength | Pins a small group in place | One elite — a Void Caller, a Siege Ogre, a boss escort — must not reach the exit | Every other wave |
| Unmake | Defence | Wisdom | Strips the buffs and shields a creep carries and ends its untargetable windows | The wave built on support bodies: Spellshield, Grave Ward, Banner, Skin Shed | Every other wave |
| Lengthen the Road | Defence | Wisdom | Pushes every creep in your zone back down the road | The group that is about to leak. The panic button | A few times a match |
| Veil | Offence | Fortune | Your creeps in the enemy's zone cannot be targeted for a few seconds | Their whole board is one carry tower and the wave is dying to it | A few times a match |
| Hold the Gate | Defence | Vitality | For a few seconds, creeps that reach the exit are stopped at it and cannot leak | Lives are at the warning line and the wave is spilling | Once a match |

**One bar, ten spells.** All ten draw on the same mana pool, refilled only by the shrine's mana
regeneration. The bar, not the cooldowns, is what makes the choice real: a player who spends Emberfall and
Graveweight every single wave cannot also be holding Lengthen the Road for the moment it is needed. The
weight column is the placeholder for exactly that ratio, and it is the first dial to turn.

**Each spell owns one moment.** That is the test a new spell has to pass as well — it has to name the one
it competes with — and it is also how a cut gets made. Eight spells act on your own side of the field and
two act on theirs; the killing is still the board's job, which is why no spell is worth more than a tower
over the length of a wave.

**Reach is the anti-kingmaking rule, not a new one.** Eight spells are cast inside your own zone, and in a
team may also be aimed into an ally's zone, because the shrine section already calls allied towers and
allied creeps valid targets. The two offence spells reach your assigned opponent's zone and nowhere else.
No spell can touch a player you are not matched against, so nothing here can be used to kingmake.

**Smite is not one of the ten.** It sits beside them on the same card, costs no mana, and only works on a
boss.

**Where each one lives.** All ten are `AbilityMetadata` templates on the Builder Avatar, using fields the
engine already carries: `ManaCost`, `Cooldown`, `TargetRange`, `AreaOfEffectRadius`, `AbilityType`,
`Effects` (damage, buffs through `Modifiers`, slows, summons) and a fixed `GridX` / `GridY`. Three need more
than data, and are named here so nobody authors them as pure templates:

- **Lengthen the Road** moves creeps with the displace effect kind rather than a buff.
- **Unmake** removes buffs other templates applied; the engine can put a buff on, so taking one off is
  scripted.
- **Hold the Gate** has no field anywhere. "A creep may not leak" is a rule the map script enforces for
  the duration, and it is the one spell whose cost is really a promise about the loss condition.

