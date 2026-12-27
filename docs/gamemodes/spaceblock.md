# SpaceBlock

Two teams start on small platforms in open space. Each knows where its own hub is. Find the enemy, build a
base and bring home salvage to equip a raiding party. **Destroy the enemy hub to stop their respawns, then
eliminate the survivors or protect your own hub for five minutes.**

SpaceBlock is the default [Moshpit](../../README.md) playtest. The current build covers a full match with
scouting, bridge construction and a steel economy. The [local playtest](#local-playtest) describes what you
can play now. Later sections also cover planned features. **Playtest values** are starting points for balance and
**candidates** are options to try.

- [Match flow and victory](#match-flow-and-victory) · [Map and travel](#the-map) · [Scouting and communications](#scouting-and-communications)
- [Hub and economy](#the-hub-and-the-economy) · [Research](#research) · [Wreck expeditions](#wreck-expeditions)
- [Playtest values](#playtest-values) · [Implementation plan](#implementation-plan) · [Open questions](#open-questions)

## Local playtest

[Start a local match](../../README.md#run-a-local-match) or [host for launcher users](../playtesting.md).
Aim for **3v3 or 4v4**. Ready up in the lobby.
One player can explore the arena alone. Teams are assigned automatically. The HUD shows your team, objective,
spawn protection, damage to your hub and any active countdown. The lobby will get a mode vote when there are several full modes.

1. Find your team's glowing hub in the middle of the platform. You start with a team uniform, hardhat,
   shoes, a crowbar and a directional scanner. Click your hub with an empty hand to spend team steel.
   Use the free starting gear on the floor first. Players have no hunger or thirst requirements.
2. Equip a blue jetpack on your back and use **Toggle jetpack** to maneuver off the platform. Both teams
   use blue jetpacks. Save gas by switching it off while coasting. You can survive and speak in vacuum.
   If stranded, use `/suicide` to give up your current life and leave the gear behind. Check that your hub
   still stands first. Once it falls, death eliminates you for the rest of the match.
3. Search for the other 17 × 17 platform, 120–220 tiles away in a random direction. Send scouts in different
   directions. Hold your scanner and click where you want to scan outside combat mode. It checks a line 40 m
   long every 0.6 seconds at most. It skips your grid, including its bridges, and reports the first surface and
   distance privately. A miss only rules out that line. Sweep across the horizon as you travel.
   Pistols are for fighting players. Wield a sledgehammer to break a hub.
4. After the first hub falls, watch the timer. If you lost yours, destroy the other hub before time runs out.
   If yours is intact, defend it or hunt down the remaining opponents.

The [arena](../../Resources/Maps/_Moshpit/spaceblock.yml) has two fixed grids. The [prototypes](../../Resources/Prototypes/_Moshpit/spaceblock.yml)
set the timers, equipment, separation and hub durability. At 2,400 damage a hub breaks. With the starting
weapons that takes about 55 wielded sledgehammer hits, 300 crowbar hits or 600 standard pistol rounds.
Direct attacks on your own hub are blocked. Power networks, team intercoms, research and salvage expeditions
come later.

### Using team steel

Each hub starts with **60 steel**, gains one sheet every three seconds and holds up to **120**. The team
fabricator spends from this shared supply. Click a product to receive it in a free hand or at your feet.
Once the hub is gone, the team loses production and its remaining stock. Physical supplies stay in play.

| Product | Steel cost |
| --- | ---: |
| 40 metal rods | 10 |
| 20 steel floor tiles | 5 |
| 10 steel, glass or plastic sheets | 10 |
| 10 cloth | 5 |
| 10 LV cable coils | 3 |
| Filled utility belt or sledgehammer | 8 |
| Filled jetpack | 12 |
| Mk 58 pistol | 15 |
| Pistol magazine | 5 |
| 5 gauze rolls | 3 |
| 5 bruise packs | 4 |

Use **G** for standard SS14 construction. The fabricator provides common ingredients, so recipes retain their
original requirements. For example, take glass, search for *window*, choose the ordinary window and place its
construction ghost. Right-click to stop placing ghosts, then click the outline with glass in hand. A window
uses two sheets. A grille uses two rods. Recipes needing unavailable materials or machines remain in the menu.

The fabricator offers a bulk discount on rods. Spend 30 steel on three orders to carry 120 rods. There is no
way to deposit products back into the hub for credit.

### Building a bridge

Hold metal rods outside combat mode. Click next to the platform to place one lattice tile, or **hold the mouse
button and walk toward the cursor** to keep extending the bridge. Aim several tiles ahead to build straight.
Drag nearby to fill individual cells. A stack holds 120 rods. Each new lattice tile consumes one rod. Drag steel
floor tiles over lattice to upgrade it to plating. Repeated placement stays on the current grid and never
replaces an existing deck. Use wirecutters on exposed lattice to cut a path and recover the rod.

## Match flow and victory

One server hosts one match. Use the SS14 lobby, team assignment, a short preparation period, live play, a
results screen and round cleanup. Keep the match state on the server. Show both teams the current objective,
hub losses and any active countdown.

| Situation | Result |
| --- | --- |
| Both hubs intact | Both teams can respawn indefinitely. A temporary team wipe does not end the round. |
| First hub destroyed | Stop that team's respawns immediately. Start a single five-minute countdown. |
| Team without a hub loses its last living player | The team with the surviving hub wins immediately, including if the wipe preceded the hub loss. |
| Five minutes elapse with one hub still intact | The team with that hub wins, even if enemy survivors are hiding. |
| Second hub destroyed during the countdown | Cancel the countdown. Both teams enter sudden death without respawns. |
| Both hubs destroyed together | Enter sudden death directly. |
| Sudden death | The last team with living players wins. Simultaneous elimination is a draw. |

Hub destruction is permanent. A team that loses its hub can still force sudden death by finishing a counterattack.
For example, if Red loses its hub at 18:00 and destroys Blue's at 22:50, the former 23:00 deadline no longer
awards Blue a win. The server checks both hubs and both teams before awarding a result. A second hub lost on
the expiry tick forces sudden death. An empty team loses as soon as its hub falls.

**Candidate for stalled rounds.** After a grace period in sudden death, periodically reveal approximate survivor
locations. If teams routinely fail to find each other before either hub falls, try progressively clearer hub
signatures late in the match. Preserve the initial search.

### Players, death and spectating

- Balance teams at round start and assign late joiners to the smaller roster. Break ties randomly. The first
  hub loss closes both teams to new players. Reconnecting players keep their team and current body or camera.
- Death or body destruction ends a life. Critical, unconscious and disconnected players with living bodies
  still count. A corpse that could be revived does not count.
- While the hub lives, respawn players after 12 seconds at one of eight points near it. Losing a hub cancels
  pending respawns. Protection lasts three seconds and ends early on a melee attack attempt, gunfire or a throw.
- Respawn with basic clothing, team identification and minimal tools. Leave equipment on the body for recovery
  or theft. Teams manufacture replacement weapons. Cheap defensive weapons are available from the outset.
- While waiting to respawn, view the friendly hub. Eliminated players automatically follow a living teammate.
- Dedicated spectators sit out the match. The camera automatically follows a player from either side. There is
  no free flight or manual target selection in this playtest.

## The map

Place two premapped platforms in a finite region of otherwise empty space. Randomize absolute positions,
relative bearing and hub separation within configured bounds. Give both teams equivalent layouts, starting
materials, lathes and spawn access. Keep the starting grids fixed and intact. Their original floor tiles are
indestructible. Structures on those tiles, including the hub, and player-built extensions can be destroyed.

Leave the enemy location unknown. Check GPS, navigation displays, map origins, station names, research server
lists, radio messages and spectator views for accidental clues. A player should be able to infer a base's
location by following a bridge or watching traffic. A known map center and perfectly mirrored spawns would
let them calculate it immediately.

### Vacuum, construction and travel

Players can live and talk in vacuum without breathing gear, pressure protection or passive cold damage from
space. Preserve fire, electrical damage, explosions, momentum and the consequences of getting stranded.
Apply the same rules on initial spawn, late join and respawn.

| Method | Use and trade-off |
| --- | --- |
| Throwing yourself into space | Free, quiet travel. A bad launch can leave you without a way to turn or stop. |
| Lattice | Cheap permanent routes to wrecks and outposts. Easy to cut and easy for enemies to follow. |
| Plating | More expensive expansion that supports machinery, buildings and defenses. |
| Grappling gun | Fast, reusable and discreet near anchor points. Limited reach in open space. |
| Jetpack | Controlled movement anywhere. Fuel and a visible exhaust signature make powered travel costly. |

Make routine construction one click. Holding the button should repeat placement where it makes sense, especially
when laying long paths. Draw materials from inventory automatically. Aim for a tool with selectable construction
types, quick dismantling and material recovery. Candidates for later research include ranged construction and
rapid deployment. Players should be able to cut bridges, salvage machines and turn wrecks into forward bases.

**Disable shuttles for the initial game.** A later feature could allow expensive, slow and conspicuous mobile
forward platforms for cargo, industry and coordinated assaults. A separate atmospheric variant could restore
breathing and pressure requirements alongside EVA suits and convenient enclosed hallway construction.

## Scouting and communications

### Directional scanner

Give teams access to a handheld scanner from the start. Cast a single ray from the user toward the cursor,
skip the current grid and empty space, and report the first actual tile on another grid and its distance.
Lattice counts. A floating scout can scan for a landing site. Report neither ownership nor the people,
machinery or loot on the grid.

> Detected steel plating 32.4 metres away.

> No surface detected within range.

A scout might find a wreck, a bridge back to a base or a deliberately misleading trail. Candidates for research
include extra range, a narrow fan of rays and a stationary scanning array. Start without omnidirectional radar.

### Jetpack signatures

A nearby player using thrust produces a directional glow at the edge of the observer's screen. Brightness gives
an approximate sense of distance. Show no team label, exact position or remote player sprite. Let the glow fade
after thrust stops. A pilot can accelerate, coast unseen and risk detection again when braking. Prefer charging
fuel for thrust on the same basis. Test whether short bursts make travel too cheap.

### Team radio

Start with local speech and cheap stationary intercoms. Construction automatically tunes an intercom to the
builder's team. A scout must return, build a communications post or find a friendly intercom to share a report.
Portable radios are a research unlock, followed by hands-free headsets. Battery-powered remote intercoms,
transmitting scanner readings, distress beacons and jamming are candidates. Automated information gives radios
value even for teams using external voice chat.

The operational hub transmits team alerts for nearby enemies, damage and critical integrity. Limit repeated
warnings. A proximity warning gives defenders time to react without revealing attacker counts or positions.
For example, a base intercom might announce *Enemy presence detected within 12 metres.* A match-wide hub loss
and the resulting countdown must remain visible even to players away from receivers.

## The hub and the economy

The [playtest fabricator](#using-team-steel) handles purchases directly. The following design covers future
lathes and research. Keep steel as the single currency and supply physical ingredients for existing recipes.

Each starting platform has a hub and lathes. The hub generates power, steel and research points over time,
provides respawns and identifies the team that owns the base. Keep team research independent of replaceable consoles.
Give the hub a bounded internal material store. Let players withdraw physical stacks for handcrafting and
construction or feed connected lathes directly. Avoid generating loose items indefinitely.

**No upgrades to passive income.** Basic supply should support construction and recovery after a failed raid.
Make advanced materials scarce enough to force choices. Reward work through more efficient scrapping, better
salvage tools, cargo handling, magnetic retrieval, wreck detection or improved analysis of recovered artifacts.

| Candidate material | Uses |
| --- | --- |
| Steel | Construction, machinery and ammunition |
| Glass | Electronics, machinery and windows |
| Plastic | Equipment, components and medical supplies |
| Gold | Advanced electronics and research equipment |
| Plasma | Energy weapons, explosives and advanced manufacturing |
| Uranium | High-end power equipment and weaponry |

### Attacking and defending

Start with durable hubs, cheap unlocked weapons, reinforcements close to home and the proximity alert. These
should give defenders a chance to swarm an early attacker. Protect hubs against friendly damage. Keep deliberate
demolition viable for attackers who invested in the equipment. Test the following uninterrupted attack times
before settling on health and resistances.

| Attack | Playtest target |
| --- | --- |
| One player with a basic melee weapon | At least 5 minutes |
| One player with a basic firearm | Several minutes and an impractical amount of ammunition |
| One player with dedicated demolition equipment | 30–60 seconds |
| Coordinated late-game assault | 10–20 seconds |

**Candidate.** Allow expensive repairs only after a damage-free interval. Test whether a large repair crew can
stall an assault indefinitely. Repairs cannot restore a destroyed hub.

## Research

Each team has its own point balance, queue, unlocked technologies and lathe recipes. Both start with the same
fully visible technology tree. Follow Monolith's layout with explicit prerequisites, branch connections and
point costs. Show the unlocks before purchase. Give teams room to specialize. A rapid assault with mobility
and explosives should play differently from a fortified base with automated defenses.

### Choosing research

The preferred first design is an elected team leader. Players volunteer and their team votes during preparation.
The leader buys and queues research. Everyone on the team can inspect the tree, balance, queue and completed
purchases. Leadership persists through death. It grants no exclusive control over supplies, lathes or building.
Team announcements and strategic markers are possible additions.

Allow the team to replace its leader by vote. Arrange a replacement after a sustained disconnect or inactivity.
Use team voting if nobody volunteers. The alternative proposal system gives each proposal a 60-second timeout
and prevents its author from submitting another during that interval. Try it as a fallback if needed. Avoid
making every purchase wait a full minute when research is coming in quickly.

### Candidate branches

| Branch | Possible paths |
| --- | --- |
| Engineering | Reinforced walls and blast doors, rapid and ranged construction, faster lathes |
| Mobility | Improved grappling guns, fuel efficiency, high-thrust jetpacks |
| Ballistics | Automatic or precision weapons, advanced and armor-piercing ammunition |
| Energy | Power storage, energy weapons, portable shields and high-power equipment |
| Electronics | Portable communications, detection, automated defenses and jamming |
| Medicine | Combat treatment, stimulants, resuscitation and field revival |

Cross-branch prerequisites can make expensive capabilities a deliberate commitment. For example, a laser
turret might require automated defenses, energy weapons and improved power storage. Any power improvements
should preserve the rule against upgrading passive income. Research may improve energy storage or efficiency.

## Wreck expeditions

Generate a field of premapped wrecks with hostile NPCs and physical loot. Leave out asteroids and rock fields.
Give each team comparable access to nearby low-risk wrecks. Place the most valuable sites where both teams
can contest them. Randomize the exact contents and locations so finding one site does not reveal the other
team's route. Keep wreck density roughly constant as the map grows.

| Candidate site | Opposition | Possible salvage |
| --- | --- | --- |
| Cargo shuttle | Empty or minor pests | Basic material stacks and cargo equipment |
| Medical outpost | Hostile creatures | Medicine and treatment equipment |
| Research station | Robots or anomalies | Research point disks and electronics |
| Military wreck | Armed NPCs | Weapons, ammunition and armor |
| Industrial platform | Maintenance robots | Advanced materials and machinery |
| Large derelict | Several hostile groups | High-value mixed loot |

Wrecks persist for the match. Supplies run out. Players can strip a wreck, occupy it, ambush returning scouts
or recover equipment from a failed expedition. Loot must justify leaving the base even when a team could wait
for passive income. Watch whether early salvage decides the match before adding artificial catch-up rules.

Use existing physical research point disks first. A scout must bring the disk back and apply it to a research
server to credit the points and consume the disk. Interception and theft are part of the trip. Discipline
discounts and exceptional blueprint rewards are later candidates.

## Playtest values

Use **3v3 or 4v4** for the first building and scouting test. Record time to first contact, rods spent per
bridge, time to re-equip after a wipe and whether teams run out of steel. Check how often scouts return or
get stranded. Keep the 40-tile scan range and 120–220 tile separation for this trial.

The longer-term target is **5v5** and **25–40 minutes**. There is no scheduled transition between stages. In a typical
match, look for initial building and research in minutes 0–3, wreck expeditions and scouting around 3–8,
first contacts and specialization around 8–15, raids and fortification around 15–25, then sieges and a final
counterattack. The five-minute rule begins only on hub destruction.

| Parameter | First trial |
| --- | --- |
| Starting platform per team | 17 × 17 tiles |
| Hub-to-hub separation | 120–220 tiles |
| Nearby wrecks per team | 2–3 guaranteed |
| Directional scanner | 40 tiles, 0.5–1 second cooldown |
| Grappling gun | 12 tiles |
| Jetpack glow | 50 tiles, fades over 2 seconds |
| Hub proximity warning | 12 tiles |
| Respawn delay | 12 seconds |

Measure the time to find the enemy separately from the time to travel to known coordinates. Test throwing,
grappling, jetpack fuel, the cost of laying a bridge and the difficulty of getting back with loot before fixing
map dimensions. Watch for free scouting through spectator views, unanswerable opening rushes, bases that never
need to send out expeditions, and jetpacks making construction irrelevant.

### Population scaling

For an initial model, let `n` be the average number of active players per team, excluding spectators. Use the
same multipliers for both teams. These are examples before minimum and maximum limits.

| Players per team | Linear distances `sqrt(n / 5)` | Hub material rate `(n / 5)^0.8` |
| ---: | ---: | ---: |
| 2 | 0.63× | 0.48× |
| 5 | 1.00× | 1.00× |
| 10 | 1.41× | 1.74× |
| 20 | 2.00× | 3.03× |
| 40 | 2.83× | 5.28× |

- Scale the region's width, height and separation bounds at round start. Square-root scaling keeps area per
  player approximately constant. Keep tool ranges fixed for the first tests. Try larger premapped platform
  variants at high populations.
- Players share infrastructure but need individual gear. Test sublinear material scaling, with a supply floor
  for small teams. If the population changes during play, adjust both teams' rates gradually. Never move bases.
- Start with a fixed respawn delay and fixed or weakly scaled research income. Test a moderate increase in hub
  durability at larger populations against the assault times above. Choose lower and upper limits from playtests.

## Implementation plan

Phases 0–2 established the fork, assemblies and [Button Race](button-race.md) round lifecycle. Keep SpaceBlock
in Moshpit's server, shared and client assemblies. Follow the [upstream change policy](../../MOSHPIT.md#working-with-upstream).

| Phase | Playable milestone |
| --- | --- |
| 3 | Assign teams, place platforms, survive vacuum, respawn and resolve hub losses. Supply a small selection of premapped gear so a match can finish. |
| 4 | In progress. Team steel, hub fabrication, standard handcrafting, drag construction, jetpacks and directional scans are playable. Power networks, more movement tools and intercoms remain. |
| 5 | Introduce team research, leadership, the tree UI and advanced equipment. |
| 6 | Generate wrecks with NPCs, salvage and physical research disks. |
| 7 | Refine detection, defenses, population scaling, balance and performance under realistic load. |

### Reuse and verification

Run the focused arena, preset, lifecycle and client sandbox checks from the repository root.

```sh
dotnet test Content.IntegrationTests --filter 'FullyQualifiedName~SpaceBlock|FullyQualifiedName~Utility.SandboxTest'
```

- **Round lifecycle.** Test both orders of hub loss, a second loss just before expiry, a wipe before hub loss,
  simultaneous losses and a queued respawn interrupted by hub destruction. Run consecutive matches on one
  server. Verify cleanup of grids, timers, team assignments, votes, research and spectator permissions.
- **Vacuum.** The rule removes [RespiratorComponent](../../Content.Server/Body/Components/RespiratorComponent.cs)
  and [BarotraumaComponent](../../Content.Server/Atmos/Components/BarotraumaComponent.cs) from each new body.
  It sets the [cold damage threshold](../../Content.Server/Temperature/Systems/TemperatureSystem.Damage.cs)
  to zero kelvin. Check survival across species and preserve heat damage and world atmosphere simulation.
- **Scouting.** [Lattice](../../Resources/Prototypes/Tiles/plating.yml) has `isSpace: true`. Test it explicitly
  alongside empty space, multiple grids and scanning from open space. Calculate hits on the server. Send only
  the scan result or glow direction and intensity needed for display.
- **Travel and speech.** [JetpackSystem](../../Content.Server/Movement/Systems/JetpackSystem.cs) currently consumes
  gas periodically while enabled. Distinguish thrust from coasting when testing the signature. Reuse
  [intercom channels](../../Content.Shared/Radio/Components/IntercomComponent.cs) and the existing
  [radio system](../../Content.Server/Radio/EntitySystems/RadioSystem.cs). Test speech and reception in vacuum,
  cross-team isolation and alerts at an unoccupied outpost.
- **Research.** Prefer an independently implemented Moshpit tree UI and team progression using WizDen's
  [technology prototypes](../../Content.Shared/Research/Prototypes/TechnologyPrototype.cs),
  [unlock logic](../../Content.Server/Research/Systems/ResearchSystem.Technology.cs) and
  [point disks](../../Content.Server/Research/Disk/ResearchDiskSystem.cs). Keep the two research networks
  isolated, including automatic server selection and console replacement. Use Monolith and Goob as design
  references. Review individual licenses, attribution, dependencies and maintenance costs before any direct
  port. Their licensing varies across contributions, and Moshpit aims to retain MIT licensing for original code.
- **World generation.** The current WizDen base lacks Monolith's `Content.Server/Worldgen` framework. First try
  placing premapped wreck grids with the [existing map loader](../../Content.Server/GameTicking/Rules/LoadMapRuleSystem.cs).
  Check for overlaps and comparable routes over many seeds. Bound generation, record entity counts and server
  tick times, and profile NPCs before adding proximity-based sleeping or other optimizations.

## Open questions

1. How are leader ties, inactivity, replacement votes and fallback proposal quorums resolved?
2. What can teammates damage or dismantle beyond the protected hub? How should stolen or rebuilt intercoms,
   lathes and research equipment behave?
3. What happens when someone drifts beyond the generated region? Can players recover them? Should pressure
   differences still move players where atmosphere exists?
4. Which advanced ingredients should require salvage? How should steel income, storage, prices, fuel costs
   and research paths change after playtesting?
