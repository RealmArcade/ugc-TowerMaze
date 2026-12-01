# Current design

Plain language, no formulas, no lore.

---

## Elevator pitch

Tower defense with pre-defined static Maze. Each decision simultaneously defines the creeps to spawn against your enemies
and the towers to defend you. Tower and Creep upgrades are pre-defined and unlocked by owning both sides of a 'named' synergy.
Each player controls one of four zones, which can be set up as FFA or 2v2. Leaked creeps move on to your ally's maze and back to
you in an endless circuit until killed. Loss occurs for the team as a whole if total count of living creeps within allied zones overruns a threshold.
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
- **TBD** **Gold** - Granted for creep kills and spent on ####. 25 gold granted per round split evenly between all spawned units, leaking grants the attacking player a small bounty.
- **TBD** **Wood** - Granted by neutral bosses and spent on tower hero-level upgrades. 100 wood per upgrade. Each tower has per-level RPG stat increase modifiers.
- **TBD** **Food** - Spent to draft new units. Earned by ####.

- **A tower can be bought and placed mid-round.** There is no build phase and food does not wait for the round
	clock, so a purchase can answer the wave that just walked in — at the price of whatever leaked while the player
	was deciding. Waiting to see is a real risk, not a free option.
- **Your income never depends on what your enemies build.** Nothing is paid to you per creep they send,
  so an enemy cannot starve you by building small or inflate you by building big.
- **Streak** A bonus gold bounty each round for being leak free, multiplied by the length of the streak (resets if you leak a creep)
- **Interest** A bonus % periodic bounty for unspent resources (gold and wood, not food)
- **Spend or save is a standing decision, and is one source of comeback.** Banking earns interest, but
  banking is only safe while your board sits comfortably below the average. A player in danger has to turn
  savings into power right now, and that burst can re-order the whole table in one round — which in turn makes
  everyone else decide whether to spend or watch their lead shrink. Neither answer is always correct.
- **Every draft is meant to move the whole board.** Well chosen pieces will unlock abilities, poorly chosen will remain unactivated. Different scaling conditions makes some upgrades more impactful than others.
- **The comeback is usually one piece, and the piece is different every game.** Random drafts force every player into
  a build they did not plan, so the way back into a match is not "better mechanics" it's "draft the combo
  that switches my board on". That piece is identified by reading your own board, and it changes from game to game, so the skill is working out your own missing piece rather than memorising
  a build order. Its timing is set by resources: rerolls cost gold, the next draft costs patience, and both come
  slower to a player who is behind.
- **Allies have separate wallets and cannot share resources or bounties** 
- **Every number here is a starting point.** Rates, costs and thresholds are expected to move in playtesting.
  What is meant to hold is the structure

## Neutral Encounters
- **Triggered on a repeated timer as a modulus of wave counts** Every 5 waves (tunable). Next boss is always known (start of game & re-randomized after each boss terminates).
- **Bounty** Non-killable DPS calculator, copy of same boss sent to all zones simultaneously and only takes 1 trip around circuit (no leak or teleport). Chosen randomly from a list of possible bosses so stats are well-known to players in advance (strengths/weaknesses) - Essentially chosen from list of all possible creeps but with all its abilities active, no items, and its level matching the wave number. Towers focus-fire boss 1st (before other low-health enemies). Total available bounty of 150 wood per player and each reward is split based on each player's damage % of the total.
- **A boss round is only the boss.** No standard creeps spawn while a boss is walking, so a boss round is a deliberate pause in the pressure, and the only other creeps on the road are leftovers from earlier rounds.
- **TBD** **The boss is a weak comeback lever.** It is announced before it arrives, so everyone can plan for it, and the
  usual result is the whole table drifting toward the same boss-killing build. Its randomness only really pays
  off for a board that already happened to answer it, which can price the boss and its opponents at the same time.

## The map and placement

- **Fixed and hand-authored.** Symmetrical by design. No maze building, no blocking, no rerouting, no
  path pressure of any kind.
- **One zone per player:** walls, one entrance, one exit, and a single road between them.
- **Build spots are fixed and placed along the road.** A spot's value is what stretch of road it can
  see: a spot that sees a long stretch, or sees the same stretch twice, is better than one that catches
  a corner briefly. No random spot bonuses, no spot upgrades.
- **Fewer spots than a player could fill.** Around twenty to twenty-five per zone (tunable) against a
  board of about fifteen towers, so placing them is a choice and the map is not a wall of towers.
- **Patch sizes vary.** Some clusters are tight enough that auras overlap; some are strung along a long
  stretch for coverage. That is what makes proximity matter at all. Aura sizes (creeps or towers) are typically a 2 unit radius.
- **Placement is second-order for now.** Proximity matters only through things the player can see, such as
  auras. A player who ignores placement and builds centrally should still be able to win; a player who reads
  it should be rewarded.
- **TBD** how far that goes. When tower and ability design starts, placement may want to become a
  first-order decision. The condition is that spot value has to read as obvious rather than as a hidden dice
  roll, which mostly means abilities whose reach is visible on the ground.

---

## Creeps and affinity

- **Every creep is tagged by its spawn owner and designated enemy.** Players attack-left and defend-right, skipping allies (no friendly fire) and eliminated zones.
	That tag is fixed for the creep's whole life. Kill bounty goes to the defending player even if an ally landed the killing blow. The owner tag exists only so leak bounty has somebody to pay.
- **Elimination empties a zone, it does not remove that player's creeps from the board.** Everything standing in the eliminated player's zone — towers and creeps alike — is cleared, and that player sends nothing more. Creeps they had already sent out are still walking other people's mazes: whoever's zone they are in still has to kill them, and still collects the kill bounty. Nobody collects leak bounty on them any more, because their owner is gone.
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
- 1 soulbound equipped item with the drafted creep's icon. Mostly visual ceremony (but includes a tooltip of the creep info), causes that creep to spawn each wave but not scripted into the item since the effect is identical for all towers.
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

- **Star Levels** - Purchased via Wood (max 3 per tower) each star increases the wave spawn quantity of creeps from that tower by 1.
- **Hero levels** - XP is gained at the rate of 100 per minute to all towers, this means towers drafted earlier will have more XP. Tower XP per-level requirements formulas can be different for each tomer (some towers could gain levels more quickly than others). (Level is shown as a floating # indicator above the head by the health bar). The hero level is granted to the creep spawned by that tower.
	The base RPG stats all have per-level scaling which have different formulas per unit and per ability, which in turn makes a higher level entity better at its role. Examples: Creeps could gain health or resistance or movement speed. Towers could gain attack speed or penetration or mana or mana regen. Aura abilities could gain a larger multiplier. Slow abilities could gain an increased duration.
- **Damage Targeting** - Tower attacks and abilities have a deterministic targeting formula which filters for targetable units in range and sorts by highest hero level targets 1st (bosses and carries) and then lowest current health points (not percentage). Activateable friendly abilities would have custom scripted targeting.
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
- **Game Start** - You start with 1 chosen draft (tower and creep combo) built in the center of your maze. You have enough resources (food) to
	build one more tower. You start by fighting the spawned creeps created by your enemy's starting tower.

## The round

- **A new round starts on a fixed clock**, roughly a minute (tunable). The round does not wait for the previous one to be cleared.
- **The spawn happens continuously until unspawned creeps that round are exhausted**
- **There is no build phase and no pause.** You build and upgrade whenever you like,
  including in the middle of a fight. Whether you are actively fighting depends on how fast you
  cleared the last wave, not on a phase timer.

---

## Losing: too many creeps alive

- **The only failure state is overflow:** too many live creeps in your zone. No base health, no lives
  counter, no destroying towers.
- **The limit is relative, never a fixed number.** Each round your team's count of live creeps is compared with
  the average across the other teams still in the match, and the team furthest above that average is the outlier.
  It only actually loses once it sits a full 100% above that average but gives warnings as it approaches that measurement.
  What eliminates you is killing creeps significantly slower than the rest of the table.
- **The outlier rule is deliberate.** It behaves like removing statistical outliers: the worst board is the
  one that gets cut, not everybody who is having a bad round.
- **Eliminated players leave the average.** Two badly leaking teams partly protect each other, because
  together they drag the average up; it takes an extreme gap to lose two teams at once. Take one out and
  the average is recalculated without it, so the next worst team is now the outlier and the pressure on
  them goes up immediately.
- **Overrun happens through accumulation**, and cannot occur before the 1st boss at round 5. No warnings are
  shown during those early rounds.
- **Warning:** Approaching the limit should warn you in color-coded text. Yellow for 40% higher than average, Orange for 60% higher, Red for 80% overrun. 100% is instant loss.

---

## Teams: you win or die together

- **A team counts as one player for the purposes of losing.** Their live creeps are pooled into a single number and compared with the average as a single number, and the team is eliminated as a whole.
- **Losing clears every zone that team owns and stops its future spawns:** creeps the team had already sent keep walking the circuit until somebody kills them. The eliminated team drops out of the average, so the survivors re-average against each other.
- **Last team standing wins.** Teams are ranked as a team, in reverse order of elimination.

---

## Leaks

- **A leak is a creep leaving your zone alive.** It does not cost you health or points directly.
- **The creep's owner gets a small bonus gold bounty when it leaks**
- **An unkillable creep keeps paying on every lap.** This is intentional: leak bounty is unbounded, so a creep
  your maze cannot kill is a permanent income leak to its owner and a permanent stain on your streak.

---

## The shrine

- **A player-owned shrine exists**, in the style of Enfo's spell shrine: a fixed set of useful spells, each
  for a different situation. Each player has their own shrine, with the same abilities, but different current mana
  based on their previous spell casts. Spells can only target your assigned opponent and defense (your allied towers, your allied creeps, the incoming creeps your allied towers are killing).
- **Spells cost mana and have cooldowns**, so the skill is demonstrated by when and how you use them. Mana gained slowly over time based on the shrine's Mana regen stat.
- **Kingmaking avoidance** Because you can only target the same FFA designations (attack-left defend-right), you can't affect players you're not assigned to interact with. You could still choose to not pressure your assigned opponent allowing them to get streak bounties and save resources for interest bounties, but since defense and offense are strongly correlated, you'd likely be eliminated if you chose to build nothing or build poorly. Since gold is granted per round based on a percentage of units killed rather than a total, choosing not to swarm your enemy doesn't restrict their income.
- **Timing a spell is a small comeback lever.** Held for the round that matters, a spell can save your zone from leak or
  overflow, or make the wave you are sending more likely to leak.

---

## Possible players and modes

- Specified in Match Settings in Lobby before game start
- **One to four players**, in free-for-all, teams, or co-op. Every rule above is written for any
  number of zones; player count only changes the seating.
- **AI plays by exactly the same rules as a person.** It is a normal opponent, not a special mode.
- **Co-op is the same game against AI** instead of against humans. No rule changes.

---

## Winning, and ending a match

- **Last team standing wins.** Everyone else is ranked by reverse order of elimination: the last team
  to overflow finishes highest. That ordering is the whole result.
- **A match must not run long past about thirty minutes.** A decided ending should arrive shortly after that
  mark rather than a stalemate. Forcing it is the last thing that needs solving, not the first.
- **The current valve is escalation, and it runs on variety.** After round 30 every creep gains +1 HeroLevel
  per round. Units scale differently per stat, so escalation widens the gap between the best and the worst
  board instead of squeezing everyone equally, and a widening gap is what eventually produces an outlier.
  The failure case is two boards whose scalings happen to match: escalation is then a rounding error and the
  match drags. Random drafts make identical boards unlikely, but not impossible.
- **TBD** the valve, and it can stay open through playtesting. The obvious lever is tightening the loss
  threshold as the match ages — a 75%, then 50%, then 25% outlier is enough to lose — which forces an ending
  out of numbers that already exist instead of adding a system.

---

## Tunable dials

| Dial | Starting thought |
|---|---|
| Match length | ~30 min target |
| Spawn speed | ~500ms per unit |
| Creep walk time until leak | ~60 s |
| Towers per player at the end | ~15 |
| Build spots per zone | ~25 |
| Abilities per entity | 1 — activatable via combo trait |
| Creeps per wave, per player, wave 30 | ~50 |
| Live creeps near the end | ~250 total across all zones — the number the tuning aims at, not a cap |