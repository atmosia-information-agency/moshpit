# SpaceBlock

Two teams start on small platforms in open space. Every player has a pinpointer to the enemy hub.
Build up your base and bring home salvage to equip a raiding party. **Destroy the enemy hub to stop their respawns, then
eliminate the survivors or protect your own hub for two minutes.**

SpaceBlock is the default [Moshpit](../../README.md) playtest. The current build covers a full match with
scouting, salvage, construction and manufacturing. The [local playtest](#local-playtest) describes what you
can play now. Later sections also cover planned features. **Playtest values** are starting points for balance and
**candidates** are options to try.

- [Match flow and victory](#match-flow-and-victory) · [Map and travel](#the-map) · [Scouting and communications](#scouting-and-communications)
- [Hub and economy](#the-hub-and-the-economy) · [Research](#research) · [Wreck expeditions](#wreck-expeditions)
- [Playtest values](#playtest-values) · [Implementation plan](#implementation-plan) · [Open questions](#open-questions)

## Local playtest

[Start a local match](../../README.md#run-a-local-match) or [host for launcher users](../playtesting.md).
In the lobby, open **Customize → Jobs** and set the Red and Blue team priorities for your character.
Use **Never**, **Low**, **Medium** or **High**. Setting one team to High drops the other from High to Medium.
Choose **Stay in lobby** to exclude teams marked Never. You can change priorities and retry if no seat
is available. **Join either team** lets the server fill the smaller side even if you marked it Never.
Click **Save** and ready up. Two players can start
a **1v1**. One player can explore the arena alone. The HUD shows your team, objective,
damage to your hub and any active countdown. A red or blue dot above each living player shows their
team, including your own. The dot stays visible in critical condition and disappears on death.

1. The illustrated guide opens on your first SpaceBlock spawn on this installation. To reopen it, choose
   **SpaceBlock** in the Guidebook (default **Numpad 0**). Open **Field guide** for details.
   Each life starts with both hands free. The pinpointer in your first pocket tracks the enemy hub.
   Use `:h` in chat to [talk to your team](#team-radio) or `;` to reach both teams.
2. Take the advanced scanner from your second pocket. Outside combat mode, **hold left click**.
   Each pulse shows arcs for grids within **90 m**, skipping your own grid and its bridges. Aim at an arc
   to identify the first surface and its distance. Brighter arcs are closer.
3. Buy rods at the hub and [bridge](#building-a-bridge) to a wreck you spotted.
   **Edge guard** starts on. Walk or sprint across a gap when your path reaches a tile within **12 m**.
   Toggle the green shield off to risk a longer jump. The game remembers your choice until the end of the
   round. Drifting causes no damage, but a missed jump can leave you stranded. Use `/ghost` or `/suicide`
   to give up your life and leave your gear behind. In critical condition, **Succumb** does the same.
   You respawn while your hub stands. Once it falls, death eliminates you.
4. Check the floor for free gear or buy a **loaded Mk 58 pistol for 15 points** at the hub. Print spare
   magazines at the weapons lathe. Salvage gold from a drydock to print a grappling gun or grenades.
   Wield a sledgehammer to break a hub. After the first hub falls, defend yours or hunt down the survivors.
   If you lost yours, destroy theirs before the timer expires.

### Character loadout

Open **Loadout** beside each SpaceBlock team in **Customize → Jobs**. Pick a shade, a uniform and
shoes. Optional outerwear includes a winter coat, hoodie, trench coat and bomber jacket. Add a matching
winter hood under Headwear or keep the hard hat for its working lamp. You can wear a welding mask,
a gas mask or a replica oxygen tank. The tank takes up the backpack slot. Breathing equipment and
welding masks are optional.

Close the window and click **Save**. The **R** and **B** icons show the saved team shades. Each life uses the
outfit for your assigned team. The free clothing does not count toward the sudden-death tiebreaker.

### Team paint

Print a free **team paint sprayer** at the tool lathe or a player-built autolathe during SpaceBlock.
Hold it in your active hand and click gear, a crate, a locker or a lathe within reach. You can also
click an accessible inventory slot. Right-click the sprayer and open **Team paint** to choose a shade
or **Remove paint**. Removing paint restores the original colors, including a previous owner's issued
shade. The sprayer uses its current holder's team and never needs a refill. The hub and deck markings
come in team colors at round start.

### Starting conditions

The [round rule](../../Resources/Prototypes/_Moshpit/SpaceBlock/preset.yml) counts everyone connected at
round start, including players who have not readied up. Late joins do not change the layout or starting
equipment. Each [platform](../../Resources/Maps/_Moshpit/spaceblock.yml) is 17 × 17.
Distances below are measured at round start. Each starting pistol comes with a spare magazine.
Direct attacks on your own hub are blocked. Reinforced walls surround the workshop. Walk into any of the four
team airlocks to reach the one-tile walkway around the outside. The doors work without grid power and
recognize teammates after respawns. Watch for raiders slipping through behind you.

Airlocks you build also work without grid power. The player who finishes the door sets access for their
team, even with salvaged electronics. This includes glass and docking airlocks. RCD airlocks use the
operator's team. Raiders can still bypass or dismantle them.

| Connected players | Hub separation | Hub health | Sledgehammers per team | Pistols per team |
| ---: | ---: | ---: | ---: | ---: |
| 1–2 | 116–140 m | 1,200 | 2 | 1 |
| 3–4 | 144–176 m | 1,800 | 4 | 2 |
| 5+ | 184–212 m | 2,400 | 7 | 4 |

### Uneven teams

The smaller team earns points and respawns faster. The game counts connected team members, including anyone
waiting for a respawn. Spectators do not count. The rate increases by half the relative difference in team size,
up to 50%. Both timers keep their progress as players join, disconnect or return.

| Match | Smaller team respawn | Smaller team point interval |
| --- | ---: | ---: |
| Equal teams | 12 s | 3 s |
| 4v3 | 10.3 s | 2.57 s |
| 3v2 | 9.6 s | 2.4 s |
| At least 2 to 1 | 8 s | 2 s |

### Team shop

Each hub starts with **60 shared points**, normally gains one point every three seconds and holds up to **120**.
A gold **SHOP** arrow marks your hub for 30 seconds from your first spawn, then fades over two seconds.
Click the hub empty-handed to order even after the arrow disappears. Stacks top up matching
items in your hands and worn storage first. Leftovers go to a free hand, then a backpack, then your feet.
Single pieces of equipment go into a free hand or land at your feet.
Once the hub is gone, the team loses production and its remaining stock. Physical supplies stay in play.

| Product | Points |
| --- | ---: |
| 40 metal rods | 10 |
| 10 steel, glass or plastic sheets | 10 |
| 10 cloth or wood planks | 5 |
| Filled utility belt | 8 |
| Sledgehammer | 8 |
| Loaded Mk 58 pistol | 15 |
| Filled advanced first aid kit | 40 |
| Telecrystal | 15 |
| Empty Syndicate uplink | 10 |

Print gauze and bruise packs at the medical techfab.

Spend 30 points on three orders to carry 120 rods. Use telecrystals on the uplink, then activate it to shop.

Use a stack of **refined diamonds** on your own hub for **30 points each**. Only whole diamonds that fit
under the cap are consumed. Raw ore and other products earn no points.

### Wiring the base

Each hub supplies up to **50 kW of LV power** without fuel. Print LV cable at the tool lathe. Start on a tile
immediately north, south, east or west of the hub and run a continuous line to your machines. No APC is needed.
Destroying the hub cuts its power output.

You can lay LV, MV and HV cable through finished floors. Wiring stays exposed on the permanent starting deck.
On removable floors, use a T-ray scanner to trace the wiring and lift the tiles to cut it.

### Quickbuild

**Tap G** to open the full catalogue or close either construction view. **Hold G** to bring the recent builds wheel to your cursor.
It stays open when you release G. You can also click **Recent builds wheel** above the recipes.
Drag the center grip to move it. Tap G or click the close button to dismiss it.
The client remembers up to 12 recent builds and their pins across Moshpit servers and characters.
Right-click anywhere in a wedge to pin or unpin it.
Hover to see fixed material costs. Click a structure to start placing it,
or click an item to craft once. For example, one sheet of steel makes two rods by hand.

Quickbuild starts enabled in all modes. Choose a recipe and place its outline. Shift-click a start point and
click an endpoint for a line, or use Ctrl-click to start a rectangle on supported recipes. Right-click ends
placement. The server works on one project at a time. Stay in reach and stand still during timed steps.
The queue appears for timed work, waits, part choices and multiple jobs. Use **Cancel** to stop it.
Turn Quickbuild off to plan ghosts and work by hand.

Quickbuild looks in your hands, pockets and accessible carried storage, then on the floor within 2 m.
Keep one hand free for tools. Quickbuild puts borrowed tools back after each step. Items inside bags
on the ground stay there.
If the recipe uses a container, empty it first. For example, Quickbuild can use an empty combat medkit
in your hand or backpack to make a medibot. Keep it empty until assembly finishes.

You still need the right tools, fuel, boards and parts. Select a part when prompted. Even a single circuit
board needs confirmation. Identical machine boards share one entry. Rename a board to keep it separate.
Closing the picker leaves the board where it was. Once the first stage is
built, the recipe appears in the recent builds wheel even if you run out of supplies later. After resupplying,
right-click the unfinished project and choose **Resume construction**. **Alt-click** also resumes an
interrupted Quickbuild project if it has no other Alt-click action. Choose **Auto-deconstruct** to take it
apart. Some steps such as heating require manual interaction. Examine the project for details.

To build a mech, set down the harness and lay out the parts within reach. Right-click the harness and
choose **Resume construction**. This also works on a cyborg endoskeleton. Quickbuild fits missing parts
in any order and continues from any work you already did by hand.

Quickbuild lights a fueled welder when needed and turns it off again after the step, including interruptions.
A welder you lit yourself stays on. Automatic dismantling leaves recovered sheets at the worksite so the
wrench and screwdriver can use the same free hand. SpaceBlock players can weld without a mask. Other modes
retain normal welding eye damage.

### Printing equipment

Each platform starts with an empty **material silo** in the middle of the north row. Load it with a stack
or feed a linked lathe directly. All eight [starting machines](../../Resources/Prototypes/_Moshpit/SpaceBlock/lathes.yml)
share the deposited materials. Each machine sees the materials its recipes use. The team shop balance
stays separate. The silo and all eight starting machines work without external power. They are fixed to the
platform and immune to damage and dismantling. Machines built during the round follow normal rules.

Click a machine with an empty hand to browse its full stock catalogue, including research and emag packs.
Advanced ingredients come from wrecks. You can run out of a material even while a recipe stays visible.

- The north row runs from the tool lathe and protolathe on the left through the outfitter and medical techfab
  to the circuit imprinter and weapons lathe on the right. The exosuit fabricator and tile cutter are south.
- The outfitter makes a backpack or satchel from four cloth and a duffel from six.
- The weapons lathe makes sledgehammers for eight steel sheets, Mk 58 pistols for fifteen, magazines, throwable
  shrapnel grenades and launcher rounds. Search for `pistol` to find the gun and its magazines.
  The tool lathe makes cable and a grappling gun. The gun costs five steel, four glass and one gold.
- The tool lathe and player-built autolathes print a directional scanner for two steel and one glass.
  Add one gold and one silver for the [advanced scanner](#directional-scanner). Clinics and solar wrecks carry both.
- The circuit imprinter makes computer and machine boards. Player-built equipment needs its usual parts and power.
  Print a **recycler machine board** for one steel sheet and five glass sheets. Install it in a wired machine
  frame with four modular machine parts and one more glass sheet. Finish with a screwdriver, supply LV power
  and use a multitool to link a two-way lever to the recycler.

In SpaceBlock, China Lake and compatible grenade rounds deal significantly reduced impact, blast,
shrapnel and stamina damage. The blast radius and utility effects stay the same. Hand grenades and
rockets retain their normal damage.

### Building a bridge

Hold metal rods outside combat mode. Click next to the platform to place one lattice tile, or **hold the mouse
button and walk toward the cursor** to keep extending the bridge. Aim several tiles ahead to build straight.
Drag nearby to fill individual cells. A stack holds 120 rods. Each new lattice tile consumes one rod.
Use wirecutters on exposed lattice to cut a path and recover the rod.

All Moshpit modes support dragging with floor materials. Each drag tries each tile **once**, including
the first tile. Drag steel or wood tiles over lattice to add plating. Release and drag again to finish
the floor or retry failed placements. Normal placement rules still apply, including reach, obstruction
and the list of compatible surfaces.

## Match flow and victory

One server hosts one match. Use the SS14 lobby, team assignment, a short preparation period, live play, a
results screen and round cleanup. Keep the match state on the server. Show both teams the current objective,
hub losses and any active countdown.

| Situation | Result |
| --- | --- |
| Both hubs intact | Both teams can respawn indefinitely. A temporary team wipe does not end the round. |
| First hub destroyed | Stop that team's respawns immediately. Start a single two-minute countdown. |
| Team without a hub loses its last fighter | The team with the surviving hub wins immediately, including if the wipe preceded the hub loss. |
| Two minutes elapse with one hub still intact | The team with that hub wins, even if enemy survivors are hiding. |
| Second hub destroyed during the countdown | Replace the countdown with five minutes of sudden death. Neither team can respawn. |
| Both hubs destroyed together | Start the five-minute sudden death timer immediately. |
| Sudden death | The last team with a player able to fight wins. Simultaneous elimination is a draw. |
| Sudden death expires | The team with more survivors wins. If tied, compare the total appraised value of each team's survivors and their gear. A coin toss breaks an exact tie. |

Hub destruction is permanent. A team that loses its hub can still force sudden death by finishing a counterattack.
For example, if Red loses its hub at 18:00 and destroys Blue's at 19:50, sudden death runs until 24:50
unless a team is eliminated first. The server checks both hubs and both teams before awarding a result.
A second hub lost on the expiry tick forces sudden death. An empty team loses as soon as its hub falls.

**Candidate for stalled rounds.** After a grace period in sudden death, periodically reveal approximate survivor
locations.

### Players, death and spectating

- At round start, balance teams within one player, honoring exclusive choices first and drawing lots
  for tied priorities. Late joiners fill the smaller roster. When teams are
  equal, use the character's preference or pick randomly if they have none. The first hub loss closes both
  teams to new players. Reconnecting players keep their team and current body or ghost.
- Death or body destruction ends a life. A critical player can still be rescued, but cannot keep a team
  in the match alone after its hub falls. An otherwise healthy player who disconnects counts for another
  30 seconds. These same rules determine who counts at timeout. For a tie, add up the appraisal gun values
  of those survivors, including worn gear and carried items, to the nearest cent per person.
- While the hub lives, respawn players after [up to 12 seconds](#uneven-teams) at one of eight points near it. Losing a hub cancels
  pending respawns. Players can take damage immediately on every spawn.
- Respawn with basic clothing, team identification and minimal tools. Leave equipment on the body for recovery
  or theft. Teams manufacture replacement weapons. Cheap defensive weapons are available from the outset.
- While dead, use Ghost Warp to choose a living teammate to follow. You keep that view until you choose
  another teammate or the target stops counting as a survivor. If nobody qualifies, you watch your own hub
  until someone recovers or respawns. You cannot fly away or warp elsewhere, even after losing your hub.
  You hear nearby speech, Common and your team's radio channel.
- Dedicated spectators start near a player and can fly anywhere, warp to players and follow either team.
  Move to stop following. Spectators sit out the match and do not count toward team balance.
- The admin `respawn` command removes the player from the roster and cancels any pending respawn.
  Joining again uses the normal team balancer while teams are open. Once a hub falls, new arrivals can only spectate.

## The map

The platforms start at random positions within the [hub separation range](#starting-conditions) for the
player count. In about **85% of rounds**, you can bridge straight east–west or north–south from one
platform to the other via the midpoint armory. Each hub sits at most two tiles off that line. In the
other **15%**, the enemy can start at any bearing.

Both teams have equivalent layouts, starting materials, lathes and spawn access. The starting platforms
are fixed by default. Their original floor tiles are indestructible. The starting production line is protected. The hub,
sentry, perimeter walls, doors and player-built extensions can all be destroyed independently.

You can see past walls on lit decks. Walls still block shots and enemy guards still need line of sight.
Run `cvar moshpit.disable_fov false` in the server console to restore the usual visibility mask immediately.
Set it back to `true` to enable the override in modes running `MoshpitDisableFov`.

On both starting grids, loose spent cartridges disappear after about a minute. Picking one up resets its
countdown. Blood evaporates at one unit per second per puddle, including species-specific blood. Other
liquids in the same spill remain subject to normal chemistry.

The circular arena stays centered on the **original midpoint** even if both bases move. Its radius is the
initial hub separation. In the last 12 m a HUD warning tells you to turn back. Crossing the edge pushes
players and ships inward without a damage penalty. Dedicated spectators remain free to move.

### Enemy hub pinpointer

Both teams know the bearing to the opposing hub from the start. The pinpointer starts on and tracks the
hub even if the server allows moving bases. Its signal disappears when the hub falls. Devices issued on later respawns
also show no signal. Use the directional scanner to look for other grids and plan a route.

### Vacuum, construction and travel

Players can live and talk in vacuum without breathing gear, food or pressure protection. Exposed decks and
lattice are safe. Every grid has gravity, even a bridge section cut loose from a base. Low body temperature
leaves your speed unchanged. Heavy gear can still slow you down.

You drift weightlessly in open space. Distance traveled causes no damage. Critically injured players
can be rescued in space just as they can on deck.

[Edge guard](../../Content.Moshpit.Shared/Movement/EdgeGuardSystem.cs) lets you walk or sprint off an edge
when your projected path reaches flooring or lattice within 12 m of takeoff. Aim for the middle of the
landing. A moving target can change course while you drift. If the guard stops you, a reminder appears
at most once every five seconds. Hold movement while building to advance as the next tile appears.
The action shows a green shield while enabled and an orange jump arrow while disabled. You can still be
pushed or thrown off the deck.

| Method | Use and trade-off |
| --- | --- |
| Throwing yourself into space | Cross gaps without spending materials. A bad launch can leave you drifting past the target. |
| Lattice | Cheap permanent routes to wrecks and outposts. Easy to cut and easy for enemies to follow. |
| Plating | More expensive expansion that supports machinery, buildings and defenses. |
| Grappling gun | Fast, reusable and discreet near anchor points. Limited reach in open space. |

Make routine construction one click. Holding the button should repeat placement where it makes sense, especially
when laying long paths. Draw materials from inventory automatically. Aim for a tool with selectable construction
types, quick dismantling and material recovery. Candidates for later research include ranged construction and
rapid deployment. Players should be able to cut bridges, salvage machines and turn wrecks into forward bases.

**Shuttles.** Build a powered shuttle console, thrusters and a gyroscope to fly a new grid or a wreck.
Salvage gold for the console board and plasteel for thrusters. To allow both teams to fly their bases,
run `cvar spaceblock.fixed_bases false` before the next round. Respawn points move with the platform.
Set it back to `true` to anchor both bases at round start. Arrivals and evacuation remain disabled.

Handheld mass scanners reach **60 m**. Shuttle consoles, including map pings and docking, reach **35 m**.
Both measure to the nearest occupied tile, including lattice. Coordinates mark the center of the grid.
Powered stationary mass scanners, ghosts and admin ghosts use the normal scanner range without the
SpaceBlock cap.

## Scouting and communications

### Directional scanner

Every life starts with an advanced directional scanner. Click to scan a line up to 90 m toward the cursor or hold to
repeat every 0.6 seconds. A hit reports the first surface and distance. Nearby hits sound higher. Both
scanners skip your current grid and its bridges. Lattice counts, so a floating scout can find a landing site.

The **advanced directional scanner** also shows arcs around you on every pulse, even when the aimed scan
misses. Each arc covers the angle occupied by a grid's tiles within range. A wider arc means the grid fills
more of your view. Brighter, thicker arcs indicate a closer surface. Grids in the same direction appear on
separate rings, with the nearer signal inside. Aim at an arc to check the first surface along that line.

Only the operator receives the readings. The arcs fade after the last pulse and disappear when you put the
scanner away. They reveal no team, crew or cargo.

### Team radio

Each life starts with a permanent [radio implant](../../Resources/Prototypes/_Moshpit/SpaceBlock/radio.yml).
Type `:h Found a clinic` to call your teammates in vacuum or after the hub falls. Use `; Hello` to
broadcast on Common to both teams. The implant works without a telecomms server. Enemies cannot steal
it from a body. Nearby players can still overhear you speaking.

**Candidates.** Team intercoms, scanner reports, distress beacons and jamming could give radios value even
for teams using external voice chat. The hub could broadcast alerts for nearby enemies, damage and critical
integrity. Limit repeated warnings. A proximity warning gives defenders time to react without revealing
attacker counts or positions.
For example, a base intercom might announce *Enemy presence detected within 12 metres.* A match-wide hub loss
and the resulting countdown must remain visible even to players away from receivers.

## The hub and the economy

The [team shop](#team-shop) handles purchases directly. The following design covers future
power, automation and research. Keep shop points as the single hub currency and supply physical ingredients for existing recipes.

Each starting platform has a hub and lathes. The hub generates power, shop points and research points over time,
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

Each hub has one [laser sentry](../../Resources/Prototypes/_Moshpit/SpaceBlock/defenses.yml) immediately
south of it. The standard energy turret AI targets enemy players and hostile creatures such as carp within
10 m. It can fire through an open airlock or a breach, even at targets on the outer walkway. The sentry
fires red laser beams at up to 3.5 shots per second, dealing 14 heat damage per hit. Walls, machinery and
defenders can block the beam. Destroy the sentry (300 damage) or bring down its hub to stop it firing.

Test these uninterrupted attack times before settling on hub health and resistances.

| Attack | Playtest target |
| --- | --- |
| One player with a basic melee weapon | At least 5 minutes |
| One player with a basic firearm | Several minutes and an impractical amount of ammunition |
| One player with dedicated demolition equipment | 30–60 seconds |
| Coordinated late-game assault | 10–20 seconds |

**Candidate.** Allow expensive repairs only after a damage-free interval. Test whether a large repair crew can
stall an assault indefinitely. Repairs cannot restore a destroyed hub.

## Research

The current trial unlocks recipes immediately. A later trial could give each team its own points, queue and unlocks. Both start with the same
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
| Mobility | Improved grappling guns and shuttle equipment |
| Ballistics | Automatic or precision weapons, advanced and armor-piercing ammunition |
| Energy | Power storage, energy weapons, portable shields and high-power equipment |
| Electronics | Portable communications, detection, automated defenses and jamming |
| Medicine | Combat treatment, stimulants, resuscitation and field revival |

Cross-branch prerequisites can make expensive capabilities a deliberate commitment. For example, a laser
turret might require automated defenses, energy weapons and improved power storage. Any power improvements
should preserve the rule against upgrading passive income. Research may improve energy storage or efficiency.

## Wreck expeditions

Keep scouting beyond the starting platforms. More wrecks appear as you explore inside the arena. The scanner can pick up
incoming wrecks before you see them. Flying a wreck away leaves its old location empty.

Every **five minutes**, **each depleted pile gains one unit** up to its starting amount. This applies to
gold, silver, plasteel, plasma, uranium, diamond and durathread. Two original plasteel piles can both
refill in the same interval. Splitting a stack creates no extra supply. Keep the original tiles intact
and you can tow a wreck home to collect materials there. Full piles save no credit for later. Other loot
stays finite.

Any of the seven wreck types can appear near either base. Scan before choosing a route. The number,
bearings and contents of nearby wrecks vary from round to round.

**Breach Nine**, an armory wreck
up to 61 × 49 tiles across, starts halfway between the hubs. Follow the enemy pinpointer to intercept it.
Both teams can board, fight for cover, strip the hull or tow it away.

Look for breaches in the reinforced outer walls of larger wrecks. Exterior windows use reinforced glass.
Interior windows can be ordinary or reinforced. Click an unpowered airlock with an empty hand to pry it
open in 1.5 seconds. A crowbar starts the opening animation immediately.
Larger wrecks are more common near midfield.

Wrecks use a [mix of floor plans](../structures.md#mixing-wreck-layouts). Look for entrances tucked
between wings. Some ships have a central corridor with side aisles. Others have parallel bridges
between sections, so a defender covering one crossing may leave another open. Hallways can turn or
branch and range from single file to three tiles wide. Compact wrecks rarely have one.

On the biggest wrecks the floor is a useful clue to the loot. Look for medical equipment in white wards, industrial
machines on diamond plate and electronics in blue-trimmed rooms. Compact wrecks mix equipment more freely.

Bring a **wrench**. You can take home whole machines, including autolathes, rechargers, gyroscopes
and ore processors. Some need power, fuel or setup. Each workshop adds a different machine, an unlocked
locker or crate with a material stack and a spare circuit board, a tool and a smaller find. Check tables
and racks first. Supplies without a free worktop go in storage. Materials in containers never refill.

Each wreck also carries its site's cargo, everyday supplies and
[weighted salvage bundles](../../Resources/Prototypes/_Moshpit/SpaceBlock/loot.yml). A bundle can be an
additional machine or several related items, such as a drydock's empty RCD with ammunition or a signal
box's remote signaller, trigger and multitool.

| Hull and maximum size | Workshops | Extra supplies | Bundles | Guards |
| --- | ---: | ---: | ---: | --- |
| Compact, 13 × 13 | 2 | 12 | 2 | 75% chance of one carp, or two at an armory |
| Large, 23 × 23 | 5 | 30 | 4 | Three, or four at an armory. Half of large wrecks have a sharkminnow in place of one carp. |
| Midpoint armory, 61 × 49 | 14 | 84 | 12 | Thirteen carp and two sharkminnows |

All armories draw from the same 19 bundles without replacement. Six contain a gun and ammunition or a
power cell, three contain body armor and ten contain other supplies. The midpoint averages about four
guns including bonus drops and two vests. Smaller armories draw fewer bundles.

Midpoint cargo includes random quantities of steel, glass, plastic, plasteel, plasma, gold, silver,
uranium, durathread, rods, wood, cloth, cardboard, coal and all three cable types. There is a 25% chance
of a loose pile of one or two diamonds. If that roll misses, a workshop can still hold a diamond.

The [wreck profiles](../../Resources/Prototypes/_Moshpit/SpaceBlock/preset.yml) also give each wreck two independent rolls.

- **Bonus item** – 25% chance of a rare find tied to the site, 3% chance of a jackpot, 72% chance of neither.
  A drydock can yield a mining drill, a clinic a combat medkit and an armory a loaded rifle. Any wreck can
  yield a pulse pistol, X-ray cannon, Tesla gun, double energy sword, energy shield, thermal glasses,
  backpack of holding or self-recharging experimental RCD.
- **Gas** – 50% chance of one full, unlocked 1,500 L canister with its valve closed. Check the label before
  opening it. Air, oxygen, nitrogen, water vapor, carbon dioxide, plasma, tritium, ammonia, nitrous oxide and
  frezon are equally likely.

Each site rolls its own hull, salvage and guards. Those rolls persist when its grid unloads and reloads.

| Site | Recognition and salvage |
| --- | --- |
| Split Keel drydock | Diamond plate, gold, plasteel, plasma, diamonds and engineering tools |
| Lifeline trauma bay | White wards with green markings, silver, gold, medical supplies and durathread |
| Breach Nine armory | Dark hull with red markings, gold, uranium and randomized combat gear |
| Daybreak solar relay | Blue markings, gold, silver, power cells and cable |
| Long Haul freighter | Dark markings and cargo bays, steel, wood, plasteel and plasma |
| Switchback signal box | Purple markings, wirecutters, flashlight, cable and a chance of signaling tools or crayons |
| Deadbolt checkpoint | Orange markings, helmet, gauze, glass and a chance of security gear |

Guards start in separate compartments and can chase you across open gaps before swimming home.
Use cover to break sight. You can strip, occupy or refit any wreck. Salvage brought home aboard a captured
ship can include the guards.

For a later trial, test several hostile groups, industrial robots and research stations aboard the larger derelicts.
Watch whether early salvage decides the match before adding artificial catch-up rules.

When research arrives, use physical research point disks first. A scout must bring the disk back and apply it to a research
server to credit the points and consume the disk. Interception and theft are part of the trip. Discipline
discounts and exceptional blueprint rewards are later candidates.

## Playtest values

Compare **1v1** against **3v3 or 4v4**. Record time to first contact, rods spent per
bridge, time to re-equip after a wipe and whether teams run out of steel. Check how often scouts return or
get stranded. Compare round lengths with fixed and mobile hubs.

The longer-term target is **5v5** and **25–40 minutes**. There is no scheduled transition between stages. In a typical
match, look for initial building and research in minutes 0–3, wreck expeditions and scouting around 3–8,
first contacts and specialization around 8–15, raids and fortification around 15–25, then sieges and a final
counterattack. The two-minute rule begins only on hub destruction.

| Parameter | Trial or proposed follow-up |
| --- | --- |
| Starting platform per team | 17 × 17 tiles |
| Hub-to-hub separation | [By connected player count](#starting-conditions) |
| Guaranteed wreck | One contested armory at the midpoint |
| Starting advanced directional scanner | 90 m, 0.6 second cooldown |
| Grappling gun | Standard SS14 behaviour |
| Hub proximity warning | 12 tiles |
| Respawn delay | 8–12 seconds |

Measure the time to reach the enemy hub from the opening spawn. Test throwing,
grappling, the cost of laying a bridge and the difficulty of getting back with loot before fixing
map dimensions. Watch for free scouting through spectator views, unanswerable opening rushes and bases that never
need to send out expeditions.

### Population scaling

For a future alternative to the [current tiers](#starting-conditions), let `n` be the average number of active players per team, excluding spectators. Use the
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
- Test fixed or weakly scaled research income. Test a moderate increase in hub
  durability at larger populations against the assault times above. Choose lower and upper limits from playtests.

## Implementation plan

Phases 0–2 established the fork, assemblies and [Button Race](button-race.md) round lifecycle. Keep SpaceBlock
in Moshpit's server, shared and client assemblies. Follow the [upstream change policy](../../MOSHPIT.md#working-with-upstream).

| Phase | Playable milestone |
| --- | --- |
| 3 | Assign teams, place platforms, survive vacuum, respawn and resolve hub losses. Scale initial supplies and hub durability by player count. |
| 4 | In progress. Team points, hub purchases, standard handcrafting, drag construction and directional scans are playable. Physical lathes and shuttle construction are available. Team intercoms remain. |
| 5 | Introduce team research, leadership, the tree UI and advanced equipment. |
| 6 | Explore a procedural field of salvage sites guarded by carp and sharkminnows. Research disks remain. |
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
  the scan result needed for display.
- **Speech.** Reuse [intercom channels](../../Content.Shared/Radio/Components/IntercomComponent.cs) and the existing
  [radio system](../../Content.Server/Radio/EntitySystems/RadioSystem.cs). Test speech and reception in vacuum,
  cross-team isolation and alerts at an unoccupied outpost.
- **Research.** Prefer an independently implemented Moshpit tree UI and team progression using WizDen's
  [technology prototypes](../../Content.Shared/Research/Prototypes/TechnologyPrototype.cs),
  [unlock logic](../../Content.Server/Research/Systems/ResearchSystem.Technology.cs) and
  [point disks](../../Content.Server/Research/Disk/ResearchDiskSystem.cs). Keep the two research networks
  isolated, including automatic server selection and console replacement. Use Monolith and Goob as design
  references. Review individual licenses, attribution, dependencies and maintenance costs before any direct
  port. Their licensing varies across contributions, and Moshpit aims to retain MIT licensing for original code.
- **World generation.** [Sector selection](../../Content.Moshpit.Server/SpaceBlock/Wrecks/SpaceBlockWreckField.cs)
  fits one large wreck or up to four compact wrecks in each 40 × 40 m sector. The target share of large
  wrecks decreases linearly from 60% at the midpoint to 6% at 160 m and stays there. If a large hull
  would cross the arena edge or encroach on the flagship, try compact sites instead. Wrecks can spawn
  anywhere around a hub provided they clear actual grids and players.
  Leave at least one metre between hulls. [Hull generation](../../Content.Moshpit.Server/SpaceBlock/Wrecks/SpaceBlockWreckPlan.cs)
  combines [structure layouts](../structures.md) with the [wreck profiles](../../Resources/Prototypes/_Moshpit/SpaceBlock/preset.yml). The
  [wreck system](../../Content.Moshpit.Server/SpaceBlock/Wrecks/SpaceBlockWreckSystem.cs) checks living crew positions
  every quarter second. It loads sites within 136 m, nearest first, at most one per tick. Untouched sites
  beyond 176 m unload and regenerate from the same seed. The midpoint armory stays loaded. Approaching
  within 22 m of a compact site or 27 m of a large one activates its guards and keeps it for the round.
  Changed grids also stay loaded.
  Long expeditions can therefore grow the number of persistent grids. Measure that growth alongside tick
  times, grid replication and the cost of active guards.

## Open questions

1. How are leader ties, inactivity, replacement votes and fallback proposal quorums resolved?
2. What can teammates damage or dismantle beyond the protected hub? How should stolen or rebuilt intercoms,
   lathes and research equipment behave?
3. What happens when someone drifts beyond the generated region? Can players recover them? Should pressure
   differences still move players where atmosphere exists?
4. Which advanced ingredients should require salvage? How should point income, storage, prices
   and research paths change after playtesting?
