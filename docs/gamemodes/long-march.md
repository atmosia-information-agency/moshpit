# Long March

**Cooperative playtest · Survive the nights and defend extraction**

Follow your pocket pinpointer to the green extraction beacon. During the day, scout ahead and pack useful
machines. At night, hold a doorway, kite xenos across an open hall or risk pushing on. At the
beacon, **press E and defend the green floor for two minutes**. One explorer holding the site
can win for the whole team. If everyone leaves the area, the countdown pauses.

[Start a local match](#local-playtest) · [Moving machines](#machine-kits) · [Defense recipes](long-march-defenses.md)

## The march

| Time in the first cycle | What happens |
| --- | --- |
| 0:00–10:00 · Day | Follow the extraction bearing, scout a campsite, find machinery and stock the workshop. Warn the team with 90 seconds and 30 seconds left. |
| 10:00–13:00 · Night 1 | A light attack at 10:00, the main attack at 11:00 and a light attack at 12:00. Hold a doorway, kite or push on. |
| 13:00 · Dawn | Stop reinforcements, return the fallen at their chosen beacon or beside a survivor and start the next ten-minute day. Repair the room before packing up or leave immediately. |

Repeat until extraction or a wipe. The warnings are part of daylight. Dawn has no cleanup timer
or kill requirement. Keep the existing 1,500-tile starting distance for the first trial. Measure
how many nights teams actually spend on the route before tuning it.

Show the phase, time to the next transition and completed nights. Spectators also need the time
until respawn, including the remaining daylight. Announce nightfall and dawn with a sound and an
on-screen message. Keep local lights and power working through both phases. Report extraction or
team loss first, followed by elapsed time, nights survived, seed and respawns.

### What players already do

In playtests, explorers used their starting crowbars, made baseball bats and picked up better
weapons along the way. They looked for “highways” on the map, long straight halls leading toward
the beacon. They followed a highway until it ended or the arrow pointed sideways, often leaving
it earlier for a large engineering or security department. One three-person team finished the
approach with guns and drills, spreading out to avoid shooting each other.

One solo explorer finished during the third day on scavenged supplies, without building a base or
using teleport beacons. Few station maps showed anything useful on that route. With a larger team,
check whether covering more ground turns up more useful charts and whether sharing supplies makes a
workshop and a return route worth the time.

The playtest group called exceptionally large rooms “giga” departments. In one engineering room
estimated at 100 × 400 tiles, players scavenged materials and dragged the room’s own crates into
walls for defense. Preserve room for [improvised defenses](long-march-generation.md#new-kinds-of-places)
when trying new layouts.

Keep **preplaced xenos** as a permanent part of exploration. Roll each section once when it first
loads. Leave survivors in the building and let cleared routes stay cleared unless another hunter
wanders in. Keep the current rise in encounter chances toward extraction and the initial nine
sections free of those rolls. Night attacks can still reach the starting room. A cleared highway
is valuable for the trip back to the workshop. Cutting a direct route saves time but also opens
a new approach for hunters.

## Mental map and radio

Open **Mental map** on the action bar. It follows you as you move. Drag to pan, scroll to zoom
and press **Follow me** to return to your position. **Overview** fits all known terrain, the
starting room, extraction and team markers on one map. Icons and labels shrink as you zoom out.

Choose **Minimap** or drag the window smaller to keep it in a corner. The title shows your
tracked destination and distance. Drag the title to move the map. Hover over the map for controls.
**Targets** lets you search and track someone or something in one click. **Key** shows the colors.
Use **Full** to edit markers or set a respawn. If you close the minimap, it remembers its size,
position and zoom when reopened during the same round.

Everyone shares the rooms, walls, windows, doors and machinery the team has seen. Floor colors
identify room types using the key below the map. Revisit a room to see what changed. New arrivals
inherit the team’s discoveries. The map does not reveal enemies or loose loot.

Open a wall map or handheld to share a 40-tile radius of the original floor plan. These patches
appear in muted colors. Right-click a tile to see the **(charted)** label or set a waypoint there.
Colors brighten when someone sees the tile firsthand. The team keeps that observation even when a
new chart overlaps it. Blank gaps are still unknown.

- The line on the map points to extraction by default. Search for a teammate, click a name or
  select a symbol and choose **Track on map** to see its direction and straight-line distance.
  Your pocket pinpointer always points to extraction. Activate it to toggle power.
  A teammate’s marker shows critical condition or their last position on death. It follows them
  again when they return.
- Right-click known ground to pick the tile underneath a person or marker. **Track on map** sets
  a private waypoint. To share the spot, pick an icon such as **Rally** or **Supplies**, optionally
  give it a name and click **Add marker**. You can remove your own markers. Each explorer can have
  twelve at once.
- Start a message with `;` to talk on **Common** anywhere in the building. For example, send
  `; Workshop is powered. Meet at Rally.` Your radio works without a headset or station power.
  Waiting ghosts can read the map and choose a respawn, but cannot edit it or listen on Common.

## Burst teleport beacons

Print two **burst teleport beacons** at an autolathe. Each costs 10 steel sheets, 5 glass sheets
and 2 gold bars. A packed beacon takes **3×3 inventory cells**. Hold it and click clear floor for
three seconds to deploy it. It needs no power. Select it on the mental map to rename it.

Click a deployed beacon, then choose another ready beacon on the map or in the list. Distance is
unlimited. Both ends light up purple for **15 seconds**. Walk onto either pad to cross. Step off
before going back. You can pull cargo through, and xenos can follow you. Both ends cool down for
**90 seconds**. Right-click an inactive beacon to fold it in two seconds. Folding preserves its
name, damage and remaining cooldown.

Select a deployed beacon on the regular map and choose **Set respawn**, even while waiting for
dawn. **Clear** switches back to the largest surviving group. If the beacon is folded,
destroyed or blocked on all four sides at dawn, you return beside a survivor instead.

## Machine kits

Right-click a supported machine and choose **Fold into kit**. Stay still for two seconds.
Finish queued jobs, switch off fuel generators and stop pulling the machine first. If you have
no free hand, pick up the kit from the floor. The named green toolbox occupies **2×2 inventory
cells**. Each kit holds one machine, including its parts, stored materials, fuel and damage.

Hold the kit and click a clear, sturdy floor tile within reach. The machine anchors in its
original orientation. Cables, puddles and spent casings can stay under it. Click the clutter or the
floor beneath it. Keep doors, gates, people and solid obstacles clear. Check power before printing.
Try taking a lathe and generator through a doorway or leaving them with a teammate at a junction.
The [equipment list](../../Resources/Prototypes/_Moshpit/long_march_machine_kit.yml) includes
fabricators, processors, portable generators, RTGs, substations and SMES units.

Look for insulated gloves in electrical crates, tool closets and electrical or welding lockers.
Other workshops and salvage stores can carry them too.

## Fold-out workshop

**Future experiment.** The current playtest moves individual machines. This proposal covers
packing a whole room, carrying it as a team and following its case on the mental map.

Start the team with **one empty, reusable case** in the starting room. Any explorer can carry it in
hand, set it down, pack a room or deploy it. A fallen carrier leaves it for someone else to pick up.
A fresh life brings no additional case. While packed, the room is inaccessible and its machines
are off. Nobody can ride inside or shelter there during an attack.

### Choose what to take

Use the empty case to select opposite corner tiles, including walls. Allow each side to span
**three to five tiles**, including rectangles such as 3×5. Show the dimensions and highlight
everything that will move. A 3×3 patch fits more sites. A 5×5 room with walls on every side has
a 3×3 interior.

For example, a team could build this 5×5 workshop around a salvaged lathe. The dots are clear
floor. The two doors let the team line up a retreat route when choosing a campsite.

```text
┌─D─┐
│L.G│   L  lathe            G  portable generator
D...│   D  door             C  supply crate
│C.B│   B  workbench
└───┘
```

Pack the floors, walls, windows, doors, barricades, furnishings, machines, cables, loose supplies
and container contents together. Keep relative positions, facing, damage, stored materials and
fuel. A breached wall stays breached. A cable crossing the selection travels only as far as the
edge. An external power supply stays behind. The preview should flag those cut connections so the
team can bring a generator or plan to tap another circuit.

For the first trial, require the operator to stand beside the selection. Highlight any people
or creatures inside it, including those in lockers. They must leave before packing. Exclude the
extraction beacon from both packing and placement. Require idle machines with empty print queues.
Show what needs to change before packing can start. Use a short interruptible action, check the
selection again on completion, and leave **plain walkable floor** across the old site. Anything
outside the patch stays put. The case holds one patch at a time.

### Find a place to unfold it

Aim the loaded case at nearby floor. Show the room at full tile scale and rotate it in quarter
turns, including its doors, mounted equipment and wiring. Highlight blocked cells and tell the
carrier why they conflict. Let the carrier reposition the preview without emptying the case.

- Fit the entire rectangle on loaded floor clear of existing walls. A packed wall or machine
  needs a free tile. Never overwrite another structure, trap an occupant or bury the beacon.
- An empty interior tile can fit over loose items or a compatible fixture, such as a table. Leave
  those objects in place. Check cable layers independently of the furniture above them.
- Show where doors open and which cables will meet the local network. Let the team judge whether
  the exits are worth defending. A dead end may be convenient until the only door gives way.
- Recheck the footprint at confirmation. If anything blocks it, leave the case loaded and the
  destination untouched. On success, restore the room, reconnect local power and return the empty
  case to the carrier. No duplicate machines, free repairs or replacement supplies.

A scout might find a vacant 3×5 strip beside a powered corridor with 90 seconds of daylight left.
A compact workshop can deploy immediately. A team carrying a 5×5 room must clear a larger site,
keep moving or face the first attack without its lathe. The shelter is portable, but its approaches,
nearby supplies and fallback routes change with every stop.

### Finding the workshop

A future workshop marker could follow the **case** while a lathe is packed, then the lathe again
when deployed. The current map lets you mark a workshop location and track whoever carries the kit.

## Night defense

The workshop can be a place to fight from or a place to come back to between attacks. Scout for
both narrow entrances and open floor before nightfall. Build low wooden or steel barricades and
gates at each stop, then pry them apart for materials when moving on. Keep the starter kit unchanged.
The [defense guide](long-march-defenses.md) covers salvage, traps, the folding sentry
and [sprite sources and licenses](long-march-defenses.md#sprite-shortlist).

### A light attack, a heavy attack, then a light attack

Make the middle of the night the hardest fight. A team that wins it quickly earns time to treat
injuries, collect dropped gear and decide whether to pack before dawn. The last attack tests that
decision. A team that spent the middle minute running still has the pack behind it.

Try this first night with **three explorers**. The clock sets the spawn times. Doors, distance
and the team’s movement decide when the xenos reach them.

| Round clock | Send | Decision for the team |
| --- | --- | --- |
| 8:30 and 9:30 | Give the 90- and 30-second warnings. | Is there time to check one more room or clear a circuit around the workshop? |
| 10:00 | One drone. | Test the approach. Can it reach the back door? Save the snare or use it? |
| 11:00 | Two drones together. | Commit to the doorway or draw them into the open. |
| 11:12 | Two more on the same approach if it is still usable. | Finish the first pair or give up ground before the groups meet. |
| 12:00 | One drone, potentially from another hall. | Cover the person packing up or stay together until dawn. |
| 13:00 | End relentless pursuit for night attackers. | Recover fallen gear or leave while the route is clear. |

Use a distant directional cry at the actual entry point when a group spawns. The clock tells
players how long they must survive. Let them listen for the approach and watch the doors to judge
how close the fight is. Never announce a clear while hunters could still be making their way in.

### Scaling the attacks

Count surviving explorers once at nightfall. **Team size and nights survived** set the schedule.
Keep it independent of distance to the beacon, weapons, kill speed and travel direction. Preplaced
xenos already make the last stretch more dangerous. Keep their rolls separate from night attacks.

Start with **2, 3, 5 and 8 scheduled xenos per explorer** on nights one through four. Hold at
eight after that. Each extra explorer adds the full per-person count. By night four the team has
had 40 minutes of daylight to find firearms, stock ammunition and build defenses. Test that
assumption with real runs, especially after deaths that left equipment behind.

| Explorers at nightfall | Night 1 | Night 2 | Night 3 | Night 4 onward |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 2 | 3 | 5 | 8 |
| 2 | 4 | 6 | 10 | 16 |
| 3 | 6 | 9 | 15 | 24 |
| 4 | 8 | 12 | 20 | 32 |
| 6 | 12 | 18 | 30 | 48 |

### Splitting the night’s total

Aim for about two thirds of the xenos in the middle minute. For each light attack, take one sixth
of the night’s total, rounded to the nearest whole xeno with halves rounded up. Send the remainder
in the main attack. For the first two solo nights, send one opener and put everything else in the
middle. Leave the last minute free of new spawns. This keeps the solo total proportional and lets
the first runner arrive with a drone on night two.

For **three explorers**, try the following schedule. Times are relative to nightfall.

| Night | Opening at 0:00 | Main attack starting at 1:00 | Closing at 2:00 | Total |
| --- | ---: | --- | ---: | ---: |
| 1 | 1 | 2 + 2 | 1 | 6 |
| 2 | 2 | 3 + 2 | 2 | 9 |
| 3 | 3 | 3 + 3 + 3 | 3 | 15 |
| 4 onward | 4 | 4 + 4 + 4 + 4 | 4 | 24 |

Space the main groups twelve seconds apart. Try two groups on nights one and two, three on night
three and four thereafter. Use fewer groups if needed to keep at least two xenos in the first
one. Divide as evenly as possible, giving earlier groups the extra xenos. A solo explorer’s main
attacks are 1, then 2 together, then 2 + 1, then 2 + 2 + 1 + 1. On night four the last group
spawns at 1:36. Watch whether delayed arrivals merge with the closing attack or leave enough
time to reload and regroup.

Schedule only drones on night one. From night two, **replace one drone in the first group of the
main attack with a runner**. A trio on night two gets a runner and two drones together, then two
more drones. Spawn the runner alongside the drones and let it pull ahead naturally. Leave queens
as local encounters for the first trial.

To limit pileups on blocked routes, cap living night hunters at the size of that night’s main
attack. Count both fighting and approaching hunters from this night. Leave local roamers out of
that limit. If three of four slots are occupied when the last pair is due, send one. If all four
are occupied, skip that group. When only one slot is free for a mixed group, send a drone so the
runner always has company. Never save missing attackers for a later burst. Clearing a group early
leaves the remaining time free.

### Kiting in an open hall

Set up the workshop **at the edge of an atrium or warehouse**. Face a door toward the fight so
someone can duck in for medicine. Walk the intended circuit before dark, clear local xenos and
check where the side corridors come out. Leave the middle open so a player can cut across if the
next group blocks the way around. A highway leading out makes a good escape route.

With three explorers, have one lead a drone past the other two. They step in from the side for
one hit each and move away. Hunters check for a closer target every quarter second. Whoever the
drone turns toward takes the lead on the next pass. Once the team has guns, keep the same spacing
and shoot across a clear stretch of floor after the teammate passes. Avoid firing down the line
of the chase.

A solo explorer can try to run out the clock against drones on clear ground. Getting close enough for a
crowbar hit also puts them in claw range. A snare on the inside of a turn gives them a chance to
swing while the drone takes the shorter path. Every xeno left alive makes the next pass harder,
and dawn leaves those xenos nearby. Keep the workshop accessible for resupply without requiring
anyone to stay inside or defend its walls.

### Catching runners ahead of the pack

For the first mixed attack, send **one runner and the drones together down the same approach**.
Let their speeds separate them naturally. Over 24 unobstructed tiles to a stationary defense, a
runner covers the distance in about four seconds and a drone in six. A long approach buys time
to focus on the runner. A door they all pile up behind can erase that advantage.

A healthy runner sprints at 6 tiles per second, ahead of the default explorer sprint of 4.5 and
the drone’s 4. **At 25 damage the runner slows to 3** and at 50 it dies. On paper two wielded
bat hits deal 30 blunt damage. Three crowbar hits deal 24, just short of the slowdown. Try
saving a snare for the lead runner so even a team with basic tools can land the next hit.

At a doorway, finish the runner before the drones reach the table. In the open, meet it together
near the mouth of the hall, then spread out as soon as it dies or slows enough to outrun. If
the team has to leave a wounded runner behind, watch for it on the next circuit. Test how often
players can pull this off before adding runners from a second direction.

### Holding a doorway before the team has guns

The first night should be survivable with crowbars, scavenged furniture and a way out. A closed
low gate keeps the firing lane open. Explorers can lower it to let a teammate through. Xenos must
break it, go around or slip through while it is open. Try these roles with three explorers.

| Position | Job | When the line breaks |
| --- | --- | --- |
| At the table | Thrust a wielded spear over the low obstacle while a drone claws at it. | Step back down the clear lane. |
| Beside the doorway | Use a bat or crowbar on a slowed attacker that gets through. | Cover the retreat without swinging through the spear user. |
| At the second approach | Watch the side door, listen for a breach and tend to injuries between attacks. | Call the fallback and cover the second position. |

A bat takes five planks and a slicing tool. A solid barricade takes four
planks and blocks attacks through it. Ten planks can buy two barricades or a bat and one barricade.
A spear takes two rods, three lengths of low-voltage cable and a glass shard. Wield it in both
hands for 2.25 tiles of reach on light and heavy attacks. Only a light thrust crosses a low
barricade, and only one section per thrust. Walls, glass and full barricades still block it.
See [three defenders on night three](long-march-defenses.md#three-defenders-on-night-three)
for the effect of lining up behind two rows.

Aim for enough time
for one prepared spear user to stop a single drone. Two attacking together should threaten the
line. Test ordinary tables first, especially whether drones can damage them and will choose to.

Set [snares or sharp debris](long-march-defenses.md#traps-that-also-work-in-open-rooms) where
hunters will cross them. Keep them out of the retreat lane. Both can catch explorers too.

A useful first setup is a table at the front entrance, a solid barricade across a side entrance
and a snare between the table and a second fighting position. If the team has no spear, leave a
clear path past the snare and fight from the sides as the lead drone slows. Hunters already weigh
breaching against walking around. Listen for claws on the side entrance instead of assuming every
xeno will take the bait. A solo explorer should be able to give up the room and survive by moving.

### Choosing an approach

Direct each attack toward the **largest group of surviving explorers**. A scout left behind in
a distant clinic can keep the run alive. If the defenders fall, the scout becomes the main target.
The wave follows the people even if they abandon the workshop.

1. At each attack, count surviving teammates within 12 tiles of each survivor. Pick the explorer
   with the most nearby teammates. Keep the previous choice if tied, otherwise use the round seed.
   A chain of widely spaced scouts should not link two distant groups. Reuse the main attack’s
   approach for successive groups while it remains valid for the team’s current position.
2. Look for connected halls on loaded floor. As a starting point, try paths of 24–40 tiles to the
   chosen explorer. On clear ground that gives a stationary team about six to ten seconds before
   drones reach them. Check for a usable route through the actual doors, barricades and breaches.
   Prefer an unused approach for the next attack when there is a choice.
3. **Ignore which way players are moving.** On a highway a pack might start ahead, behind or in a
   side passage. If the team outruns it, let them keep the distance. Never move a spawned pack to
   catch up. Use the same selection rules for a stationary team at that junction.
4. Check the entry again just before each group appears. Require free floor outside the shelter,
   out of every explorer’s view and at least 12 tiles from each explorer. Bring attackers into an
   atrium through its connecting halls. Never spawn them on the open circuit. If an approach fails,
   try another. Give each dispatch up to five seconds to find a fair entry, then skip it. Discard
   pending night spawns when extraction takes over or dawn arrives.

Once spawned, each relentless hunter pursues the nearest reachable explorer. A scout can intercept
an attack. At dawn, keep surviving enemies and all damage. Switch night hunters to ordinary sight
and memory, dropping any knowledge gained solely through relentless tracking. A hunter in the room
can still see and attack the team. A hunter several halls away loses the trail.

### Death, dawn and a last stand

Keep the current survivor check during both day and night. A team wipe ends the round immediately.
Resolve deaths and check for a wipe before awarding the last bit of beacon charge. Grant dawn
respawns only if the round is still running. A critical explorer can be rescued but cannot charge
the beacon or carry the team through dawn alone. Keep the current 30-second disconnect grace period.
Late arrivals can join a surviving team but cannot reverse a wipe.

Dead players spectate survivors until dawn. Return them beside their chosen deployed beacon or,
by default, beside a connected survivor in the largest remaining group. Leave equipment on the
old bodies for recovery.

Suppose four defenders hold the workshop and a fifth player is still out looking for food. The
first two attacks hit the workshop. At 11:50 the last defender falls. The 12:00 reinforcements now
approach the scout. If the scout survives until 13:00, all four teammates using the default return near the scout.
The team can double back for the kits or head straight for extraction with what the scout has.

## Charging the extraction beacon

Let the first explorer scout the site before calling in extra attackers. Stepping on the beacon does
nothing by itself. Show the area that counts for charging and give the beacon an explicit
**E** interaction. Tell the whole team when someone starts it. No special part, power
hookup or workshop is required.

Extraction takes **two minutes of defended time**. Count time while at least one
connected explorer is alive, out of critical condition and within five walkable tiles of the
beacon. Highlight the eligible floor so players can see whether a closed wall or barricade cuts
them off. A handoff between defenders keeps the charge moving. Extra defenders can cover separate
lanes, drill a fallback route or fetch supplies without standing on the same tile. In an open
room, take turns crossing the marked area while a teammate draws the pack wide. A solo player can
take a wider turn at the cost of a few seconds of charge time.

| Charge time | Scheduled attack |
| --- | --- |
| Start and 20 seconds | Send one drone per explorer at each threshold. |
| 40 and 60 seconds | Send 1.5 hunters per explorer each time, rounded up, including one runner per wave. |
| 80 and 100 seconds | Send two hunters per explorer each time, split into two groups. |
| 120 seconds | Extract the whole team immediately if a defender is still holding the site. No cleanup required. |

This schedules ten hunters for a solo defense. Blocked entry points can reduce actual arrivals.
Use the same arrival sizes for a given team size even if it reached extraction on the first day.
The fight should reward preparation even on a fast route. Send attackers toward the beacon area
regardless of where the largest group is. Use the same approach and visibility checks as at night.

If nobody qualifies, **pause charge and new extraction spawns**. Show the saved progress and tell
the team to return. Existing xenos keep fighting. Resume automatically when a defender returns.
Trigger each attack once per charge threshold so stepping in and out cannot reroll an attack or
skip it. A team wipe still ends the round.

Keep the day clock and dawn respawns running. While charging, use the extraction schedule in place
of scheduled night arrivals. If the team withdraws, ordinary night arrivals resume at the next
scheduled time. Never send a backlog. Dawn leaves active extraction attackers in pursuit. A team
can time its stand around a respawn, but dawn cannot finish the fight for them.

## Current extraction playtest

Extraction is about 1,500 tiles away in a straight line. If you hit a wall, the fastest route
may take you away from the arrow for a while. Check the mental map for a way around.

Watch for lone xenos. The starting section and its eight neighbors have no preplaced xenos. Each other
25×25 section rolls once when it loads. The odds rise with the section center’s distance from
spawn, reaching 5% each for a drone or runner and 0.8% for a queen at 300 tiles. Beyond this,
getting closer to extraction raises the odds to 15%, 15% and 2.4% at the beacon. A detour beyond
the first 300 tiles always carries at least the base risk.

| Tiles straight toward extraction | 0 | 50 | 150 | 300 | 900 | 1,500 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Chance of any local xeno per section | 0% | 1.8% | 5.4% | 10.8% | 21.6% | 32.4% |

Revisiting a section never rerolls it. Xenos can move into cleared areas.

### How hunters find you

A roaming drone, runner or queen picks the nearest visible explorer within 12 tiles. Glass lets it
see you. A solid wall hides you. Once you break sight it heads for the last place it saw you for up
to eight seconds. Changing direction out of sight can shake it. The hunter stops searching when it
reaches that spot or runs out of time.

Hunters can open doors, pry airlocks and break through obstacles they can damage. They compare the
walking detour with the time needed to clear a path. A damaged window can make a poor hiding place.

Hunters can attack you in a rolling office chair. They can open an occupied body bag when they
reach it. Move closer than a teammate to draw the next swing if the hunter can reach you.

A closed locker hides you from roaming hunters. A hunter that saw you enter can still investigate
your last position. Night and extraction packs track you through turns and inside containers,
even several sections away. They claw through the locker before they can hit you. Sealed lockers
trap a limited supply of the air at the entrance. Break contact at dawn to shake the night attackers.
Extraction packs keep pursuing you.

Hunters prefer to share the work on a tough breach. As one approach gets crowded, a side passage
or another weak spot becomes more attractive. Keep watch on both ends of a defensive line. Even
reinforced walls can fall to sustained claw attacks.

## Local playtest

Use the [local launch instructions](../../README.md#run-a-local-match) with this server command.

```sh
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/Resources/ConfigPresets/Moshpit.toml" \
  --cvar net.bindto=127.0.0.1 --cvar status.enabled=false \
  --cvar game.defaultpreset=MoshpitLongMarch --cvar game.map_pool=MoshpitLongMarchPool
```

This selects Long March as the default. Players can still vote for either mode. In an existing lobby,
use `setgamepreset MoshpitLongMarch` during the vote to cancel it and select Long March.
For a repeatable route add
`--cvar longmarch.seed=42` at launch or enter `cvar longmarch.seed 42` before starting the round.
Zero selects a fresh seed. The round summary shows the seed, elapsed time and number of respawns.

The [mixed floor plan](../structures.md#long-march-and-mixed-generators) can take you from a long
corridor into a courtyard or a street around several buildings. Worktops can hold utility gear or
weapons alongside ordinary supplies. For a quick look, seed 20 starts between the bridge and
hydroponics. Seed 7 starts in the research director’s quarters. See [more examples](../structures.md#long-march-preview).

1. In [**Customize → Jobs**](moshpit-jobs.png), look for the compass beside **Explorer** and open **Loadout**.
   Choose from Passenger outfits and uniform printer clothing, including the plain winter coat.
   Expand the arrows for color variants. You can bring one assistive item and up to three trinkets.
   Vox wear a tank harness in the outerwear slot. Save and ready up. You can play solo.
2. Your second pocket holds a lantern. Your bag holds a crowbar, five gauze and one ration.
   Check [supply closets and medical storage](../structures.md#scavenging-and-power) for more first aid.
   Moths get a cotton bagel, Reptilians get a nutribrick and everyone else gets an energy bar.
   Use wrapped food in hand to open it, then use it again to eat. Look for bottled water on
   medical and crew worktops or in maintenance closets. Normal dietary restrictions apply to anything you scavenge.
3. Check the [station map](../structures.md#reading-a-station-map) before leaving the starting room.
   Use the color key to identify rooms. If there’s no suitable wall within six steps, look on the
   floor for one shared handheld. The first map covers spawn. Other surveys can be centered up to
   150 tiles from the map's original location. Search maintenance closets for fresh maps and zoom
   out on the mental map to spot long corridors and promising rooms.
4. Dead players follow surviving teammates. Use **Ghost Warp** to switch views. Every thirteen minutes,
   dawn returns you beside your chosen beacon or a surviving teammate. Late arrivals also
   start beside a survivor. The team loses immediately if nobody is left alive and out of critical
   condition. A disconnected explorer counts for up to 30 seconds. `/ghost` gives up your life.
5. Watch for the 90- and 30-second warnings. Build [defenses](long-march-defenses.md) from
   **Construction → Structures** or leave a clear escape route. Lighting stays local to the building.
6. At the beacon, prepare before pressing **E**. Rotate defenders through the green tiles. Watch
   how closing a gate changes the marked floor. Check whether the last push reaches you in time.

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
| Long parallel halls | Long firing lines, awkward crossings and exposed flanks. |
| Warrens | Frequent turns and small defensible pockets with poor escape routes. |
| Interconnected maze | Many alternate paths for both scouts and attackers. |
| Offices or dormitories | Repeated bays, movable furniture and doorways the team can secure quickly. |
| Warehouses or atriums | Broad open space, long sightlines and few natural chokepoints. |

Keep the spontaneous extremes visible. If an explicit biome only gives a name to a pattern the
building already produces, the more useful experiment may be changing what players can find there.

## Questions for a split expedition

- Read a station map and send a scout toward a distant room. Can the team tell which passages
  the scout has seen and which they know only from the floor plan?
- Have a late arrival find a named workshop, then move it. Can the group update its markers and
  regroup by radio without mistaking an old location for the new base?
- Open a link with hunters in pursuit. Can defenders see which end is receiving traffic and react
  before the first xeno crosses? What happens if a chosen beacon is folded just before dawn?

## Questions for the mobile base playtest

Try moving a single lathe and power supply first. Save the following four room and tracking
comparisons for the proposed case. The combat checks below work with the current kits.

- Compare a 3×3 patch, a 3×5 workshop and a full 5×5 room on the same route. How long does it take
  to find a site, unfold the room and print something? Can a solo player do it after the warning?
- Rotate a wired workshop, bring it across a section boundary and pack it again. Are the machines,
  damage, fuel and supplies intact? Can a player interrupt deployment without losing cargo?
- Can a scout follow a marked lathe through packing, a carrier's death and redeployment, then
  switch back to extraction? How often does a team abandon the case to reach the beacon?
- Does carrying a room make progress more rewarding? Try rushing the beacon, holding a single
  powered workshop and relocating each morning. Check whether packing walls to tunnel through the
  building is more effective than looking for a route.
- Try a solo run, an even split and a lone scout away from the main group. Can players tell where
  attacks are coming from? Does hiding a spare survivor become more effective than defending together?
- Play the same three-person night at a doorway, in an atrium and while traveling a highway.
  Record actual contact times, peak simultaneous attackers, skipped groups and time free after
  the middle fight. Does the closing drone interrupt packing or just leave everyone waiting?
- Record what a team actually carries into night four, including how many explorers have guns,
  ammunition remaining and which defenses they built. Compare three and six explorers. Count
  scheduled xenos, actual spawns and simultaneous contacts separately before adjusting the totals.
- Repeat the highway run traveling the opposite way from the same junction. With the same seed,
  positions and previous approach, the next entry should be independent of travel direction.
- Run the first night with crowbars alone, then with bats and snares, then with a spear and a
  table. Count hits taken, seconds to breach and how often the team has to fall back. Try solo too.
- Fight the same mixed group at a doorway and in an open hall. Time the gap between the runner
  and the first drone. Can the team kill or slow the runner before the drone arrives? Try a short
  approach and a long highway. Can a solo player still reach the workshop after kiting until dawn?
- Bring the three-person drill team to the beacon. Can they cover separate lanes without friendly
  fire? Do the holes they drilled on the way in give the last group a shortcut?
- Retreat just before a charge threshold, swap defenders and return after dawn. Does each attack
  happen once? Test a wipe on the final tick and a scout arriving without the workshop.
- A death just after dawn can mean nearly thirteen minutes of spectating. How often does that happen,
  and do players stay for the next day?
- During a long run, track loaded sections, living hunters, time to first contact and server tick
  time. Can a team keep exploring without overwhelming pathfinding or losing an old base?
