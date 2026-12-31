# Long March

**Cooperative exploration playtest**

Reach the green beacon inside a sprawling building. One explorer stepping onto it wins for the
whole team. Extraction is about 1,500 tiles away in a straight line. The pinpointer in your first
pocket starts switched on. Its arrow shows the direction to the beacon without giving away the
distance. If you hit a wall, the fastest route may take you away from the arrow for a while.

Watch for lone xenos. The starting section and its eight neighbors have no spawns. Each other
25×25 section rolls once when it loads. Drones and runners each start at 5% and queens at 0.8%.
These chances rise linearly as the distance to extraction shrinks, reaching 15%, 15% and 2.4%.
Revisiting a section never rerolls it. Xenos are AI-controlled and can move into cleared areas.

### How hunters find you

A roaming drone, runner or queen picks the nearest visible explorer within 12 tiles. Glass lets it
see you. A solid wall hides you. Once you break sight it heads for the last place it saw you for up
to eight seconds. Changing direction out of sight can shake it. The hunter stops searching when it
reaches that spot or runs out of time.

Hunters can open doors, pry airlocks and break through obstacles they can damage. They compare the
walking detour with the time needed to clear a path. A damaged window can make a poor hiding place.

To try the wave behavior, use the admin spawn menu to place `MarchWaveXenoDrone` on a loaded floor
in a live Long March game. It pursues explorers beyond sight and through turns, even several sections
away. It still has to get through the building and into melee range. This prototype is separate from
the random spawns. There is no automatic wave schedule yet.

## Local playtest

Use the [local launch instructions](../../README.md#run-a-local-match) with this server command.

```sh
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/Resources/ConfigPresets/Moshpit.toml" \
  --cvar net.bindto=127.0.0.1 --cvar status.enabled=false \
  --cvar game.defaultpreset=MoshpitLongMarch --cvar game.map_pool=MoshpitLongMarchPool
```

In an existing lobby use `setgamepreset MoshpitLongMarch`. For a repeatable route add
`--cvar longmarch.seed=42` at launch or enter `cvar longmarch.seed 42` before starting the round.
Zero selects a fresh seed. The round summary shows the seed, elapsed time and number of respawns.

Use the pinpointer in hand or press **E** over its pocket to cycle through teammates and back to
extraction. A popup names each target. The arrow follows a fallen teammate’s body until they return
at dawn, then switches to their new body. If the body is destroyed, the signal disappears until
they return. Alt-click toggles power.

1. Open **Customize → Jobs → Long March → Explorer → Loadout**. Choose clothes, shoes and a bag.
   Hats and scarves are optional. Save and ready up. You can play solo.
2. Your second pocket holds a lantern. Your bag holds a crowbar and one ration. Moths get a cotton
   bagel, Reptilians get a nutribrick and everyone else gets an energy bar. Use wrapped food in hand
   to open it, then use it again to eat. Look for bottled water on medical and crew worktops or in
   maintenance closets. Normal dietary restrictions apply to anything you scavenge.
3. Check the [station map](../structures.md#reading-a-station-map) before leaving the starting room.
   Use the color key to identify rooms. If there’s no suitable wall within six steps, look on the
   floor for one shared handheld. Both types are accurate within 50 tiles of where they spawned.
   Search maintenance closets for fresh maps as you travel. A long bank of corridors can have
   several aligned side passages.
4. Dead players follow surviving teammates. Use **Ghost Warp** to switch views. Everyone waiting
   returns together next to a survivor at the next dawn, every three minutes. Late arrivals also
   start beside a survivor. The team loses immediately if nobody is left alive and out of critical
   condition. A disconnected explorer counts for up to 30 seconds. `/ghost` gives up your life.
5. Check how often you lose the route, whether you can find useful supplies and how long a journey
   takes with and without a map. Dawn is a respawn timer only. Lighting stays local to the building.

Look for industrial workshops with a power monitor. Their [cables](../structures.md#scavenging-and-power)
can run up to 24 tiles to nearby machines and airlocks. A working console at one end of a room
doesn't guarantee power at the other end.

Every lathe you find or build has its full catalogue unlocked, including recipes that normally
require research or an emag. You still need the right machine, power and materials. Look for
single units of rare materials on industrial and electronics worktops and inside workshop and
freight storage. Dressers and grey wardrobes can supply durathread.

For the [paused preview](../structures.md#long-march-preview), run `longmarch 42` in the admin
console. The [generation notes](long-march-generation.md) compare the current layouts with earlier
ones. Live matches keep visited sections running, so a longer route consumes more server memory.

## Proposed night defenses

A later version could add enemy waves. Before nightfall the team would choose where to stop and
barricade themselves. At dawn they would decide what to dismantle, carry or leave behind.

### When do we stop?

With 45 seconds of daylight left, the team passes a small maintenance room with one entrance.
It would take seconds to secure, but there's no second way out. Across the hall is a clinic with
supplies, three entrances and windows. Farther ahead, a straight corridor offers long firing lines
in both directions. Nobody knows what's around the next corner.

Choosing a position should take judgment even when the team knows the route. A hallway that saves a
minute on the march might cost more than that to fortify. A detour through furnished offices might
supply the next two nights' worth of barricades.

### Possible timings for wave survival

These are starting estimates. Try a journey of four to six nights and adjust the distance based on
how far a team can actually travel while scouting and scavenging.

| Phase | Duration | Team decisions |
| --- | ---: | --- |
| Day | 6 min | Follow the extraction bearing. Split time between moving, scouting shelter and collecting tools, ammunition, medicine and materials. |
| Dusk | 90 s | As light fades, commit to a position. Cover approaches, plan a retreat, distribute supplies and set up lighting. |
| Night | 3 min | Hold the position, repair breaches and fall back if an approach collapses. |
| Dawn | 30 s | Reinforcements stop. Deal with survivors, recover equipment and decide which defenses are worth taking apart. |

Let later waves grow more dangerous and let scavenged areas stay depleted. That puts a price on
losing a day while leaving the option to stop and recover after a bad night. Test whether this is
enough to keep the team moving without a hard deadline.

### Defending a temporary home

Start with things players can move or alter quickly. Push lockers into doorways, flip tables for
cover, weld doors shut or dismantle furniture for barricade materials. Try making construction faster
than recovering the materials. Test portable floodlights, temporary power and sentries once the basic
tradeoff works. A team backtracking through yesterday's shelter should find the barricades it left,
the supplies it missed and the holes enemies tore through the walls.

Spawn enemies beyond immediate perception and have them travel through the building. A pounding
sound in the next room should tell players something useful about where to stand. Start with crowds
that follow open routes and heavy enemies that batter obstructions. Then test runners that catch
stragglers, flankers that exploit alternate paths, ranged attackers that force movement and slow,
audible wall breachers that make a one-door closet risky.

## Biomes already emerge in Room Lab

With one set of generator settings, the team can move from enormous individual hallways into a dense
patch of short passages and dead ends. The same journey can favor rapid travel, slow exploration and
different kinds of shelter without crossing a predefined district boundary.

![Two 41 by 41 tile areas on seed 42. The left view has long parallel halls. The right has short halls and dead ends.](long-march-regions.png)

| Seed 42, same scale | Left, centered at (90, −30) | Right, centered at (−40, 50) |
| --- | ---: | ---: |
| Corridor pieces touching the view | 30 | 124 |
| Longest such piece, including the part outside the view | 325 tiles | 12 tiles |
| Small dead ends entirely inside the view | 2 | 16 |

Each view covers 41 × 41 tiles. Count the original corridor rectangles before grouping them into
joined halls. Here a small dead end is a rectangle of at most 12 floor tiles with just one walkable
tile along its outside edges. These views illustrate the contrast within one seed. They don't estimate
how common either pattern is.

### Reproduce the comparison

Use **Continuous diffusion** with **Half-Cauchy** sizes, 98% corridor chance, 10% merge chance and
80% full-width passage chance at 1:5. Disable doors and windows **between corridors**. Leave the other
settings at their defaults. Append this fragment to the standalone Room Lab file's URL and reload.

```text
#method=ContinuousDiffusion&distribution=cauchy&mergeChance=10&corridorDoors=false&corridorWindows=false&wideChance=80&hallChance=98
```

Seed 42 is the default. Pan to the coordinates above. For the illustration, the plan grew through
radius 156. Only the room and corridor colors are shown over the walls.

Diffusion makes nearby proposals resemble each other. Half-Cauchy lengths occasionally produce
extremely long runs. Existing walls constrain later proposals, and narrow leftover spaces can turn
into short corridors. Compare these effects separately before adding another source of variation.

## Testing explicit biomes

[Room Lab biomes](../structures.md#room-lab-biomes) add a slower layer of variation over continuous
diffusion. Keep the two views above as a baseline with biomes off. Try the linked settings with the
following changes and compare equal areas across several seeds.

1. Set drift, jumps and border blend to zero. Do the six presets lead to different choices of route
   even with the overlay off? Try abrupt changes alongside transitions tens of tiles wide.
2. Increase drift to let each setting wander independently. Try **Enclosed domains** for local
   surprises, such as a run of broad corridors inside the warrens. The first experiment with
   unbounded walls shifted every enabled setting across the whole map. That made different regions
   feel increasingly alike. Check whether returning to the local baseline outside each loop keeps
   the regions recognizable.
3. Compare a shuffled deck with clusters of related room themes. Can players recognize a useful detour
   from architecture and contents alone? Compare the supplies found in a short detour with those along the direct route.

Leave automated defensibility estimates until the barricade, enemy movement and breaching rules are
clearer. A count of entrances alone misses how those systems change the value of a position.

| Candidate region | What to look for in play |
| --- | --- |
| Long parallel halls | Fast progress along one axis, awkward crossings and exposed flanks. |
| Warrens | Frequent turns and small defensible pockets with poor escape routes. |
| Interconnected maze | Many alternate paths for both scouts and attackers. |
| Offices or dormitories | Repeated bays, movable furniture and doorways the team can secure quickly. |
| Warehouses or atriums | Broad open space, long sightlines and few natural chokepoints. |

Keep the spontaneous extremes visible. If an explicit biome only gives a name to a pattern the
building already produces, the more useful experiment may be changing what players can find there.

## Questions for playtesting

- Does the shared dawn bring the team back together when scouts split up?
- How far away should extraction be by walking distance, and how much route information should the team get?
- Can enemies find believable approaches around player-built obstacles without appearing inside a secured room?
- How much of a previous shelter needs to stay simulated? Live matches currently keep all visited sections
  running to preserve machines and construction. Moving enemies would also need to survive a return trip.
