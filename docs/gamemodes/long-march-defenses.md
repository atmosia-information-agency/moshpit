# Long March defenses

Prepare for [night attacks](long-march.md#night-defense) and the extraction fight. Use
**Construction → Structures** to build barricades, gates and traps. The sentry needs a security
techfab. This playtest uses original barricade and trap sprites and stock turret art.

## What the team can do with a crowbar

Keep the starting loadout. Explorers can take a stand at an existing table, close off a side
passage, or clear a loop through a large room and kite. They should be able to survive the first
night with crowbars even if they miss every workshop.

A [banquet table](../../Resources/Prototypes/_Moshpit/long_march_furniture.yml) has five wooden
sections. The starting crowbar can [pry off each top](../../Resources/Prototypes/Recipes/Construction/Graphs/furniture/tables.yml)
for one plank in one second. The frame stays behind. Strip two tops
for a low barricade and keep the others to fight around. Strip all five for a barricade and gate,
or make a bat if someone found a slicing tool. A screwdriver opens up another source of wood.
[Each wooden chair](../../Resources/Prototypes/Recipes/Construction/Graphs/furniture/seats.yml)
yields three planks.

Look for [emergency closets](../../Resources/Prototypes/_Moshpit/long_march_stock.yml) too. They
already have an 85% chance of [five inflatable walls and one door](../../Resources/Prototypes/Catalog/Fills/Lockers/emergency.yml).
Use them to delay a flank. The ordinary four-plank [wooden barricade](../../Resources/Prototypes/Entities/Structures/barricades.yml)
blocks shots and melee. Keep it for closing a passage completely.

## Build the line at each stop

Use hand construction and the materials found nearby. No lathe, power or special kit is needed
for the line. Leave stock barricades and doors alone.

| Piece | Build | What it buys |
| --- | --- | --- |
| Low wooden barricade | 2 planks, 2 seconds | A firing position cheap enough to abandon. Aim for one spear user to stop a lone drone before it breaks. |
| Low steel barricade | 3 steel sheets, 3 seconds | The same firing position with about twice the time to breach under the same attack. |
| Wooden or steel gate | Add one matching plank or sheet and 1 second to the low version | Lower it for a retreat and raise it behind the last explorer. Match the fixed section’s durability. |

A stack of ten steel sheets makes two fixed sections and a gate. Test that line across a
three-tile corridor. A prepared team can shoot over all three sections. Opening the gate means
giving up the middle lane until the last teammate is through.

- **Low means one occupied floor tile.** Keep sight and projectiles clear in both directions.
  A wielded spear reaches 2.25 tiles with either attack. Only a light thrust can cross one
  low section. Claws, crowbars and bats keep their normal reach.
  A full tile of separation buys distance. Check corners and diagonals where the two sides can
  still be close enough to trade hits. Friendly fire still applies.
- **Only explorers operate the gate.** Press **E** from either side. Nobody
  opens it by bumping into it. Xenos can follow through an open gate. Refuse to raise it on an
  occupant. A closed gate must have the same choices as a fixed section for a hunter, either take
  a detour or break it. Opening, prying and dismantling are unavailable to xenos.
- **Take it down with the starter crowbar.** Use a one-second interruptible pry for wood and two
  seconds for steel, gates included. Return the full cost when intact and one fewer unit when
  damaged. Destruction gives no refund. Interrupt on a fresh hit and recheck the piece at completion
  so two explorers cannot both collect it. Preserve damage when toggling a gate.
- **Carry materials to the next camp.** Pry down the sections you want to take. Anything still
  standing stays behind when you pack a machine.

## Three defenders on night three

**Two rows buy time, but the spears only come into play after the front row breaks.** At tile
centers the first enemy is three tiles away. Once it moves into the gap, the distance is two.
In a server test against a lone low section, all three side-by-side explorers could stab the
same drone. The two diagonal thrusts traveled √5 ≈ 2.236 tiles. Across a continuous three-wide
row those diagonals touched two sections each, so only the center explorer landed a hit. Try
moving the spear users closer together or firing over both rows while the outer row holds.

The [night schedule](long-march.md#night-defense) calls for 14 drones and one runner. Three
drones open at 0:00. A runner and two drones spawn at 1:00, followed by three drones each at
1:12, 1:24 and 2:00. The main attack alone has 690 health. The whole night has 1,170 health and
takes 73 successful light thrusts with [wielded reinforced spears](../../Resources/Prototypes/Entities/Objects/Weapons/Melee/spear.yml).
These are scheduled groups. Travel, the living cap and blocked entries can change the fight.

| Measured on the server | Drone | Runner |
| --- | ---: | ---: |
| Health | 80 | 50 |
| Thrusts to kill at 19 piercing | 5 | 3 |
| Damage per claw hit on [low steel](../../Resources/Prototypes/_Moshpit/long_march_barricades.yml) | 6 | 5 |
| Unopposed hits to break one 84-health section | 14 | 17 |
| From first hit to breaking both rows alone | 27.9 s | 34.1 s |

Three drones striking together break the first section in five volleys, about 4.1 seconds after
the first hit. The table below estimates the next exchange on a fresh inner section. Assume one
swing per combatant per round, no movement delays, no misses, no damage in transit and all three
defenders able to focus the same enemy, switching immediately on each kill. The low estimate
puts the spears first each round. The high estimate puts the claws first.

| Enemies attacking one section | Thrusts needed | Spear volleys | Damage aimed at the inner section |
| --- | ---: | ---: | ---: |
| Runner first, then two drones | 13 | 5 | 36–53 |
| Three drones | 15 | 5 | 48–66 |
| Four drones | 20 | 7 | 84–108 |

Even with perfect focus, the first two main groups together can exhaust the inner section if
both reach the same spot. With only one spear able to reach, three drones deal 84–90 damage
by the first kill. That is already a breach. Compare repeated pressure on one panel with a
split attack before raising the scheduled count. Positioning and rebuilding can change the
outcome as much as another attacker.

## How hunters share a breach

The [hunter settings](../../Resources/Prototypes/_Moshpit/long_march_hunters.yml) let each type
weigh cooperation and crowding independently. The first playtest uses `breachHelp = 0.8` and
`routeCrowding = 0.04` for all three types. For a one-tile barricade with `n` other hunters
already routed through it, multiply solo breach time by `1 / (1 + 0.8n) + 0.04n²`. Walking a
shared tile and opening a door use just `1 + 0.04n²`. These weights affect route choice only.
Claws still have to land every hit.

| Other hunters using this tile | 0 | 1 | 2 | 3 | 4 | 5 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Breach cost relative to solo | 1.00 | 0.60 | 0.54 | 0.65 | 0.88 | 1.20 |
| Walking cost relative to solo | 1.00 | 1.04 | 1.16 | 1.36 | 1.64 | 2.00 |

A hunter can join an existing breach even when a different panel is a little weaker. A longer
shared approach makes a flank attractive sooner. A single usable corridor remains an option
regardless of how many hunters are already there.

A Long March xeno deals at least two damage per claw hit to destructible structures after material
resistance. A steel locker takes 30 such hits. In a one-lane server test a lone drone broke a
350-health reinforced wall in about three minutes. The remaining girders kept it from hitting
the explorer until nearly four minutes. Hunters compare routes against the current obstacle and
reassess when it changes. They can underestimate the full time through layered construction.

## Traps that also work in open rooms

Try the snare first. Let players place it on the inside of a corner, draw a runner across it and
turn to fight. At a doorway, set it one tile beyond the line or at the second position. Keep a
clear way back. An alarm on a side entrance is useful even if nobody is watching it.

| Trap | Hand recipe | Effect |
| --- | --- | --- |
| Cable snare | 3 low-voltage cable and 1 metal rod | Snap audibly and halve the first creature’s speed for 2 seconds. A healthy runner drops from 6 to 3 tiles per second. Take 2 seconds by hand to reset. |
| Sharp debris | 1 glass shard and 1 low-voltage cable | Spend the strip on the first crossing for 10 piercing damage. One clean wielded bat hit could then bring a runner to its slowdown threshold. |

Both trigger on explorers as well as xenos. Place one trap per tile. A second snare cannot
multiply or extend an active slow. Point at the cable or shards and press **E** to disarm.
Press **E** with a free hand to reset a snare. **Alt-click** an inactive trap to recover its parts. Spent debris gives nothing back.

## A sentry for one approach

Print an empty **sentry kit** at a security techfab with 10 steel, 4 glass and 2 plastic.
It takes six seconds. The kit uses the [disposable turret](../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Turrets/turrets_ballistic.yml)
mount. Bring ammunition and choose a firing lane.

- Hold the blue kit and click clear floor. The sentry faces away from you. The preview shows its
  90-degree arc out to eight tiles. It targets living hunters and fires over low barricades.
  A teammate can still walk into a bullet. Keep the arc off the escape route.
- Load one standard [ten-round pistol magazine](../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Ammunition/Magazines/pistol.yml).
  At [16 piercing per hit](../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/Bullets/pistol.yml),
  that is five seconds of sustained fire and at most two fresh 80-health drones on paper. A trio
  faces four attackers every twelve seconds during the fourth night’s main attack. Someone must
  reload, cover the rest or abandon the lane.
- Press **E** to arm or disarm. **Alt-click** to eject the magazine. A red magazine icon means
  the gun is empty. It fires twice per second and leaves inert scrap when destroyed.
- Right-click the sentry and choose **Fold into kit**. Stay still for two seconds. The blue kit
  takes **2×2 inventory cells** and keeps the magazine, remaining rounds and damage. Click clear
  floor to aim it again, then press **E** to rearm it.

## What to test first

1. Run the same first night with crowbars alone, then allow two scavenged planks and a snare.
   Compare injuries and escapes in a hall and at a doorway. Include a solo run with no steel.
2. Compare a table, low wood and low steel against one drone and a pair. Measure first contact
   to breach, test attacks in both directions, and have a teammate close a gate during a pursuit.
   Check that a hunter switches to breaking it or walks around. Try salvaging under attack.
3. Give a trio a sentry and two magazines on night four. Compare against keeping those rounds in
   pistols. Count hits, ammunition spent, reloads and friendly fire. Repeat at extraction. If the
   lane defends itself for the whole attack, investigate targeting and ammo supply before adding
   more xenos.

## Fork references and sprite licenses

These are references for an independent Moshpit implementation. No fork code, YAML or sprite files
were copied into the game. Links pin the reviewed revisions. Check each file’s terms separately
before any import.

| Fork | What to learn from it | Code terms to check |
| --- | --- | --- |
| [Goob](https://github.com/Goob-Station/Goob-Station/blob/a88e8545f3a22cd00224ffd6b154f740564c98ad/README.md#license) | [Steel and plasteel gates](https://github.com/Goob-Station/Goob-Station/blob/a88e8545f3a22cd00224ffd6b154f740564c98ad/Resources/Prototypes/_Goobstation/Entities/Structures/Walls/barricades.yml) lower in place. Keep the manual toggle. Check for occupants when closing. | AGPL-3.0-or-later by default. Check file-specific alternatives. |
| [Monolith](https://github.com/Monolith-Station/Monolith/blob/37218115be56349ce439715ef609f92837413977/README.md#license) | [Razor wire and sandbags](https://github.com/Monolith-Station/Monolith/blob/37218115be56349ce439715ef609f92837413977/Resources/Prototypes/_Nuclear14/Entities/Structures/Furniture/barricades.yml) combine slowing, damage or projectile cover. Separate the trap effects. The [Mk290](https://github.com/Monolith-Station/Monolith/blob/37218115be56349ce439715ef609f92837413977/Resources/Prototypes/_Mono/Entities/Objects/Misc/turrets.yml) takes a player-supplied magazine. | AGPLv3 as a whole. File and history matter, including MPL 2.0 with Exhibit B removed for newer original contributions and older MIT material. |
| [RMC14](https://github.com/RMC-14/RMC-14/blob/488fa05547c7b2a6c0a87cb067b86eb0ff23c1c2/README.md#license) | [Barricades](https://github.com/RMC-14/RMC-14/blob/488fa05547c7b2a6c0a87cb067b86eb0ff23c1c2/Resources/Prototypes/_RMC14/Entities/Structures/Walls/Barricades/barricade_base.yml) show wire and use directional cover. Its [portable stack](https://github.com/RMC-14/RMC-14/blob/488fa05547c7b2a6c0a87cb067b86eb0ff23c1c2/Resources/Prototypes/_RMC14/Entities/Objects/Tools/folding_barricade.yml) tracks damage per section. Use visible condition and leave portable stacks out. | MIT for RMC14 code. Preserve applicable notices if ever reused. |

### Sprite shortlist

Each link points to the RSI metadata. The listed credits apply across the selected states in the
reviewed files. The license column covers artwork only.

| Use | Source and candidate states | Credit | License and decision |
| --- | --- | --- | --- |
| Low wood, steel and gate | [RMC14 barricades](https://github.com/RMC-14/RMC-14/blob/488fa05547c7b2a6c0a87cb067b86eb0ff23c1c2/Resources/Textures/_RMC14/Structures/Walls/Barricades/barricade.rsi/meta.json) · `wooden`, `metal`, `folding_metal`, `folding_metal_closed` | CM-SS13 development team. Keep both original DMI references. | CC BY-SA 3.0. First choice to inspect together. A wooden gate would need distinct art. |
| Steel gate alternative | [Goob steel](https://github.com/Goob-Station/Goob-Station/blob/a88e8545f3a22cd00224ffd6b154f740564c98ad/Resources/Textures/_Goobstation/Structures/Walls/Barricades/steel.rsi/meta.json) · `base`, `folding`, `folding_folded` | CM-SS13 development team via Goob | CC BY-SA 3.0. Same source family. Choose one set. |
| Cable and trap marker | [RMC14 wire](https://github.com/RMC-14/RMC-14/blob/488fa05547c7b2a6c0a87cb067b86eb0ff23c1c2/Resources/Textures/_RMC14/Objects/barbed_wire.rsi/meta.json) · `barbed_wire` and [Monolith plate](https://github.com/Monolith-Station/Monolith/blob/37218115be56349ce439715ef609f92837413977/Resources/Textures/_Mono/Objects/Weapons/Traps/pressureplate.rsi/meta.json) · `pressure_plate` | VictorJob for the wire, eckoaurum (Discord) for the plate | CC BY-SA 3.0 each. Both need work to read as armed and spent snares. |
| Sentry | [Existing turret](../../Resources/Textures/Objects/Weapons/Guns/Turrets/turrets.rsi/meta.json) · `syndie_off`, `syndie_lethal`, `syndie_broken` | tgstation, original commit in local metadata | CC BY-SA 3.0. Use the existing resource. Distinguish the friendly variant visibly. |
| Excluded cover | [Monolith Nuclear14 barricades](https://github.com/Monolith-Station/Monolith/blob/37218115be56349ce439715ef609f92837413977/Resources/Textures/_Nuclear14/Structures/Furniture/barricades.rsi/meta.json) · `sandbag_single`, `barbedwire_single` | MS13 via Nuclear14 | **CC BY-NC-SA 3.0**. Leave out to avoid adding a noncommercial restriction. |

For any future import, follow the [project attribution rules](../coding-guidelines.md#keep-text-and-assets-maintainable).
Keep the full original credits and upstream links, add the pinned fork source and exact states used,
link the [CC BY-SA 3.0 license](https://creativecommons.org/licenses/by-sa/3.0/), identify changes
and distribute adapted art under the same license. Check for artist overrides in the source history.
[CM-SS13’s attribution guidance](https://github.com/cmss13-devs/cmss13/blob/2f4c415e5681333e6de474f1f027087101452d31/README.md#licenses)
credits the active development team unless the contributor says otherwise. Recheck any overlays,
held states and sounds separately. Do not infer their terms from the main sprite.
