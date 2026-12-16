For each test, setup 2 seated players as enemies. Only spawn 1 wave and kill the unit if it leaks to avoid considering multi-wave or multiple round-trip scenarios, run simulation until both waves have either fully died or completed 1 trip (all alive creeps have leaked 1x).
Each test is an A vs B scenario with a target metric for win/loss percentage of each.
Only allow the 'control' elements (elements that stay the same each test) to be the same on both A & B sides, don't allow the same randomly selected choices on both sides to avoid invalidating results of a single test since that element would simultaneously contribute an success and fail in the same test.
When logging test results only add metadata to distinguish the A vs B scenario so we know which element to adjust to move towards the target, but don't log whether it was associated with a creep or a tower because we care about the balance of a Soldier as a whole (creep+tower) because asymmetric balance is acceptable if a single soldier is strong as a creep but weak as a tower or visa-versa.

1) Have each player draft 1 soldier at random that's different from the other. (Which means no recipes will be activated). Run a single wave spawn and log whether the unit leaked or was killed (which should give 4 data points: 2 relationships between tower and creep, each storing true/false for kill and true/false for leak). After many tests, aggregate a per-tower and per-creep average (ignore the 2nd unit in the pair) of each of the following metrics and balance until values are within a target of 25% to 75% range:
creep leak percentage
creep killed percentage
tower leaked percentage
tower kill percentage
[this step ensures that on average a basic soldier is approximately similar total power creep+tower to other soldiers]

2) Identical setup to step 1 except activating all abilities of both soldiers (creep and tower)
[this step ensures that on average recipe activations on each soldier are approximately similar total power creep+tower to the activated abilities of other soldiers]

3) Identical setup to step 2 except activating all abilities of both soldiers (creep and tower) making it level 9 with its equipped matching sigil inventory item. Do not adjust sigil stats for balance, only HeroLevel bonus stat scaling and ability effectiveness stat scaling.
[this step ensures that on average a merged soldier is approximately similar total power creep+tower to other merged soldiers]

4) Identical setup to step 3 except labeling one player as projected_winner and the other as projected_loser. For winner, activate 50% of each drafted soldier's abilities at random, for loser do not activate any abilities of any of its soldiers. Then for each spawned creep, log if the prediction was accurate true/false (winner is expected to kill all incoming creeps. loser is expected to leak all incoming creeps) log the same win/loss result to both the creep and to all attacking towers in that zone (since leak is a per-creep metric but it is attacked by many towers whose cumulative damage determines if it leaks). Balance so that prediction for each unit is accurate 75% or higher and incorrect 25% or lower.
[this step ensures an activated ability is not so powerful or weak that it swings the balance too drastically and that a ratio of 2:1 extra activations on average is enough to swing the balance on a per-soldier basis]

5) Identical setup to step 4 except winner drafts a completely random group of 5 soldiers and loser drafts a completely random group of 3 soldiers. Force all abilities active on all towers and creeps. 
[this step ensures that a unit should not be so powerful or weak that regardless of its paired soldiers it swings the balance too drastically and that a 5:3 ratio of extra soldiers on average is enough to swing the balance]

6) Identical setup to step 5 except both winner and loser draft a completely random group of 5 soldiers at level 3 (which allows 1 equippable item max). Force all abilities active on all towers and creeps. Iterate over each equippable non-sigil item and equip 1 copy of it only onto all the winner soldiers (loser soldiers have none) and re-do the same test using the same drafted soldiers against each item. Log for each item if the prediction was accurate true/false. Run many different random drafts against each item. Balance so that prediction for each item is accurate 75% or higher and incorrect 25% or lower.
[this step ensures that an item should not be so powerful or weak that regardless of its paired soldiers it swings the balance too drastically and that a ratio of 1:0 extra items per unit on average is enough to swing the balance]