# Under Pressure: how the game works

The reference for everything that's **built**: what each system does and which `GameConfig` setting tunes it. Plans, ideas and the to-do list live in [HANDOFF.md](HANDOFF.md); controls and build steps live in the [root README](../README.md).

**Rule for keeping this up to date:** when a feature is built, describe it here (once) and delete its to-do from HANDOFF.md. Nothing is described in two places.

Numbers in parentheses are the values in `Assets/UnderPressure/GameConfig.asset` when this was written. The asset is the source of truth: every setting has a tooltip, and changes apply live in Play mode.

**Contents:** [Overview](#overview) · [Project basics](#project-basics) · [A round](#a-round) · [Liquids and filters](#liquids-and-filters) · [Between chambers](#between-chambers) · [The base](#the-base) · [Rooms and machines](#rooms-and-machines) · [Items](#items) · [Lockers, colors and unlocks](#lockers-colors-and-unlocks) · [Characters](#characters) · [HUD, holograms and menus](#hud-holograms-and-menus) · [Look and feel](#look-and-feel) · [Music](#music) · [Code map](#code-map) · [Known limits](#known-limits)

---

## Overview

**Under Pressure** (formerly "Pipe Dream") is a couch co-op spin on *Pipe Dream*. Up to 4 cute critters grab pipe pieces off a looping conveyor belt and lay them on a grid to route liquid from a spout before it leaks. It's set in a sterile, Portal-like test lab that gets grimier with every chamber, and the liquid gets nastier. It's built for AAA "juice": springy squash, popups, confetti, screen shake, banners and music that reacts to the action. Between chambers the team teleports via tesla-coil teleporters; a **base** ("chamber 00") is the hub with lockers, a shop and a practice board.

---

## Project basics

- **Engine:** Unity **6.6 (6000.6.9f1)**, URP, new Input System (*Active Input Handling* = Input System Package or Both).
- **Built in code:** the level, pipes, effects, sounds, synth music and HUD are all generated at runtime from procedural primitives and runtime URP materials. The only imported assets are the critter models (`Resources/Characters`), UI icons (`Resources/Icons`) and music stems (`Resources/Songs`). The only scene is a bootstrap (`Scenes/UnderPressure.unity`).
- **GameConfig:** every tunable lives in one ScriptableObject, grouped by what it changes: Board · Round & flow · PEX tubing · Money & bonuses · Conveyor belt · Player movement · Interaction · Items & vending machine · Pit · Base · Chambers & liquids · Holograms · Camera · Lockers · Unlocks · Music · Feel & sound. New fields pick up their code defaults on an existing asset.
- **Editor menu (Under Pressure):**
  - **Create Playable Scene**: builds the bootstrap scene (and prunes missing build scenes).
  - **Create Config Asset**: creates a `GameConfig` and links it to the scene.
  - **Reset Unlocks and Stats**: wipes unlocks, stats, bought items, bottle contents and the deepest-chamber record (also `resetUnlocksOnPlay`).
  - **Log Unlock Progress**: prints where each slot stands.
  - **Prepare Shaders For Build**: see below.
- **Player builds:** materials are made in code, so before every build `Editor/UnderPressureBuild.cs` saves keep-alive materials in `Resources/UnderPressureShaderKeep`. They pull the URP Lit, Unlit and Particles shaders and the variants the game uses into the build. Without them a build shows only an empty sky (and transparent effects render solid). The exe's name comes from *Project Settings → Player → Product Name*.
- **Icon import:** `Editor/UnderPressureIconImport.cs` keeps icons full size and uncompressed. If they look stretched or blurry, right-click the Icons folder and choose Reimport.
- **Layers:** user layers **8–12** are used by index (placed pipes, climbing player, loose pieces, walk-over crosses and pit guard, player). Naming them in *Tags & Layers* is optional.
- **Saves:** PlayerPrefs, keys prefixed `up_` (looks are `pd_look0`…`pd_look3`).
- **Domain reload is off:** statics are reset in `Game.Clear()`.
- **Restart** rebuilds the level in place rather than reloading the scene.

---

## A round

### Joining
Nobody is in the level until someone joins, and the countdown waits for the first player. Press a join button any time to drop in (see the controls in the root README). Start on a controller nobody is playing on joins too, and a mouse click joins [the ghost](#the-ghost-mouse-player). Two people can share one keyboard. Each player gets their own input map locked to their device (or keyboard half), placement preview, progress ring and player color. Joined slots survive a restart. Players can leave from the pause menu (see [Menus](#pause-menu)).

### The ghost (mouse player)
An assist-style player for anyone who'd rather not (or can't) use a gamepad or keyboard: click the mouse to join as a **ghost**, a see-through wisp in the player's color with a glowing heart, dot eyes, an "o" mouth and a tail of puffs that trails and sways as it drifts. One mouse, so one ghost at most; it takes a normal player slot.
- **The lure:** a little will-o'-the-wisp in the ghost's color floats at the cursor, so you can always see where you're pointing. Its floor ring sits under it, or on the ghost's destination while it's on its way.
- **Click to move:** the ghost stays put until you click. Click open floor and it floats there; **hold** the button and it chases the cursor until you let go, then finishes the trip to where you let go. (Always following the cursor fought the follow-cam off the clock and at the base.) It moves at up to `ghostSpeedMultiplier` (1.6) × walking speed, so it doesn't teleport: carrying a piece across the room is still a trip. The move is critically damped: it eases in and stops on the spot, never overshooting; `ghostFollow` (6) sets how snappy. It floats at `ghostHoverHeight` over pipes, the belt and the pit, and nothing blocks it (or is blocked by it).
- **Clicks are orders:** click a belt piece, a floor piece, a tile, the valve or the lever, and if the ghost isn't there yet it goes and does it on arrival (a small tick confirms; the lure's ring widens while it's on an errand). The preview shows on the target the whole way. If the target changed by the time it arrives (the piece was taken, the tile filled) you get a nope. A new click replaces the order; right click calls it off, and so does rotating the piece while it's on its way to place it (it was ordered with the old rotation). Orders expire after 4 s.
- **Controls:** **left click** is Use (grab, place, steal, unscrew/swap, the valve or lever); **scroll** rotates (up = clockwise, also the valve and lever); **right click** calls off an errand, cancels an unscrew, drops what it's carrying, or lets go of the valve. Unscrewing and swapping don't need the button held: one click starts it.
- **Its locker:** click near its locker and it floats in. It only gets two rows: PLAYER (the lure, floor ring and HUD color) and COLOR (the wisp's body color, with the spray show). Scroll changes the value, click steps to the next row, right click is done. Body color is saved per slot, so it carries over if that slot plays as a critter later.
- **Vending machines:** only the piece machines (filter, drain, merge, outlet): point at one and click to buy, and the piece drops into its hands. Item machines ignore it.
- **What it skips:** no items (no backpack, bottle or item buttons), no species, size or outfits, no jumping or dashing, no pit. It can't get sprayed or catch a leak (so no spray unlocks), and nobody can steal from it (your hand goes straight through). It can still steal from others.
- **Teleporters:** it floats onto a pad like anyone. The lightning strike just pops it (it's already dead) instead of charring it.
- `enableGhost` turns it off (Ghost section of GameConfig).

### The board and the belt
- **Floor:** every floor tile in the room is walkable: the lanes between the board and the belt, the belt itself, and the floor outside the belt loop up to the side walls and the front edge. `laneWidth` (1.2) is the gap between the board and the belt on all four sides; the room grows with the board's `columns` and `rows`.
- **Belt:** loops around the outside of the board, level with the floor. It comes out of the left wall at the top-left and turns clockwise at each corner (pieces rotate with it). Walk onto it to grab pieces, ride it to move faster, or drop a piece on it to send it back around. Anything still riding it at the end drops into the pit just below the entrance and costs `wastedPiecePenalty` ($5). Only the first `beltPrefill` (30%) is pre-filled at the start.
- **Spawn bag:** pieces are dealt from a shuffled bag (`spawnBag`: straights, corners, crosses), so you never go long without a useful piece.
- **Belt lever:** a floor lever up against the top belt, just right of the pit (placed from the pit, `GameBootstrap.LeverFromPit`, with room to walk between them). Face it, press Use to grab it, rotate to step through `beltSpeedSteps` (0.25×–16× of `beltSpeed`). The arm swings left (slow, blue) to right (fast, red) as seen from the camera, and a lamp row shows the step, red above 1×. Use, jump or moving lets go. The lever resets to `beltSpeedDefault` at the end of every round. A faster belt brings more pieces into play, and more of them risk ending in the pit.
- **The belt waits** until someone joins. Between chambers and at the base it idles at `freePlayBeltSpeed` (0.35×); the lever still speeds that up or slows it down.

### Carrying and placing
- **Use** is an Overcooked-style context button: grab, place, steal, and **hold** to unscrew or swap.
- **Target tile** (`placeProbeTiles` 0.35): the tile under a point a third of a tile in front of you. Behind your tile's centre that's the tile you're standing on (NES-style); if the new tube would overlap your critter it hops off backwards (or sideways if a pipe is behind it). Past the centre it's the next tile. While crawling on pipes it's always the next tile. `pickupRadius` only controls grabbing belt pieces, floor pieces and steals.
- **Preview:** a frame plus a ghost of your piece. **Green** = it will latch to the spout network, **white** = placed but not connected, **orange** = hold to unscrew/swap, **red** = blocked. The ghost's solidity is `previewOpacity` (0.7) and its glow `previewGlow` (0.6); pale colors glow less so the white one keeps its shading on the white floor and you can read how it's rotated.
- **Rotating:** only the piece you're carrying (placed pieces can't be rotated). Face the belt while carrying to put a piece back.
- **Pieces in hand**, on the belt or on the floor are just the pipe. The base plate and bolts snap out from underneath with a clunk when you install one. A highlighted piece lights up its flanges.
- **Brackets vs. latches:** a piece not connected to the spout gets ground brackets that slam up to bolt it to its tile. When it joins the spout network the brackets retract and gold clamps pop on at each joint. One placement connecting several pieces latches them in a cascade (sparks, rising-pitch clanks) with a `LINKED xN!` popup.
- **Replacing:** hold Use. An unconnected piece unbolts in `unboltSeconds` (0.35 s, so a tap doesn't remove it by accident); a latched piece unscrews in `unscrewSeconds` (1.4 s, the "bad piece" penalty). You're locked in place while it unscrews. Empty-handed you pick it up; carrying a piece you swap, and the old one pops out onto the floor. Pieces with liquid in them can't be removed.
- **Stealing:** with empty hands, press Use near someone carrying a piece to take it. A stolen piece can't be stolen back for `stealCooldown` (0.75 s).
- **Loose pieces** lie on the floor. You walk through them, but each one underfoot slows you down (`loosePieceSlowdown`) and gets shoved around.

### Pieces
- **Straight, corner, cross**, the **filter** (see [Filters](#filters)), the **drain**, **merge** and **outlet**, and **PEX tubing** (below). Tubes are one seamless swept mesh, so bends and bridges meet their flanges cleanly.
- **Crosses:** the lower channel dips into a trench in the plate, so the bridge only needs a gentle arch. Installed crosses are low enough to **walk straight over** in any direction, and they're ramps: walk up one and keep going onto any pipe it's joined to, which puts you on top of the run (crawl speed) with no jump.

- **Drain:** a steel grate over a dark hole that sits flat on its tile (bought one at a time; see [Items](#items)). A pipe whose open end faces it, from any of the 4 sides, pours into it: the liquid arcs off the end and down the hole over `drainSecondsPerPiece` (1.5 s), DRAINED pops up with a gurgle, and that stream is **gone**, with no spill and no pay. Several streams can share one drain. It doesn't pass the connection on (nothing latches through it, and pipes don't clamp onto it), you walk straight over it (and can vault onto it), and the time-to-spill look-ahead treats a stream heading into a drain as safe. When the **last** stream goes down a drain the round ends cleanly (ALL DRAINED): a win if the goal was reached, otherwise DRAINED TOO SOON! and the earnings are forfeited.
- **Merge:** three inlets and an outlet around a squat hub, with an orange arrow on top (and an orange band on the outlet arm) pointing out. Inlets are **capped** until a pipe is joined on that side (the cap pops off), so an unused inlet never leaks. Each arm takes `mergeSecondsPerPiece` (2 s), so liquid gets through in 4 s like a normal pipe. Liquid pushed in at the outlet **spills** there (it's one-way); nothing latches through the outlet backwards, and the placement preview isn't green for it. The first stream to reach the hub carries on out of the outlet; any stream that reaches it after that **mixes in** (MIXED! with the result) and is gone. From then on the merge puts out the mix, which starts **from the merge**: the old liquid already down the pipe keeps going, and a **mix boundary** follows it at flow speed, recoloring each pipe as it passes. It follows the liquid's way: through filters (purified or concentrated like any stream), into further merges (mixing again), down drains (gone), and it only changes a stream it catches up with: one pouring into an outlet (billed as the new liquid from then on, NOW: …) or one that's stopped. With the **AUTO-MIX** tune-up every stream that came out of the merge changes at once. Each inlet pays as a pipe when it fills.
  - **The mix:** walk the liquid links between the two (purify or concentrate, either way). An odd number of liquids between them gives the one in the middle: TOXIC SLIME + DIRTY WATER = SLIME, TOXIC SLIME + FILTERED WATER = DIRTY WATER. An even number (or none) gives the dirtier of the two middle ones: TOXIC SLIME + WATER = SLIME. So a filter's two outlets merged give back what went in. Liquids with no link between them (??? and water) give the dirtier one ("dirtier" = higher `spillGrime`). The mix keeps the most filter passes of the two. Same liquid in, same liquid out. (Liquids that purify straight to FILTERED WATER, like IRRADIATED, sit next to it: IRRADIATED + WATER = FILTERED WATER.)
- **Outlet (disposal service):** the spout in reverse: a small violet portal in a steel ring, with one inlet. A hologram over it reads DISPOSAL until liquid arrives, then what it owes you (green +$12) or you owe it (red -$3), plus the liquid and its rate. Liquid that reaches the portal (over `outletSecondsPerPiece`, 2 s) pours in for good: it never spills, and it's billed **per pipe it would have filled** (one per `secondsPerPiece` at the current flow speed, so a faster valve bills faster). The money goes into the round's earnings as it ticks (so it's paid on a win and forfeited on a loss, like everything else).
  - **Prices: you pay for grime and get paid for cleaning.** Liquids with positive `spillGrime` cost, negative ones pay, 0 (WATER) is free. The first step from water pays `outletCleanPay` ($1, FILTERED WATER) or costs `outletDirtyCost` ($0.50, DIRTY WATER), and each further step in the links multiplies it by `outletStepGrowth` (2; each `+` is a step). The hologram shows whole dollars (DIRTY WATER shows -$1 after two pipes). With the current list: PURE +$2, DEIONIZED +$4, ULTRAPURE +$8, PROTOMATTER +$32; SLIME -$1, TOXIC SLIME -$2, IRRADIATED and VOID -$1, ??? -$8, ANTIMATTER -$16. The Count Ant raises what it pays.
- **PEX tubing:** a thin, clear, bendy tube (bought as a coil; see [Items](#items)). It isn't in a tile: each end is a **fitting** in the quarter of a tile along one edge, and acts as an open end facing the tile across that edge. A fitting can share a tile with a pipe that doesn't open onto that edge (a north-south straight leaves east and west free); a pipe can't be placed (or swapped in) so it opens onto a fitting's edge, and a tile can hold up to four fittings. The middle of the tube blocks nothing, walking or placing.
  - **Laying it:** holding the coil, the preview is a ghost fitting on one edge of the target tile; **rotate cycles the edge**. Use clamps the first fitting (green when it faces the spout's network). The tube now pays out of the coil in your hands as you walk: a **leash**, you can't get further than `pexReachTiles` (3) tiles from the first fitting. Use on a free edge in reach clamps the second fitting and the tube is laid, keeping the curve it had (a stiff little rope sim: it sags, curls the way it was coiled and drapes over the pipes under it). Use on your own first fitting unclips it (the tube winds back into the coil); dropping the coil, stowing it, putting it on the belt or falling in the pit does the same.
  - **Two critters, one tube:** someone can steal the coil out of your hands mid-run (the run carries on in theirs), and anyone with empty hands can pick up the clamped first fitting (Use on it): then both ends are in hands, leashed to each other, and neither can get further than the reach from the other. The fitting's holder rotates it like a carried piece and clamps it on a free edge in reach of the coil (Use); Use off the board lets go (the tube winds back). The second end can only be clamped once the first one is.
  - **Liquid:** in at either end, out at the other. It fills in `pexSecondsPerTile` (1 s) per tile of straight-line distance between the fittings (at 1× flow), so it's quick: a shortcut that spends your spill buffer. It counts and pays as one pipe. Liquid shows through the clear wall and moves in lumps that bulge it. Two streams meeting in it burst it (the tube's gone, the fittings stay).
  - **Loops: liquid crossing liquid.** Wherever a PEX tube crosses a pipe (or another tube) seen from above, over or under, the second of the two to fill past that point is a **LOOP**, paid like a cross's and nested the same way (by when each one opened). A tube over several pipes pays a loop for each; a tube diagonally over a cross filled both ways crosses liquid twice. (Drains don't count.)
  - **Taking it up:** hold Use on either fitting (it unscrews like a pipe, and not while there's liquid in it): it comes back as a coil in your hands.
  - **How it hangs:** `pexSlack` (1.12, how much longer than the straight line a laid tube is), `pexStiffness` (0.45) and `pexCoilMemory` (0.5, how much of the coil's curl it keeps) in GameConfig → PEX tubing. **Under Pressure → Debug → PEX Showcase** (Play mode) lays example tubes, a leash and a coil to look at.
- **The angry slime:** when every stream still going ends in an outlet, nothing can ever spill, and the spout's slime won't have it. THE SLIME IS FURIOUS!: it pounds the glass for `slimeAngerSeconds` (3 s) while the hologram reads UNACCEPTABLE, then climbs out of its bulb into the pipes. It crawls the **shortest wet route** to an outlet at `slimeCrawlPipesPerSecond` (1 pipe/s): a bulge of goo with two glowing eyes, wobbling each pipe it squeezes through. The outlets keep billing the whole time, so a long way to the nearest outlet pays (or costs) more. At the outlet it rips the connection apart: SLIME TANTRUM!, a pipe burst that ends the round like any other (a win if the goal was reached; it counts toward `pipebursts`). Then it swims back the same way to its bulb and dances happily. Drains only (no outlet) don't upset it: the round just ends (ALL DRAINED).

### Moving around
- **Your body matters:** placed pipes block walking, but only the tube and its flanges; the bare base plate around it is free, so you can cut across the inside of a corner.
- **Jump** only when you need to go over a tube; it picks the tube right in front of you, even in your own tile. One pipe with a free tile behind it: you **vault** over (`vaultSeconds`). A run of pipes: you **clamber on top and crawl** at `crawlSpeedMultiplier` (40%) and climb down automatically when you step off.
- **Dash** (replaced sprint, Overcooked-style): tap for a quick burst in the direction you're pushing (or facing), also while carrying. `dashDistance` (2.2 m), `dashSpeed` (15 m/s), `dashCooldown` (0.35 s). `sprintMultiplier` is still in the config but unused.
- **The pit:** a safety railing (yellow rails, black posts, invisible walls) closes its west, north and east sides so nobody strolls in by accident; the south side, where the belt feeds in, stays open. Ride the belt (or chase a piece) in and your critter tumbles in, dropping what it held. Reprinting costs `pitRespawnCost` ($50) from the round's earnings, or from LAB FUNDING off the clock (the bank can go negative); free at the base (`freePitInBase`). After `pitRespawnDelay` (1.6 s) it comes back on an arrival pad at its locker. Loose pieces are kept out by a guard.

### The flow
- **Countdown:** `countdownSeconds` (32 s). The spout's wheel spins faster, it shakes and puffs steam, its red eye follows the nearest player and glows hotter, and its sight glass fills over `spoutFillSeconds` (8 s). Then the liquid bursts out.
- **Fill speed:** each pipe channel takes `secondsPerPiece` (4 s) at 1×; each of a filter's channels takes `filterSecondsPerPiece` (8 s), so liquid spends 16 s getting through a filter (input arm, then the outlets). A red pulsing warning appears at the exit when the next tile can't take the liquid.
- **Flow valve:** face the dispenser (a "[X] FLOW VALVE" prompt) and press Use to grab it. A guide shows your own buttons: rotate counter-clockwise for slower, clockwise for faster, through `flowSpeedSteps` (0.25×–16×, default step `flowSpeedDefault`). Use, jump or walking away lets go. Faster flow pays more per pipe (`moneyScalesWithFlowSpeed`). Opening the valve during the countdown also shortens it; slowing doesn't lengthen it. The valve is off once the round is over.
- **Multiple streams:** the flow runs any number of liquid fronts, each with its own grade, color, blob and trail (filters make more; see below).
- **Time to spill:** the flow looks ahead along every stream (connected, empty pipes before it would leak) and turns that into seconds at the current flow speed, so speeding up the valve brings the danger closer. The look-ahead walks every stream in lockstep, so two streams heading for each other only count half the shared run each.
- **Tension (music):** from `musicRiserSeconds` (20 s) before the spill, the music's [tension riser](#tension-riser) creeps in and climbs, topping out at the spill; laying pipe drops it back.
- **Panic:** under `panicSeconds` (8 s) to the spill, a LEAK WARNING! klaxon fires, a red warning blob sits over the most urgent stream, and the spout reads a blinking "LEAK IN n!" (seconds). Lay pipe ahead and it ends with a little "PHEW".
- **The spill:** when a stream reaches an open end, it leaks: tape-stop on the music, slow-mo, a glossy 3D slime blob with satellite droplets that splats and keeps jiggling, and the round ends. Streams that reach open ends at the same moment (a filter's two outlets the same distance out) all spill, each with its own splash, puddle, spray and funnel catch.
- **Pipe burst:** two streams that meet head-on in one channel (e.g. a filter's outlets routed into each other) burst the pipe where they meet. That tube is blown away and both torn ends peel back in strips like an exploding cigar (`TornEnd`), each in its stream's color, with inner walls so the tube isn't see-through. On a cross's lower channel the whole bridge is blown off. The puddle lands under the tear, PIPE BURST! shows, and the round ends like any leak. Counted in the team stat `pipebursts`.

### Money and loops
- **Pipes:** each filled pipe pays `moneyPerPiece` ($1), times the flow speed if `moneyScalesWithFlowSpeed`, times the stream's [filter multiplier](#filter-pay). A filled pipe has a `bonusPipeChance` (5%) lucky chance to pay double (BONUS x2).
- **Loops:** when the liquid crosses a cross for the second time, that's a **LOOP** (paid the moment it crosses the centre). A plain loop pays `loopBonus` ($10). If finished loops are nested inside it (opened after it and closed before it), it pays `loopBonus × (nested + 1) × nestedLoopMultiplier`: four loops nested inside each other pay $10, $40, $60, $80. Bigger nests get bigger banners, hit-stop, confetti and a fanfare.
- **Speed bonuses (on a win):** your **average belt speed** over the round (first join to spill) earns `(average − 1) × beltBonusPerExtraSpeed` (0.5) of your earnings; `beltSlowPenalty` makes a slow belt cost the same. The **average flow speed** while the liquid runs earns `(average − 1) × flowBonusPerExtraSpeed` (0.2), smaller because faster flow already pays more per pipe. Both apply to earnings before any bonus and are listed on the results.
- **Items** multiply on top (A Count Ant, luck).
- **Win/lose:** reach `goalDistance` (8) pipes before the spill and the chamber is complete; the liquid keeps flowing for bonus money until it spills. Earnings go to LAB FUNDING on a win and are FORFEITED on a loss.

### Off the clock
After the spill nothing stops working: you can still pick up, place, rotate, unscrew and steal, and use your locker. Nothing scores, the liquid stays where it is, the monitor reads OFF THE CLOCK, and the flow valve is the only thing switched off.

---

## Liquids and filters

### The liquid list
`liquids` (Chambers & liquids) is a list of entries: `name`, `fromChamber`, `color`, HDR `glow`, `purifiesTo`, `concentratesTo`.
- **Chamber liquid:** each chamber uses the last entry whose `fromChamber` it has reached (on a tie, the later entry). Entries with `fromChamber` 0 never come out of a spout; they only exist as filter results.
- **Current spout liquids:** WATER (1), TOXIC SLIME (4), IRRADIATED (6), VOID (8), ??? (10). Filter-only: DIRTY WATER, SLIME, FILTERED WATER, PURE WATER, DEIONIZED WATER, ULTRAPURE WATER, PROTOMATTER, ANTIMATTER.
- **Water:** a name containing WATER counts as water (sprays, unlocks, the funnel refilling the bottle).
- **Where the color shows:** pipes as they fill, the liquid front, the spill, particles, the dispenser's sight glass, the lockers' reactor tube, the spout hologram's name, the base's grime tint, and the wall monitor (MEDIUM). Dark liquids like VOID stay dark in the pipes with a faint sheen; their glow shows on the front and splashes, and text uses the glow color so it stays readable.

### Links and `+` chains
- `purifiesTo` / `concentratesTo` name another entry that a filter's purified or other outlet turns the liquid into. Blank purify = generic water one grade purer; blank concentrate = it stays as it is.
- **Endless chains:** a link ending in `+` needs no entry per step. `TOXIC SLIME+` makes TOXIC SLIME+, then ++, +++, +4, +5… An entry literally named with pluses (e.g. "TOXIC SLIME+") wins over the generated one, so a single step can get its own color or links.
- **Walking back:** going against a `+` chain steps back one: purifying TOXIC SLIME++ gives TOXIC SLIME+, then TOXIC SLIME, and only then the entry's own link (SLIME).
- **Colors:** `+` steps derive their color: concentrate steps go deeper and glow more, purify steps paler and brighter. Each step changes it less, so +7 still differs slightly from +6.
- **Current chain:** ULTRAPURE WATER+ ↔ DEIONIZED ↔ PURE ↔ FILTERED ↔ WATER ↔ DIRTY WATER ↔ SLIME ↔ TOXIC SLIME → TOXIC SLIME+…; IRRADIATED and VOID purify to FILTERED WATER and concentrate into their own `+` chains; ??? purifies to PROTOMATTER(+…) and concentrates to ANTIMATTER(+…), a closed world that never links back to water.

### Filters
- **The piece:** a T-pipe with a glass canister, placed in any orientation (bought one at a time; see [Items](#items)). Liquid entering any arm fills to the canister and **splits out the other two**: two streams to keep fed, and if either leaks, the round ends. Filters are slow on purpose (`filterSecondsPerPiece`, 8 s per arm vs 4 s for a pipe; see [The flow](#the-flow)), which gives the team time to build for the extra stream. The time-to-spill look-ahead counts a filter's arms at their real fill time.
- **Which way:** the first arm clockwise from where it came in gets the **purified** stream; the other gets the **concentrate**.
- **Split feedback:** a SPLIT! popup at the canister, and a small label over each outlet naming what comes out in that liquid's color. Labels sit at the tile edge and grow away from the filter so a filter's two labels point apart. `filterLabelScale` sizes them; `filterLabelShowsMultiplier` (off) adds the pay multiplier after the name.
- **Shatter:** feed a filter a second liquid (into an arm that already has one) and its canister **shatters**: a glass stump, flying shards, the cap pops off and clatters to the floor, FILTER SHATTERED!. It ends the round and counts toward `pipebursts`.

### Filter pay
Unfiltered spout liquid pays the plain rate. A filtered stream pays `1 + passes × filterGradeBonus + distance × filterDistanceBonus`:
- every filter pass adds `filterGradeBonus` (+50%), whichever way the filter took it (filtering is a risk, so it always pays);
- every step the result sits from water in the links (either direction, each `+` counts) adds `filterDistanceBonus` (+25%). "Water" is the first chamber's liquid. A group that never links back to water (??? and friends) counts as one step past the furthest connected liquid.

Examples: WATER → FILTERED WATER ×1.75; TOXIC SLIME → TOXIC SLIME+ ×2.5.

### Drinking it (with the funnel)
The funnel catches whichever stream leaked into the water bottle (see [Items](#items)). Water refills it; anything else **contaminates** it and changes the sip:
- **TOXIC:** faster, one extra dash, and the hiccups (random hops, HIC!).
- **IRRADIATED:** dashes go 1.7× as far, and you shed glowing yellow-green sparks.
- **VOID:** two extra dashes that go twice as far, but no extra walking speed.
- **FILTERED water:** a better sip (faster, an extra dash); **PURE** more so.
- **`+` doubles** a liquid's side effects, **`++` triples** them.
- **`+++` or deionized kills you** ("TOO... STRONG..." / "TOO... PURE...", charred remains); you're reprinted at your locker for free.
- Anything else tastes funny (normal sip effects). Catch clean water again to wash it out.

---

## Between chambers

When the liquid spills:
- **Results:** the big back-wall monitor shows distance, loops, earnings, wasted pieces, the belt and flow speed bonuses, LAB FUNDING and per-player performance notes (most pipes laid, master thief, demolition expert, butterfingers, bunny hopper). New unlocks go at the top. During play it shows an ominous "monitoring subjects" screen.
- **Camera:** drops in closer, tilts up to show the wall, and follows the group. Everyone can roam, jump and dash, and new players can join.
- **The secret door opens** and the teleporters wait in the [teleporter room](#the-teleporter-room) behind it. The HUD reads "The teleporters are through the door on the right" until someone walks in.
- **Teleporters rise** from under the floor like a secret elevator, one after the other: hazard doors slide open, the teleporter rides up the shaft and lands with a thunk, and the frame stays as its platform (standing on one only counts once it has landed). Each has a riveted steel deck with a hazard ring, an arch of pillars wrapped in copper and chrome pipes, a downward emitter, twin Tesla coils and an amperage meter. Its plaque has a small "DEPT. OF SUBJECT LOGISTICS · UNIT 7-B" line over a big LED strip with just the destination (CHAMBER 07, BASE), as large as fits.
- **Choices:** the front row has **CHAMBER nn** (retry, orange), **BASE** (middle) and **CHAMBER nn+1** (next, green) on a win, or retry and BASE on a loss. Behind them is a teleporter for every floor reached so far (see [the teleporter room](#the-teleporter-room)).
- **Charging:** while *every* player stands on *a* teleporter, the charge builds over `readyCountdownSeconds` (3). Coils hum louder and higher, arcs crawl between coils and emitter, the meter climbs blue → yellow → red, and the HUD and monitor count up "CHARGING 74% · 6,660 AMPS", followed by the occupied teleporters and how many stand on each. Stepping off bleeds it away fast.
- **The strike:** a random ready player is picked and the game goes to their pad (3 on NEXT and 1 on RETRY is a 3-in-4 chance of NEXT). The current roulettes between the occupied pads, then lightning strikes them all: white flash, thunder, a big shake, and every critter gets a half-second cartoon electrocution (flickering to an x-ray skeleton in a shower of sparks), chars black in a puff of smoke, stands for a beat and crumbles to dust. The coils go dead, the music cuts, and after about 2 seconds of silence everyone materialises in the next room while the music fades back in.
- **Next chamber:** the chamber number goes up, grime rises by `grimePerChamber` (0.2), and a winning chamber's earnings are added to LAB FUNDING. Retrying keeps the bank as it is. Passing a chamber unlocks the next.

### The teleporter room
Every room has a **secret door** in its right wall: the last three full columns of wall panels before the back corner, three panels high.
- **Opening:** whenever the teleporters would appear (someone has joined at the base, or a chamber's liquid spilled), the panel columns unlatch with a little hop and slide down into a floor slot one after another (clank, creak, a thunk and a dust puff each), then a double-sided green **EXIT** blade sign slides out of the wall just south of the door, overshoots, and flickers on.
- **The room:** a copy of the chamber's footprint on the other side of the wall (same width and depth, open at the front like the chamber), switched off until the door starts opening so it can't be spotted over the wall.
- **Teleporters rise once someone walks in**, from the back: the front row (retry, base, next) first, then the floors one after the other, the boss floor last.
- **Layout, back to front:** a fast belt at the same depth as the chamber's top belt; the front row; floors **01–09**, three to a row, left to right; and floor **10**, the boss floor, centred on its own row at the very front. Rows are spaced to fit the room (3.9–4.6 apart). Floors reached so far (`Progress.Furthest`) get a working teleporter; locked ones get a shut hatch with the number and LOCKED stencilled across its doors. The boss floor is red: its ring, its LED, and its locked stencil. Floors past 10 aren't in the room (NEXT still gets you there).
- **Express belts (32× `beltSpeed`):** two belts you can ride, both ending lined up with the boss floor's teleporter, a strip of floor short of its hatch. The right one comes up out of a floor chute just past the doorway, runs east along the back behind the front row, south down the gap between the teleporters and the far wall, and west to the boss floor. The left one comes up out of a chute just south of the doorway (which stays clear) and runs south down the near wall, then east. They're scenery (`DecorBelt`): no pieces, no pit, no cost.
- **The ghost** can float through the open doorway and around the room.
- The teleporters' and belts' layout is in `GameManager` (`PadSpot`, `FloorSpot`, `BuildTeleporterBelt`, `FloorCount`, `BossFloor`); the door and room in `SecretDoor`.

### Arrival pads
Joining, arriving in a new chamber and coming back from the pit all use the same little elevator at your locker: a hatch slides open, a pad rises in a beam of your player color, your critter materialises, the pad sinks and the hatch shuts. In a new chamber the pads come up one after another.

---

## The base

The game starts here (`startInBase`). It's "chamber 00": the same kind of room, with no clock.
- **Practice:** the board and belt run in free play; the pit is free.
- **Grime:** as grimy as the deepest chamber reached, using that chamber's liquid color. *(Being reworked into a running value that spills change: see "In progress" in [HANDOFF.md](HANDOFF.md).)*
- **Layout:** the same as every chamber: lockers on the far left of the back wall, then a row of `baseVendingMachines` (6) machines: Backpack, A Count Ant, Lucky Pirate's Foot, Spider Monkey Serum, Spoon, and the water bottle as a placeholder.
- **Monitor:** the deepest chamber, lab funding, whether you have water bottles, and how many subjects have joined.
- **Leaving:** once someone has joined, the secret door opens onto the [teleporter room](#the-teleporter-room): a teleporter for every floor reached so far (saved between sessions), from CHAMBER 01 up, and nothing in the front row. Everyone stands on one, the same as between chambers.
- **Coming back:** pick BACK TO BASE at the end of any chamber.

---

## Rooms and machines

Every room has the same layout: lockers on the far left of the back wall (behind a strip of floor past the top belt, `closetStripDepth`), machines on the right of it, the [workbench and Ama Zing!](#the-workbench-and-ama-zing) against the middle of the left wall, and the [secret door](#the-teleporter-room) in the right wall. Each chamber has its own item's machine:

| Chamber | Machines |
|---|---|
| Base | Backpack, A Count Ant, Lucky Pirate's Foot, Spider Monkey Serum, Spoon, Water bottle (placeholder) |
| 1 | Water bottle |
| 2 | Funnel |
| 3 | Crossing Sign |
| 4 onward (each piece's `everyChamberFrom` in the item table) | Filter Piece, Outlet, Merge Piece and Drain, plus that chamber's own item when it gets one |
| No item yet | One OUT OF ORDER machine |

The liquid for each chamber comes from the [liquid list](#the-liquid-list). The Inspector's **Grime** and **Chamber Number** on the bootstrap are starting values.

---

## Items

### Shop rules
- **One shared bank** (LAB FUNDING, `up_bank`, a `long`). Items are bought once for the whole team; **consumables** (the filter, drain, merge and outlet pieces) are bought one at a time by whoever presses the button. Bought items are saved between sessions, and items bought before a player joins still reach them.
- **The item table** (`Resources/ItemTable.asset`, **Under Pressure → Create Item Table**): every item in one place: its text (name, description, effect, icon), its shop placement (home chamber: 0 = base, n = chamber n; `everyChamberFrom`; `consumable`; `requires`; `refillPrice`; sign text and color) and its **levels**. Each level is a row: a label (the backpack's stage names), the price to reach it, and the item's **stats at that level** (named numbers such as `pieces`, `luck`, `charges`; the keys the game reads are listed in `ItemStats`). A one-off item has one row; an upgradeable one has a row per level, bought again at the same machine for the next row's price. A consumable's one row is the price of each. Its Inspector draws each item's levels as a grid (LV, label, price, a column per stat) with buttons to add rows and stat columns and to fill a price curve. Items or level rows missing from the asset come from the code defaults (`ItemTable.Defaults`). Items that need another item first say so on the machine; each item's `effect` line shows on its details page.
- **Vending machines** are generic, built from the item: a lit sign with the big icon (also on both sides), products on shelves in a real recessed window, a price display with short money ($12.5K, $1.6M, $4.9B), prompts and banners. They're solid, so critters walk around them. **Out-of-order** machines have faded paint, a dead "???" sign, dusty empty shelves and a crooked taped OUT OF ORDER sign; Use gets a thump.
- `enableVendingMachine` turns the shop off.

### The items

The values below are the item table's at the time of writing; the table is the source of truth.

| Item | Where | Price | Stats per level | What it does |
|---|---|---|---|---|
| **Backpack** | Base | $500, then ×5 per level up to LV 10 ($977M) | `pieces` = the level (1–10) | Carry spare pieces. See below. |
| **A Count Ant** (a tiny accountant) | Base | $1,500 | `money bonus` 0.1 | Everything the team earns pays 10% more. |
| **Lucky Pirate's Foot** (just a peg leg) | Base | $2,000 | `luck` 0.5 | Every lucky-break chance is ×(1 + luck). A green **LUCKY!** pops up whenever something only happened thanks to luck. Lucky breaks so far: BONUS x2 pipes and the Crossing Sign's extra crosses. |
| **Spider Monkey Serum** (pink corked vial with a monkey tail) | Base | $1,800; refills $500 | `charges` 4 | A dose lasts the whole chamber: walk into a pipe and you climb or vault it with no jump, and climbing and crawling on top go at walking speed. Once owned, its machine sells refills (everyone back to full). |
| **Spoon** | Base | $2,500 | none | "Pipes aren't real, they can't hurt you." Passive, ON DASH: dashes go through pipes (placed and loose); a dash that would end inside one carries on until clear. |
| **Water bottle** | Chamber 1 (and the base, as a placeholder) | $400 | `charges` 10, `buff seconds` 45, `speed` 1.2, `dashes` 2 | Sips, each player's own. A sip lasts `buff seconds`: walk ×`speed` and dash `dashes` times in a row. **Sipping:** the critter pulls the bottle into its right hand, lifts it, tips its head back for a few glugs and puts it away (about 2 s); you can keep moving. |
| **Funnel** | Chamber 2 (needs the bottle) | $2,500 | none | Stand in the leak when a chamber ends to catch it in your bottle. See [Drinking it](#drinking-it-with-the-funnel). |
| **Crossing Sign** (a crossing guard's STOP paddle) | Chamber 3 | $3,000 | `cross boost` 0.25 | Crosses come down the belt 25% more often: some pieces turn into crosses as they're dealt, and each rides the belt with the paddle held up over it, waving (plus LUCKY! if luck tipped it). |
| **Filter Piece** (consumable) | Chamber 4 onward | $400 each | | Drops straight into the buyer's hands (what you held is dropped). See [Filters](#filters). |
| **Outlet** (consumable) | Chamber 4 onward | $600 each | | Same. See [Pieces](#pieces). |
| **Merge Piece** (consumable) | Chamber 4 onward | $300 each | | Same. See [Pieces](#pieces). |
| **Drain** (consumable) | Chamber 4 onward | $250 each | | Same. See [Pieces](#pieces). |
| **PEX Tubing** (consumable) | Chamber 7 onward | $1,200 each | | A coil, into the buyer's hands. See [Pieces](#pieces). |

### The workbench and Ama Zing!
In every room (`enableWorkbench`), against the middle of the left wall, on the floor outside the belt. The left strip is `workbenchStripWidth` (2.4 m) wide so you can stand at the bench without being on the belt, and the fixed camera frames it. When the room grows, both re-centre on the wall.
- **The layout along the wall**, from the camera end: Ama Zing!, a clear tile, the **IN** rug, the bench, the **OUT** rug. Each rug fills a whole tile, with an open plastic tote against the wall (blue IN, green OUT) that the pieces sit in.
  - **IN tote:** Use with a piece in your hands puts it in (up to `input slots`); empty-handed, Use takes the top one back.
  - **The bench** is only for building: face it, rotate to pick what to make (known recipes, then tune-ups waiting to be fitted; the hologram shows ◄ ► when there's a choice), and **hold Use** to build, with your progress ring (the ghost: one click starts, another or a right click stops). The pieces it needs come out of the IN tote when it finishes; "any" ingredients take whatever is left. With SEMI-AUTO or better, a tap starts it building on its own (tap again to stop); AUTO keeps making the same thing while it has the pieces; DYNAMIC-AUTO moves on to anything it can make.
  - **OUT tote:** finished pieces pile up (up to `output slots`; full = it won't finish); empty-handed, Use takes the oldest.
  - A hologram over the bench shows the chosen recipe, what it needs and makes, how long, IN/OUT counts, what's missing (NEEDS…, OUTPUT FULL) and a progress bar. It all works mid-round, between rounds and at the base. Pieces left in the totes go when the level is rebuilt.
- **Ama Zing!** ("ama zing!", green and cardboard) is the parts kiosk a tile past the IN rug. Use opens its order screen (the inventory panel, without the item buttons): up/down picks, **Use shows the details, Use again orders**, Jump backs out (the ghost can't shop here). The order screen is wider than the inventory and lists, under section headings (the cursor skips them), **UPGRADES**: the bench upgrades (next level and price, or OWNED); and **BLUEPRINTS**: the tune-ups (a blueprint you still make at the bench, so its parts are implied: just the price, AT THE BENCH while one waits to be fitted, OWNED once fitted) and the Ama Zing! Basics recipes in stock (by this chamber, or the deepest reached at the base), listed by the piece they make. Each one's details page has the full story: its stats, and the pieces it takes. Orders come out of LAB FUNDING and arrive as a cardboard box dropping onto the bench:
  - **bench upgrades** apply on delivery;
  - **tune-ups** arrive as a kit: a "FIT …" job appears on the bench, and building it (with its pieces) fits it (FITTED: … LV n). Kits waiting are saved (`up_kit_<id>`);
  - **blueprints** teach the bench the recipe.

### Workbench data
- **Bench upgrades** are items in the item table marked `workbench`: applied to the bench (they never show in anyone's inventory), sold at Ama Zing!. **QUICK HANDS** (`build speed` 1.25× → 3×, four levels), **INPUT TRAY** (`input slots` 4 → 8), **OUTPUT RACK** (`output slots` 2 → 4), **BENCH AUTOMATION** (`automation` 1 SEMI-AUTO, 2 AUTO, 3 DYNAMIC-AUTO). Before any are bought the bench uses `workbenchInputSlots` (3) and `workbenchOutputSlots` (1) from GameConfig (Workbench); `Bench` in `RecipeBook.cs` gives the current values.
- **The recipe book** (`Resources/RecipeBook.asset`, **Under Pressure → Create Recipe Book**): what the bench can make, many-to-many. Each recipe: an `id` (saved), a name, the `output` piece, `ingredients` (so many of each piece), `buildSeconds`, and its blueprint: `known` from the start, or found in the shop from `foundFromChamber` on for `blueprintPrice`. Several recipes can take the same pieces and make different things (you'd pick at the bench), and a piece can have several recipes. Found blueprints are saved (`up_bp_<id>`); `testOwnAllItems` knows them all, and Reset Unlocks and Stats forgets them.
- **Ingredients** are so many of a piece, or **any** piece at all, special pieces included (feed it a filter if you like). Named pieces are taken first, then "any" takes what's left: standard pieces first (the commonest first), then special ones (`Recipes.Use`). So it never eats a piece a named ingredient needs, and a special piece only goes for parts when nothing plainer is in the tote.
- **Where blueprints are sold** (`soldAt`): **Ama Zing!** (the parts terminal next to the bench) sells only the worst recipe for each piece; everything better is a **random shop** find. Special pieces (filter, merge, outlet...) come from their vending machines; the only special-piece recipe so far is PEX's bootleg one at Ama Zing! (better ones are planned for a special-blueprint shop, see HANDOFF).
- **Recipes so far:**

| Recipe | In → out | Time | Blueprint |
|---|---|---|---|
| CROSS | 2 straights + 1 corner → cross | 6 s | known from the start |
| STRAIGHT (AMA ZING! BASICS) | 2 corners + 2 any → straight | 6 s | Ama Zing!, chamber 1+, $400 |
| CORNER (AMA ZING! BASICS) | 2 straights + 2 any → corner | 6 s | Ama Zing!, chamber 1+, $400 |
| CROSS (AMA ZING! BASICS) | 1 corner + 3 any → cross | 8 s | Ama Zing!, chamber 1+, $600 |
| PEX (AMA ZING! BASICS) | 4 any → PEX coil | 10 s | Ama Zing!, chamber 7+, $1,500. The bench starts with 3 input slots, so it needs INPUT TRAY first. |
| CROSS (2 STRAIGHTS) | 2 straights → cross | 4 s | random shop, chamber 2+, $1,500 |
| CROSS (CORNER BRIDGE) | 1 straight + 1 corner → cross | 4 s | random shop, chamber 3+, $2,000 |

- **Craft looks (cosmetic only):** every recipe has a `craft` tier and the pieces it makes carry that look wherever they go (belt pieces are Factory, plain). **Bootleg** (Ama Zing! Basics): dark duct-tape bands at crooked angles, rust patches, a hose clamp, rusty or copper flange rings. **Handmade** (the starting recipe): a slightly wobbly weld bead along the top, weld rings at the flanges, a hand-painted orange stripe a little off centre. **Artisan** (random-shop finds): polished silver trim rings with copper inlays, silver flange rings, a maker's mark on the base plate. Each piece is rigged a little differently. The decorations sit on the tube (its own surface shows the liquid) and go with a channel when it bursts (`PipeCraft`). **Under Pressure → Debug → Craft Showcase** (in Play mode) lays out every look on the board.
- **Special-pipe tune-ups** (items marked `workbench`, ordered from Ama Zing!, fitted at the bench): a level can take **pieces as well as money** (`ingredients` on its row; the grid shows them in a "+ pieces" column, and "Edit pieces per level" edits them). FILTER TUNE-UP LV1 PLEATED CARTRIDGE ($500 + 2 any): filtered streams pay +25% (`pay bonus`). OUTLET TUNE-UP LV1 BULK RATE ($800 + 2 any): outlets pay 25% more and charge 25% less (`rate bonus`). MERGE TUNE-UP LV1 AUTO-MIX ($400 + 2 any): a mix changes every stream that came out of the merge at once, instead of following on behind (`auto mix`). They take effect once fitted at the bench. None of them speed up filters, which are slow on purpose.

### Backpack
- **Only its button touches it:** owning a backpack changes nothing about Use (grabbing, placing, buying all work exactly as without one). Pieces go in and come out only with the backpack's item button.
- **Its button:** holding a piece, stow it (it shrinks and flies onto your back); holding a piece with the pack full, **swap** it for the top piece (the last one put in); empty-handed, take the top one out.
- **Buying a piece** (filter, drain…) with something in your hands drops what you held, as it does without a backpack.
- **Looks:** LV1 camping backpack, LV2 adds a fanny pack. From LV3 it's a white lab **hover rig**: a back plate with an arm down to a glowing emitter, spare pieces floating in a soft blue beam behind you starting by your legs (two columns once it holds more than 4). Later levels add twin emitters, orange safety trim, fins and a halo. It rides with your body (jumps, tips forward when you crawl). Stage names, each with a banner: BACKPACK, FANNY PACK ATTACHMENT, HOVER RIG, TALLER BEAM, TWIN EMITTERS, SAFETY TRIM, STABILIZER FINS, OVERCLOCKED BEAM, EXPERIMENTAL FIELD, HALO TOWER.

### Inventory and item buttons
- **Item buttons:** press an item's button any time to use it. Items you own without a button get put on a free one automatically. Passive items show a label (ALWAYS ON, ON DASH, ON SPILL) instead of a button.
- **Inventory panel:** a big screen-space panel pinned above your critter, readable at any camera distance. While it's open your critter stands still.
  - Up/down picks an item (▲▼ show with 2+ items); each row shows the icon and charges.
  - The highlighted row shows `[E] ›`: Use flips to that item's **details page** (big icon, description, effect, charges, button). Use or Jump goes back.
  - The **button bar** has one slot per item button, showing what's on it with the button glyph underneath. Press an item button to put the highlighted item there (it swaps if it was elsewhere). If the highlighted item isn't on a button, the empty slots pulse.
  - The inventory button (`Tab ×` in the corner) or Jump closes it.
  - Size: `inventoryWidth`, `inventoryRowHeight`, `inventoryTextScale`, `inventoryPadding`, `inventoryOpacity` (live in Play mode).
- **Glyphs:** `Resources/Icons` holds blank input glyphs (key cap, wide key cap, trigger, bumper, face button in Xbox colors, pill) that the game writes the key's name on, plus the item icons (bottle, backpack, ant, peg leg, STOP paddle, funnel, filter, drain, merge, outlet, serum, spoon, PEX coil) and the NEW! badge. They're rendered in Blender by `CharacterFactory~/icons.py`.

### Testing toggles
`testOwnAllItems` (the team owns every item at level 1+ without buying; bottles start empty), `unlockAllCosmetics`, `resetUnlocksOnPlay`.

---

## Lockers, colors and unlocks

### Lockers
One locker per player in every room, on the far left of the back wall, with the player's color on the header, door posts and lamp ("P1 LOCKER"). A locker stays grey and dim until someone joins in that slot. Each player appears in front of their own locker. Lockers work any time (mid-flow, between rounds, while others charge a teleporter), and only for their owner.
- **Use:** walk onto the hazard plate in front of the door and press Use. You drop what you're holding and hop inside. Up/down picks a row; left/right (or either rotate key) changes it live; Use or Jump steps back out. The panel docks along the bottom of the screen, one column per player (up to 9 rows).
- **Rows:** PLAYER (player color), SPECIES, SIZE, COLOR (body), HAT, TORSO, (ARMS), (LEGS), FEET. ARMS and LEGS appear only once something in them is unlocked.
- **Each row plays a show:**
  - **Species and size (the Bio-Reactor):** YETI, SKELETON, CHIHUAHUA, SLIME, or SHARC once unlocked, each SMALL, MEDIUM or LARGE. A glass tube rises from under the floor grate, floods with this chamber's liquid, swaps your body when full, then drains. You can cycle as fast as you like: the row's value changes on every press, and each press restarts the flood with the latest pick.
  - **Body color (the Spray Booth):** four nozzles blast you with the new color. Your floor ring keeps your player color, so you can always find yourself.
  - **Outfit (the Wardrobe):** a puff. Hats: baseball cap, cowboy hat, sombrero, shower cap. Torso: lab coat, flannel shirt, biker jacket. Feet: clown shoes, sneakers, military boots.
- **Saved looks:** per player slot (`pd_look0`…`pd_look3`), so P2 comes back as P2.
- **Config (Lockers):** `enableLockers`; `closetStripDepth`. With lockers off the room goes back to its old depth. (The separate Bio-Reactor, Spray Booth and Wardrobe closets are still in `Closet`, but no room builds them.)

### Colors: one list
- **`CritterLook.Colors`**, 25 entries shared by bodies and player colors (a MINT body and a MINT ring are the same mint): SKY, BUBBLEGUM, TANGERINE, LILAC, MINT, LEMON, CRIMSON, TEAL, MOSS, COCOA, SNOW, CHARCOAL, LIME, CHERRY, HONEY, GOLD, GUNMETAL, CONCRETE, ASH, TOXIC, HAZMAT, BLEACH, CHROME, IRIDESCENT, BLACKLIGHT.
- **Player colors:** each entry's `player` flag. Dark, muted, grey, white and special ones (CRIMSON, MOSS, COCOA, CHARCOAL, GUNMETAL, CONCRETE, ASH, BLEACH, CHROME, IRIDESCENT, BLACKLIGHT) are excluded so the floor ring and HUD stay visible. Colors other players hold are skipped. Your pick changes your floor ring, the HUD, your panels and your locker, and is remembered for your slot (if someone else has it by then, you get your default or the first free one).
- **Finishes (`CritterLook.Finish`):** GOLD, GUNMETAL and CHROME are metal; TOXIC glows neon green and BLACKLIGHT violet-white like under a UV lamp; IRIDESCENT shimmers through the rainbow, faster while you move (a whole-body hue shift, not a thin-film shader); HAZMAT is glossy.
- **Add new colors at the end of the list**, because saves store the index.

### Unlocks (earned cosmetics)
Cosmetics are earned or found, never bought. Locked items are skipped in the locker until earned. Personal unlocks belong to a player slot.

| Unlock | How | Where |
|---|---|---|
| Shower cap | Be standing in the spray when clean water leaks out, `unlockShowerCapSprays` (1) time | Locker, hat |
| Swim trunks | Get sprayed like that `unlockSwimTrunksSprays` (10) times | Locker, legs |
| Arm floaties | Hop over a pipe full of clean water `unlockFloatiesWaterHops` (10) times (the same pipe counts every time) | Locker, arms |
| **SHARC** | The whole team fills `unlockSharcCleanPipes` (1,000) pipes with clean water, all-time | Locker, species |

"Clean water" is any liquid whose name contains WATER. `sprayReach` (2.2 m) sets how far a leak's spray reaches.

**After an unlock:** a banner (about 3 s), a fanfare and confetti; a `NEW!  P1  unlocked SHOWER CAP (YOUR LOCKER)` line at the top of the monitor's PERFORMANCE NOTES (added straight away if the results are already up); a small gold hologram with NEW! and confetti over that player's locker until they've been inside; and in the locker, a gold starburst NEW! sticker on every row with something new (its label turns gold). Land on the new item itself and the sticker grows, wobbles and bursts confetti.

**Team stats** are saved too (e.g. `pipebursts`, clean pipes filled).

---

## Characters

- **Species:** Yeti, Skeleton, Chihuahua, Slime and Sharc, each at S/M/L. Character direction: PlateUp / Gang Beasts vacant faces with deadpan dot eyes; monsters have puppy-type charm, not blush; slim bodies and big heads, except the large size.
  - **Skeleton:** the bones take your body color, the teeth stay white, and the eyes are little glowing dots deep in the sockets.
  - **Sharc:** an upright chubby shark on stubby legs, tail flopped on the floor. The top takes your body color; belly, chin and soles stay white. A wide grin of little triangle teeth, beady eyes, gills and a dorsal fin.
  - **Slime:** a see-through half-dome of goo in your body color, with dot eyes, goo-blob hands and bubbles inside. The hat sits on top; shirts, trunks and shoes float inside. It squashes along instead of walking and leaves goo blobs that shrink away after about 5 s.
  - **Chihuahua:** a Chihuahua's head on the human test-subject body. The jumpsuit takes your body color; fur, muzzle and ears keep their colors.
- **Character Factory** (`CharacterFactory~/`, Unity ignores it): Python + headless Blender `bpy` 5.3, Cycles CPU renders. Exports to `Resources/Characters/<Species>_S/M/L.fbx`.

  | Script | What it makes |
  |---|---|
  | `python export.py` | the FBX models |
  | `python render.py` | preview renders |
  | `python icons.py <out_dir>` | all icons |
  | `python icons.py badge` / `filter` / `drain` / `merge` / `outlet` / `new` / `backpack` | single icons |

- **Part contract** (what Unity looks for): `Body` with `Head` under it (a mesh, or an empty for the slime); `Eye_L`/`Eye_R` under the Head; `Anchor_Hat` (some species also make an `Anchor_Torso`, which the game doesn't read); `Arm_L/R` (pivot at the shoulder) and `Hand_L/R`; `Leg_L/R` (pivot at the hip) with `Shoe_L/R` under them.
- **Material contract:** `Tint` / `TintShade` take the body color; `Slime` is a transparent tint and marks the model as a blob; `Glow` is emissive; `Pupil`; anything else keeps its own color.
- **Runtime rig (`PlayerRig`):** loads the FBX, turns it upright and facing forward whatever axes it used, and puts the feet on the floor. It animates each part in code: eyes blink, drift and track whatever you're about to grab, the head shakes, the body squashes and bobs, hands float and carry at chest height, arms aim at the hands, legs swing from the hip. Critters cheer on loops and goals and droop when the liquid spills. Hats, shirts, trunks, floaties and shoes are fitted to the measured body; the floor ring and collider grow with the size.

---

## HUD, holograms and menus

### Where the info lives
- **Spout hologram:** projected above the dispenser, always facing the camera. During the countdown, a big number (red for the last 5 s) over the liquid's name in its own color; while it flows, the name takes the big line; during panic, "LEAK IN 3!". A small line under both shows the flow speed and the pay per pipe. `spoutHologramScale` (1.15) sizes it (it grows upward from its bottom edge). It flickers and shimmers more with grime.
- **Pipes goal (top-right):** "3 / 8 PIPES" with a fill bar, gold at the goal ("PIPES GOAL!"). Hidden at the base.
- **Money hologram (top-left):** in the spout hologram's style, with **EARNINGS** (this round) and **LAB FUNDING** (the bank); at the base only LAB FUNDING. Both count digit by digit with an NES-style tick. If counting one at a time would take longer than `moneyCountMaxSeconds` (2.5 s), each step grows by `moneyCountRamp` (×1.18) so big amounts speed up and the tick climbs in pitch; spending counts down with a lower tick. On a win earnings drain into LAB FUNDING; on a spill they turn red and read FORFEITED. `moneyTickSound`, `moneyTickVolume`, `moneyTicksPerSecond` (30) are under Feel & sound. Amounts of $1 billion and up are shortened ($1.25B, $3.40T … up to Qi).
- **Player list (top-left, under the money):** one player per line in slot order (P1, P2…) with their scheme, and a faint "P2 JOIN" on the next free line.
- **Bottom-left:** "Esc / Start menu · controls". Bottom-right: the build version.
- **Back-wall monitor:** during a round a live status board (status, distance, loops, earnings, flow and belt speed, wasted pieces, subjects joined, lab funding, how to join); between rounds the results.
- **Big centre text** only appears before anyone joins and between rounds.
- **Screen-space overlay:** locker panels, the valve guide, the inventory, banners and UI confetti.
- **Filter outlet labels:** see [Filters](#filters).

### Pause menu
**Esc / Start** opens a framed panel: **Resume** (selected by default; Esc or Start again also resumes), **Controls**, **Settings**, **Players**, **Restart Chamber** (R / Select also restarts from the pause screen) and **Quit Game**.
- **Navigating:** stick, D-pad, WASD or arrows move; A, Start, Space, Enter or a click confirms; B, Esc or Backspace goes back.
- **Controls:** one scrolling list (keyboard, then controller) with aligned columns.
- **Settings:** display mode (borderless, fullscreen, windowed), resolution, V-Sync, anti-aliasing (off, FXAA, SMAA), render scale, master and music volume, screen shake, and camera (Fixed or Follow; see [Camera](#camera)). Left/right or the `<` / `>` buttons change a value; volumes and shake also have a draggable bar. Saved between sessions. Render scale only applies in builds (so it can't change the project's URP asset in the editor).
- **Players:** lists everyone; picking one makes them leave (they poof with confetti, drop what they're holding, and their slot and device are free again). It opens on the player whose controller opened the menu. Removing the last player closes the menu.

### Camera
`gameplayCameraPitch` (48) and `gameplayCameraZoom` (0.85; 1 = fit the room, higher = closer) set the round camera. Between rounds the follow-cam fits every player in frame and zooms out as they spread, tilting from `intermissionCameraPitch` (27, flatter, showing the wall) when the group is at the back to `intermissionCameraPitchFront` (20.1) at the front; `intermissionCameraZoom` (0.598) scales it. All four update live.

The **Camera** setting (Settings page, saved as `up_followcam`) picks the round camera: **Fixed** (default, the whole room) or **Follow**, which uses the between-rounds follow-cam during rounds too. Switching takes effect straight away.

---

## Look and feel

- **Style (on the UnderPressure Bootstrap object):** **Grime** (0–1): 0 is a pristine white test chamber; 1 is rusted, stained and flickering, with missing or crooked wall panels, cracked observation glass, fog, film grain, chromatic aberration and a warmer, dimmer light. **Chamber Number** sets the big segment-display number on the wall. **Decor Seed** keeps the stains and broken panels the same on every restart. In play, grime comes from the chamber (`grimePerChamber`).
- **Environment characters:** the dispenser's single red eye (follows the nearest player, glows hotter as the countdown runs out) and eyes that occasionally appear behind the observation window.
- **Feel kit:** spring squash and stretch on everything, hit-stop (`hitStop`), trauma-based camera shake (`screenShakeScale`), FOV punches, slow-mo on the spill, cartoon particles, bloom on the glowing liquid, cartoon debris (`Tossed`), and code-synthesized sound effects (`sfxVolume`; the clips are public fields on `Sfx`, so real clips can be assigned).

---

## Music

Two modes, picked by `musicRealAudio`.

### Synth (built in code)
An original 80s-arcade loop with synced layers:
- **Groove** (bass, arpeggios, drums) plays all the time.
- **Lead and harmony** ride one envelope: they creep in over the countdown's last 8 seconds (to half volume) and play fully while the liquid flows. `musicLeadVolume` and `musicHarmonyVolume` are their mix levels (the harmony is a third below the melody on its second time round).
- **Spill:** the music tape-stops. **Off the clock** it comes back as just the groove.
- **Pitch and tempo:** `musicPitchSemitones` (-3) and `musicSpeed` (0.84) regenerate the music with transposed notes and a new tempo (drums keep their pitch), in place, once the slider stops moving.

### Recorded stems
A **stem** is one instrument's part of a song as its own file; played together in sync they make the full mix. Songs live in `Resources/Songs/<musicSong>` (`ohno` now; `Overflow` too). Files are named `layer_variant` (`drums_008`, `bass_005`, `synth_012`, `vocals_003`…); files without an underscore (full mixes) are ignored and unloaded, and every stem in a song must be the same length.
- **One variant per layer at a time:** clips load as headers only. Shortly before the loop comes round, each layer that re-rolls picks its next variant and loads it in the background; at the loop point it starts and every playing stem is re-seeked to the same sample in the same frame, and the old one unloads. Memory stays at about one clip per layer however many variants a song has. A variant that hasn't loaded in time is logged, and that layer repeats its current one.
- **Variants:** layers in `musicStemFixedLayers` (drums) are picked once; every other layer picks a new variant each time the loop comes round, with a ~40 ms crossfade. Picks work like a shuffled deck: every allowed variant plays once before any repeats, never the same twice in a row.
- **The Song asset** (`Resources/Songs/<song>/Song.asset`, *Create → Under Pressure → Song*; its **Scan Folder** button adds the folder's stems) sets when each variant may play: `minGrime` and `maxGrime`, and a `weight` (0 = never). This uses the **music grime**, which goes by chamber (the deepest reached, at the base), not the lab's look: `musicGrimePerChamber` (0.1, so chamber 11 is full grime). No Song asset = every variant is always allowed.
- **Lead** (`musicStemLeadLayers`, vocals): with `musicStemLeadInChambers` off (default) they're silent in chamber rounds and play only off the clock and at the base; on, they follow the synth lead's envelope. `musicStemLeadOn` off drops them entirely (not even loaded). `musicLeadVolume` is their level.
- **Flow layers** (`musicStemFlowLayers`, synth): the build-up. Silent at the base and off the clock, they creep in over the last `musicStemFlowInSeconds` (8) of the countdown, play fully while the liquid flows, and drop out for panic.
- **Everything else** (drums, bass) always plays, except during panic.
- **Changing the song or layer settings** in Play mode reloads the stems (the song restarts).
- With the riser off, the panic alarm loop is the synth one; `musicPitchSemitones`, `musicSpeed` and `musicHarmonyVolume` only apply to the synth.

| Moment | Drums + bass | Flow layers (synth) | Lead (vocals) |
|---|---|---|---|
| Base | on | off | on |
| Countdown | on | creeping in over the last 8 s | off |
| Flowing | on | full | off |
| Near a spill | ducked + muffled under the riser (or the alarm loop, riser off) | same | off |
| Spill | tape stop | tape stop | off |
| Off the clock | on | off | on |

### Tension riser
With `musicPanicRiser` on (default), the music never swaps out for panic. Instead, as the [time to spill](#the-flow) drops under `musicRiserSeconds` (20 s):
- **The riser:** pipes building up pressure, generated live (`PanicRiser`). 12 hollow pulse voices start as a low, drifting rumble (60-120 Hz) and, as the spill gets closer, rise while converging on a tense, unresolved minor chord (a minor 9th with an 11th rubbing against it) on `musicRiserRootNote` (57 = A3). A resonant filter opens and its resonance climbs until it whistles like a kettle, and the voices bubble harder as they boil. It never holds: at the spill it cuts into a **splash** (spray sweeping from a hiss to a slosh, a thump, rising bubble blips), sized by how high the tension got. Laying pipe lowers the tension, so it sinks back toward the rumble. It's its own piece, not tied to the song's key. `musicRiserVolume` (0.6).
- **The music** keeps playing underneath, ducked toward `musicPanicDuck` (0.5) and muffled by a low-pass (`musicPanicMuffle` 0.6, like your ears under pressure).
- **Heartbeat** (`musicHeartbeat`): a lub-dub on every pipe the liquid fills, two per pipe when pipes take longer than `musicHeartbeatSplitSeconds` (1.5 s), louder and a touch higher as the tension rises (`musicHeartbeatVolume` 0.8).
- `musicPanicRiser` off brings back the old behavior: at panic the music cuts to the alarm loop (below).

### Shared by both
- **Alarm loop** (riser off): at panic the music cuts to a faster, original alarm loop (`musicPanicVolume` 1.4) with its own pitch and tempo.
- **Tempo follows the valve:** `musicTempoFollowsFlow` (0.3), so 3× flow plays at about 1.6× (1 = exactly the flow speed, 0 = off). Changes start gently and accelerate, so big jumps land in about a second. With stems this is pitch-based, so it raises the pitch too.
- **Worn VHS:** grime wobbles the pitch and adds hiss, crackle, skips, dropouts and tracking warbles; `musicVhsAmount` scales it.
- **Volume:** `musicVolume` overall (plus the music volume in Settings).

---

## Code map

```
Assets/UnderPressure/
├─ Scripts/
│  ├─ Core/     Game (service locator), GameBootstrap (rooms, base vs chamber, layout, spawns, machines),
│  │            GameManager (rounds, money, loops, spills, teleporters + their room's layout, base mode, funnel catch),
│  │            GameConfig, SongDef (a song's variant rules),
│  │            Items (shop), Progress (unlocks, stats, deepest chamber), ReadyPad (teleporters + elevator),
│  │            Cash (money formatting), BuildInfo (version), Mats/Prims (runtime art), Dir (grid directions + layers)
│  ├─ Board/    GridBoard (tiles, occupancy, BFS connectivity), Spout, SpoutHologram
│  ├─ Pipes/    PexPiece (a PEX piece's stages: coil, half-laid run, laid), PexTube (its model: rope sim, fittings, coil, leash),
│  │            PexGeometry (where tubes cross pipes), PexShowcase (debug layout),
│  │            PipeBuilder (procedural geometry & channel paths, the filter T + canister), PipeCraft (craft looks), PipePiece (states,
│  │            fill, latch visuals, bursts, shatter), TornEnd (burst petals), GlassShatter (stump + shards)
│  ├─ Conveyor/ Conveyor (belt, spawn bag, Crossing Sign, pit + railing), BeltLever, DecorBelt (rideable scenery belts)
│  ├─ Flow/     FlowController (multi-stream flow, filters, loops, look-ahead walkers, bursts),
│  │            LiquidGrade (what a stream is: liquid links, + chains, colors, pay)
│  ├─ Player/   PlayerController (movement, climb, interaction, locker mode, sips, ghost mode, bench + Ama Zing! use), PlayerRig (FBX
│  │            loading + part animation, the ghost wisp, Iridescent), PlayerBackpack, PlayerInputs (per-device action maps),
│  │            JoinManager (slots, player colors, join/leave), CritterLook (colors, finishes, looks + save),
│  │            Closet (lockers), Accessories, VendingMachine, Workbench (+ Kits), AmaZingTerminal, ArrivalPad, NewBadge, PlacementPreview, SlimeTrail
│  ├─ UI/       Hud (roster, pipes goal, panels, NEW! stickers, UI confetti), HoloMoney, InventoryPanel,
│  │            Glyphs (+ KeyGlyph), FloatingTag, OutletLabel, OutletDisplay (the outlet's hologram), PauseMenu, GameSettings
│  ├─ Style/    ChamberBuilder (room, walls, doorways, decor, Flicker, Watcher), SecretDoor (door, EXIT sign,
│  │            teleporter room), Theme (grime, liquids), WallMonitor
│  └─ Juice/    Juice (hit-stop, slow-mo, tweens, Springy), CameraRig (shake, follow-cam), Fx (particles), Popups (+ Banner),
│               Sfx (synthesized audio), Music (synth + stems, ducking), PanicRiser (live tension synth),
│               CharredRemains, SlimePuddle, SlimeCrawler (the angry slime in the pipes), Tossed (debris), GrimeOverlay (work in progress: see HANDOFF)
├─ Editor/      UnderPressureMenu, UnderPressureBuild (shader keep-alive), UnderPressureIconImport
├─ Resources/   Characters/ (5 species × S/M/L FBX), Icons/ (glyphs, items, badge), Songs/ (music stems),
│               UnderPressureShaderKeep/
├─ CharacterFactory~/  cf.py helpers + one script per species, export.py, render.py, icons.py
├─ Scenes/      the bootstrap scene
└─ GameConfig.asset
```

- **Swapping in real art later:** `PipeBuilder.Build` and `PlayerRig.Build` are the only places that create piece and critter visuals. Replace them with prefab instantiation and keep the same transforms (`clamps`, `staples`, channel `segments`).
- **The ghost** is a mode of `PlayerController` (`IsGhost`, the `Mouse` control scheme), not a separate class: it shares all the targeting and interaction code and only swaps movement (`GhostMove`), input and its body (`PlayerRig.BuildGhost`).
- **Co-op:** `JoinManager` (on the bootstrap object) watches for join presses and keeps the list of joined slots. Each player gets a `PlayerInputs` map locked to its device or keyboard half, its own placement preview and progress ring, and a player color.

---

## Known limits

- The placeholder geometry is primitive-based (hundreds of small renderers). Fine for prototyping; real meshes will batch better.
- Stems: only one variant per layer is loaded at a time, but every variant gets an AudioSource, and everything in `Resources/Songs` ships in builds, including unused full mixes and songs not in use.
- Valve tempo on stems is pitch-based, so fast flow sounds chipmunky.
