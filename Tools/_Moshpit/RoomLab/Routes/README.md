# Long March worktop survey

This standalone report samples [Room Lab](../../../../docs/structures.md#continuous-furniture-and-worktop-finds)
with mixed Long March and individual fixtures. Open the HTML directly. Switch between bundles,
individual item IDs and routes. The CSV button exports the filtered table at the selected distance.
Hover over a find on the walk for its coordinates, search distance and contents.

## Reference run

Seeds 1–32 took 61,386 steps in total to reach beacons placed about 1,500 tiles from spawn.
The median route was 1,905.5 steps. Each radius includes all smaller radii.

| Steps off route | Mean walkable tiles | Stocked worktops | Mean per route | Median | New bundles | Jackpots | Routes with a jackpot |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 1,919 | 226 | 7.1 | 5.5 | 70 | 2 | 2/32 |
| 4 | 7,730 | 737 | 23.0 | 19 | 227 | 3 | 3/32 |
| 8 | 13,245 | 1,444 | 45.1 | 44 | 426 | 11 | 9/32 |
| 12 | 18,889 | 2,177 | 68.0 | 61.5 | 650 | 16 | 13/32 |
| 16 | 24,647 | 2,941 | 91.9 | 87.5 | 864 | 24 | 16/32 |

At eight steps the 32 routes ranged from 9 to 84 finds. All 79 regular bundles and 8 of 14 jackpots
appeared. At a 1% jackpot rate, the observed numbers of worktops imply a 35.2% average chance of at
least one jackpot at that radius. The sample yielded 28.1%. Use the configured probabilities for
rare items, since even at 16 steps two possible jackpots never appeared.

## Placement and loot

The reference points for the individual scoring rules were Box, Bagel, Snowy Labs and Maints.
On the primary station grids, 471 of 596 tables on Box and 327 of 443 on Bagel touched another table.
Of the chairs beside a table or computer, 129 of 149 and 122 of 144 respectively faced one. None
of the 103 potted plants touched another plant. The dungeon templates also showed two useful extremes,
with furniture at the perimeter and furniture grouped in the middle. These observations informed
preferences for neighbors, walls and rows. The Lab places each fixture independently and tests the
free floor as it goes.

The [worktop finds table](../../../../Resources/Prototypes/_Moshpit/long_march.yml) draws on SpaceBlock and the SS14 review index. Each eligible worktop
has a 30% roll. Keep the lowest passing roll per sampling area. The existing department pool supplies
70% of finds and its eight new bundles supply the other 30%. A separate 1% roll adds a jackpot.
A jackpot with weight 10 out of 100 therefore appears on 0.1% of successful finds. A weight of 10
in a department's new pool means 3% of successful finds in that department. Repeated IDs count as
multiple items, and a stack counts as one entity.

## Rebuild

Use Node with Playwright, Chromium at `/usr/bin/chromium` or `$CHROMIUM`, and Python 3. From this
directory run the following after [building Room Lab](../../../../docs/structures.md#room-lab).

```sh
work=$(mktemp -d)
node sample.cjs "$HOME/Documents/Moshpit-Room-Lab.html" "$work" 32 3 1
python3 package.py "$work" "$HOME/Documents/Moshpit-Loot-Survey.html"
```

The three numbers specify the seed count, concurrent pages and first seed. For friendly item names,
pass `--items /path/to/data/items.tsv` from the SS14 review to `package.py`. The reference run used
snapshot `34261045ce4f`. Each page generates a disk large enough for a full trip. Allow several
minutes and roughly 1 GB per simultaneous page. Remove the temporary directory after packaging.

## Measurement

1. Run the packaged generator and district worker. A bounded integer array stores tile ownership to
   avoid millions of map entries. Use the same seed, bearing and distance as the game. Choose the
   nearest free floor to the target, approximating the server's section-local beacon placement.
2. Flood bare floor from the target for a lower bound. Run A* from the origin with four cardinal
   neighbors, open doors and all fixtures blocked. Furnish rooms as the search reaches them. Keep one
   shortest path on the generated floor, ignoring rewards.
3. Flood from all path tiles together out to 16 steps. Count each find once at the minimum distance
   to a walkable tile beside its worktop. Reject searches clipped by the growth frontier. Zero steps
   means the worktop can be reached directly from the path.
4. For expected counts, apply the draw weights to the observed number of eligible worktops in each
   department. For the chance of any jackpot, average `1 - (1 - p)^n` over the routes, where `n` is
   the number of finds on each route and `p` is the extra roll chance.

The survey measures opportunities. Searching every branch costs time. Storage contents, detour rewards,
access checks, enemy pressure, powering equipment and carrying capacity are outside the model. The game
uses the same pools. It places whole furniture groups and powered equipment, so the survey’s
worktop positions and counts describe the individual placement experiment.
