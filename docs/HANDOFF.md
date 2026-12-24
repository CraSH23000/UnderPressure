# Under Pressure: hand-off notes

How we work, the decisions that stand, what's still to build, and what to check in playtests. How the built game works is in [GAME.md](GAME.md); controls and build steps are in the [root README](../README.md).

---

## 1. How we work

- **Roles:** Claude writes the code; the user tests in Unity, sends screenshots and feedback, and commits.
- **Repo:** this git repo is the Unity project (`Assets/UnderPressure` holds everything game-specific). Character models and icons are in Git LFS.
- **Unity CLI (`unity`, v1.0.1, `%LOCALAPPDATA%\Unity\bin`):** drives the open Editor through the `com.unity.pipeline` package (in `Packages/manifest.json`). With the Editor open on this project:
  - `unity status`: is it connected (state `ready`).
  - `unity recompile .`: compiles in the real Editor and lists errors and warnings. This is the compile check now.
  - `unity cmd editor.playmode start` / `stop`, `unity cmd console get` (and `console clear`), `unity cmd capture game_view --output-path <png>`, `unity cmd runtime simulate_key --key Space`: a smoke test (enter Play, read the console, screenshot, press keys to join and play).
  - `unity cmd editor invoke_menu --path "Under Pressure/Create Item Table"` runs a menu item.
  - `unity cmd --detail compact` lists everything else (assets, components, builds, profiler).
  - **Don't use `capture editor_window`:** it crashed the Editor (D3D12 `GrabIntoRenderTexture`, 2026-12-01). `capture game_view` is fine.
  - **Don't use `runtime simulate_key`:** it forces an input update outside the frame, so the game's `wasPressedThisFrame` never sees the press. Use the driver instead.
- **Driving Play mode (built 2026-12-01):** `AgentScripts/Sim.cs` (outside Assets/, never imported) queues key events the normal way: `unity cmd script run --file AgentScripts/Sim.cs --entry Sim.Down --args '["Space"]'` (then `Sim.Up`), `Sim.ReleaseAll`, `Sim.Teleport` (`"x,z"`, moves P1 with ShiftBy, since each CLI call takes about a second and walking overshoots), `Sim.Players` (where everyone is and what they hold). `unity cmd script eval --code '…'` reads or sets game state (e.g. stock the bench's IN tote, read its counts). `Editor/AutomationInput.cs` sends all input to the Game view and ignores focus, for this Editor only (toggle: **Under Pressure → Debug → Input Always Goes To Game**). First end-to-end test: join, build a cross at the bench, take it from the OUT tote (it came out Handmade). `AgentScripts/PexE2E.cs` lays out test pipes, hands P1 a PEX coil, starts the liquid and reports what's filled and the loop count (how PEX was checked).
- **Close-up screenshots:** `AgentScripts/Shot.cs` renders from a temporary camera: `unity cmd script run --file AgentScripts/Shot.cs --entry Shot.At --args '["x,y,z", "tx,ty,tz", "C:/out.png"]'` (from, look-at, file). `ShotState.Playing` says whether Play mode is really running. **Gotcha:** `editor.playmode start` straight after a recompile is sometimes ignored, and with domain reload off `Game.Board` survives from the last session, so check `ShotState.Playing` (it also checks `Application.isPlaying`) and start again if needed.
- **Unit tests (EditMode, NUnit):** `Assets/UnderPressure/Editor/Tests/` (in the predefined Editor assembly so they can see the game code; `com.unity.test-framework` 1.8.0 is in the manifest). Run them in the open Editor: `unity cmd test run --filter UnderPressure.Tests`. `TestConfig.Use()` gives tests a copy of the real GameConfig with testing toggles off and saved purchases set aside (`Restore()` puts them back). 39 tests: merge mixing, outlet prices (and the tune-up), the item table (ids, levels, backpack curve, prices, stats only once bought, bench upgrades kept out of the inventory, the bench baseline), recipes (named pieces first, "any" never takes named pieces and takes special pieces only after standard ones, the starting cross, Ama Zing! only sells bootleg) and PEX (where tubes cross pipes, its item and recipe). **Rule:** anything that isn't purely feel, fun or looks gets a test with the change. Next to cover: the flow itself (spills, simultaneous spills, drains, merges and the mix boundary, outlets and the slime trigger), which needs a board: either PlayMode tests or a small headless board fixture.
  - Set `UNITY_NO_BANNER=1 UNITY_NON_INTERACTIVE=1 UNITY_NO_PAGER=1` for scripted use.
  - Fallback when the Editor isn't open: Unity's bundled Roslyn against the Unity assemblies (`Editor/Data/Managed/UnityEngine/*.dll`, `Library/ScriptAssemblies/*.dll` minus Assembly-CSharp, NetStandard 2.1), compile-only.
  - Smoke tests catch crashes and errors; the user's playtests are still the real test of how it plays.
- **Config first:** every tunable goes in `GameConfig`, grouped by category (not by version), with a tooltip. Avoid hard-coding content names (songs, layers, liquids): read them from data so more can be added without code changes.
- **Docs:**
  - [GAME.md](GAME.md): how everything that's built works, with its config settings. Update it in the same change as the feature.
  - This file: plans and notes. When a to-do is built, move it to GAME.md (described once) and delete it here.
  - [README.md](../README.md): the front door (play, controls, build, release). Controls live only there.
  - Nothing is described in two places; link instead.

### Standing design decisions

- **One shared bank** ("lab funding") for the team, saved between sessions.
- **Cosmetics** are earned or found, never bought. **Shop items** use the bank and are bought once for the whole team. **Consumables** (the filter piece) are bought one at a time by whoever presses the button.
- Lockers are usable any time. The identity floor ring isn't a cosmetic: it's the **player color**.
- **Character direction:** PlateUp / Gang Beasts vacant faces with deadpan dot eyes; monsters have puppy-type charm, not blush; slim bodies and big heads, except the large size; three sizes per species, and cosmetics fit all three. Humans are parked (uncanny valley); their body and jumpsuit are reused for the Chihuahua.
- **Items on the critter:** wild passive items don't necessarily show on the critter (Haste-style), so there's no visual clutter at 50 items.
- **Absurd numbers are welcome:** Balatro-style shenanigans like 1000% luck and 1000% money are the intended late game, which is why prices scale exponentially.
- **Filters always pay**, whichever way they take a stream (it's a risk), and pay more the further the result is from water.
- **Camera:** fixed by default, framing the whole board (the route is the puzzle). A **Follow** option in Settings uses the between-rounds follow-cam during rounds too, for anyone who prefers it; fixed stays the default and the design target.
- **US spelling:** "color", not "colour", everywhere.

### Calls made along the way (easy to change)

| Topic | What it does | Where to change it |
|---|---|---|
| Removing an unconnected piece | A quick 0.35 s hold, so a tap doesn't remove it by accident | `GameConfig.unboltSeconds` |
| Swap | A hold, not a tap. The old piece is ejected as a loose floor piece. | `PlayerController.CompleteHold` |
| Movement while unscrewing | Locked in place (you're committed) | `PlayerController.Update` |
| Rotating placed pieces | Not allowed. Only the piece you're carrying rotates. | — |
| Loop bonus timing | Paid the moment the liquid crosses the centre of the cross | `FlowController` |
| Kicking players | Anyone can make anyone leave from the pause menu's Players page (fine for couch play) | `PauseMenu.BuildPlayers` |

---

## 2. In progress: grime rings (spills change the lab's grime)

Interrupted mid-work by a power cut; **uncommitted and not yet playtested.** The idea: grime stops being a fixed number per chamber and becomes a running value that spills push up or down. Spill something clean and a bright ring washes the grime back from where it landed; spill something filthy and a murky ring rolls out instead.

**What's written so far:**
- **`GameConfig` → each liquid's `spillGrime`:** how much spilling it changes the grime (negative cleans). The asset has DIRTY WATER +0.03, SLIME +0.05, TOXIC SLIME +0.08, IRRADIATED +0.1, VOID +0.12, ??? +0.12, ANTIMATTER +0.15; FILTERED −0.1, PROTOMATTER −0.1, PURE −0.2, DEIONIZED −0.4, ULTRAPURE −0.6 (about three chambers' worth back); WATER 0. Each `+` step adds half again.
- **`LiquidGrade.SpillGrime`:** a stream's value (its entry's `spillGrime` × the `+` steps; generic water without an entry: −0.1 per filter pass if clean, +0.05 if not).
- **`GameManager` (on the spill, chambers only, not the base):** `GameBootstrap.AddGrime(SpillGrade.SpillGrime)`, then `GrimeOverlay.I.Ring(spill point, what actually changed, what was asked for)`.
- **`GameBootstrap`:** `CurrentGrime` is now a running value. `AddGrime` clamps it to 0–1 and returns the real change. `GoToChamber` adds `grimePerChamber` per chamber *on top of wherever spills left it* when going forward, so cleaning carries over, and restarts from that chamber's own grime (`GrimeFor`) when going back. The base now uses the current running grime (`Theme.Apply(CurrentGrime)`), not the deepest chamber's (the `GoToBase` comment still says the old thing). Creates the overlay and calls `Snap` on every level build.
- **`Juice/GrimeOverlay.cs` + `Resources/UnderPressureShaders/GrimeOverlay.shader`** (both untracked): a full-screen film on a screen-space canvas under the HUD (sorting order 50). Each pixel is projected onto the floor, so the film and rings stick to the world as the camera moves. Film = settled level + each active ring's change inside its radius + a transient exaggeration trailing the wavefront (stronger than the real change, easing back to it). Clean rings wash out with a bright edge; grime rings roll in murk with a dark edge. Up to 8 rings (`MaxRings`, must match the shader's `MAX_RINGS`); rings expand at 9 units/s on unscaled time (the spill slow-mo doesn't slow them) and fold into the settled level once they've crossed the whole view. Tuning is in constants (`RingSpeed`, `EdgeWidth`, `TrailLength`) and shader properties (`_FilmColor`, `_MurkColor`, `_CleanGlow`, `_MaxAlpha` 0.3, `_Smudge`).
- **Debug keys** (editor and development builds): **F9** = clean ring at the mouse, **F10** = grime ring at the mouse (±0.3, applied to the real grime too, and logged).

**Still to do / check:**
- **Does it compile and run?** First thing: open Unity, check the Console, press F9/F10 in a chamber.
- **Check it in a player build:** the shader sits in `Resources/UnderPressureShaders` (like `LiquidPattern`), so it ships; if it's missing or unsupported the overlay logs a warning and turns itself off.
- **The room itself doesn't change until the next level build:** `Theme`, the stains, missing panels, flicker and fog are baked when the level is built, so after a spill only the film shows the new level; the room catches up on the next restart or chamber. Decide whether that's fine (the film *is* the live grime) or whether some of `Theme` should update live.
- **Running grime isn't saved:** a new session starts from the Inspector's grime again. Decide whether it belongs in the save (`up_` key) with the deepest chamber.
- **The base:** spills there don't change grime (on purpose, it's practice?), but the base now shows whatever the last chamber left. Confirm that's wanted, then fix the `GoToBase` comment and GAME.md's base "Grime" line.
- **Balance:** a single ULTRAPURE spill undoes three chambers. Check the numbers feel right against `grimePerChamber` (0.2), and whether the music's separate `musicGrimePerChamber` should follow the running grime too.
- **When it's done:** describe it in GAME.md (Look and feel, Liquids, the base) and delete this section.

## 2b. In progress: the room grows with the players (up to 8)

Experimental, behind `GameConfig.roomGrowsWithPlayers` (off = everything as before). The goal: drop-in joins physically stretch the room, one locker built per player, up to 8 players.

**Decided:**
- **Square growth:** the board is `growBaseSize` (6) square for one player, +1 column and +1 row per player (9×9 for 4, 13×13 for 8). The dynamic (follow) camera helps with the size.
- **Top-left stays put:** columns are added on the right and rows at the bottom, so the spout, pit, lever, back wall and lockers never move. Rows below the first get negative indices (`GridBoard.MinRow`), so every existing cell keeps its index and place. With the flag, `spoutCell` counts from the top-left.
- **The player count sets the size** (no per-chamber base size for now).
- **Mid-flow growth is wanted**, to see what it looks like.

**Phase 1 (built, playtested):** the size and lockers come from the player count when the room is (re)built. The teleporter room packs its rows tighter in small rooms and skips the express belts when it's too narrow for them (under about 8 columns).

**Phase 2 (built, playtested with debug joins): the room grows live, mid-flow included.** A join (`SpawnPlayer` with announce) calls `GameBootstrap.GrowRoom()` first, so the new locker is there to arrive at. (The F5/F6 debug keys used to test it are gone.)
- **The wall monitor** is 7–9 wide in every room: where the gap between the sign and the window is narrower (2–3 players) it covers part of the window (and stands 0.2 off the wall there), and it sits above the vending machines (`ChamberBuilder`, `MonitorOutset`).
- `ComputeLayout(players)` works out every size and position; `BuildScenery` builds the shell (`ChamberBuilder` walls, floor, colliders and decor, plus the secret door and its room) under its own `Scenery` root.
- On growth the shell is destroyed and rebuilt at the new size; everything live is kept and patched: `GridBoard.Grow` (bigger cell array, pieces keep their indices, tiles and border rebuilt), `Conveyor.Repath` (the track is re-laid; each riding piece stays on its own run and is re-projected onto it, then glides over), `WallMonitor.Relayout` (moves and resizes, keeps its text), new lockers added, vending machines slid by the wall's move, players' walk area (`SetWalkArea`), the camera frame (`CameraRig.SetFrame`, follow mode carries on) and fog.
- The secret room moves right with the wall: players in it move with it (`PlayerController.ShiftBy`); a door that was open comes back open (`SecretDoor.OpenInstantly`); `GameManager.OnRoomGrown` clears any teleporters and locked hatches and calls them up again (`lastPads`), straight away if someone's in the room.
- Skipped while the lightning has struck (the level is about to be rebuilt anyway). It never shrinks while you're in it.
- The show for now: a camera shake, clank/creak/thunk, and dust along the right wall and front edge.

**Next phases:**
3. **The show:** the new locker revealed by wall panels dropping away (reuse `SecretDoor`'s panel drop); walls and belt runs sliding out instead of jumping.
4. **Leaving:** the room keeps its size until the next rebuild, then shrinks.
5. **Up to 8 players (built, compile-checked, not yet playtested with 8):** with the flag, `JoinManager.MaxPlayers` is 8 (`Capacity`; 4 without the flag). Slot n defaults to the n-th player color (`DefaultColorIndex`, used for the player color and the default body color; slots 1–4 are unchanged). The HUD's progress rings and locker panels are sized for 8; with more than 4 players the locker panels spread across the bottom for whoever is in a locker right now, in player order, and shrink when more than four are open. The roster lists up to 8 lines. **Hardware still to test:** XInput caps Windows at **4 Xbox-type pads** (dongle, wired or Bluetooth alike); players 5–8 need non-XInput pads (DualShock/DualSense, Switch Pro, 8BitDo in Switch/DInput mode), or keyboard halves and the ghost. Plug in 5+ pads and check they can all join.

**Watch for:** the vending machines and monitor in the narrow (1–2 player) rooms; `goalDistance` probably wants to scale with the board.

---

## 2c. Roadmap: the plumbing expansion

**The problem:** n filters split the flow into n+1 streams, and that's too many fronts to keep fed at once. Everything below either slows streams down, ends them on purpose, or joins them back together. Ticked = built (then described in GAME.md and trimmed here).

- [x] **1. Slower filters.** `filterSecondsPerPiece` (8 s), see GAME.md's Filters. Built and compile-checked, **not yet playtested.** It's per filter channel: liquid was already spending 4 s in the input arm and 4 s in an outlet (8 s through); now it's 8 + 8 = 16 s. Set it to 6 if 16 s is too long.
- [x] **2. Merge piece.** See GAME.md's Pieces (merge, and the mix rule). Built and compile-checked, **not yet playtested.** Calls I made:
  - A consumable sold with the filter ($300 in the item table, from chamber 4), icon `icons.py merge`. Each arm takes `mergeSecondsPerPiece` (2 s).
  - A stream arriving after the outlet is already flowing mixes in and is gone; every stream that came out of that merge changes to the mix, even ones that went through filters since (the mix is applied to what they are now, not replayed through the filters).
  - Check in play: the caps popping off as pipes join, the arrow reading at the fixed camera angle, MIXED! popups, and a merge outlet looped back into its own inlet (it mixes with itself and ends that stream).
- [x] **3. Drain.** See GAME.md's Pieces. Built and compile-checked, **not yet playtested.** Calls I made (easy to change):
  - It's a consumable sold next to the filter ($250 in the item table, from chamber 4), with its own icon (`icons.py drain`).
  - When the **last** stream goes down a drain, the round ends cleanly (ALL DRAINED: a win if the goal was reached). This is the "drains only" answer for now; the angry slime replaces it for outlets.
  - Draining pays nothing and costs nothing. Grime: a drained stream doesn't change the lab's grime (the sewer level is where it comes due).
  - Check in play: the pour arc off the pipe end, the DRAINED popup and gurgle, walking/vaulting onto a drain, the placement preview (green only next to a pipe that feeds it).
  - *Later:* a **sewer level** where everything dumped down the drains comes due (count what was drained per grade in a team stat when that's designed).
- [x] **4. Outlet and the angry slime.** See GAME.md's Pieces. Built and compile-checked, **not yet playtested.** Calls I made:
  - A consumable sold with the filter ($600 in the item table, from chamber 4), icon `icons.py outlet`. One inlet; the portal faces it.
  - Prices come from each liquid's `spillGrime` sign and its link distance from water (see GAME.md for the resulting ladder). **Check the balance:** IRRADIATED and VOID only cost $1/pipe (they purify straight to FILTERED WATER, so they're 2 steps out), cheaper than TOXIC SLIME; PROTOMATTER pays $32/pipe.
  - Outlet money goes into the round's earnings, so it's forfeited on a loss (dumping is free if you fail). Switch to LAB FUNDING directly if that's an exploit.
  - The slime: unstoppable (purely a timer for now), counts toward `pipebursts`, only drains = no slime (the round just ends).
  - Check in play: the hologram's readability, the bulge and eyes inside the tube, the return trip and dance (it happens during the intermission), and a route through filters and merges.
- [ ] **5. Italian Fungus** (passive, vending machine): **plumber's vision.** Placed pipes that are on the liquid's current path glow; the open end where the liquid will spill when it gets there pulses red.
- [ ] **6. Rocker, the bamboo tip-tank (shishi-odoshi).** A pipe piece that holds the flow back while it fills (30 s by default), then tips over with a bamboo *clack* and dumps everything it held at once, then repeats.
  - **The dump:** the 30 s of liquid fills as many pipes as it would have in 30 s, in half the time, and pays the fast-flow bonus for it.
  - **Upgrades:** each holds 15 s more (45 s, 60 s, …) and empties twice as fast as the last.
  - **Decided:** it's a **blueprint** (see "Blueprints, the workbench and recipes" below). Each upgrade is done at the workbench by bringing **any standard pipe** per level.
  - **The dial (decided):** owning level n unlocks hold settings 1…n. It's set on the **placed** piece: **tap Use** opens a guide like the flow valve and belt lever (rotate steps the setting), and **hold Use** picks it up as usual. Rotating a piece you're carrying still just rotates it.
  - *Open:* does the stream behind it count as "time to spill" while it's holding (it can't spill until it tips)?
- [x] **7. PEX tubing.** The piece is built and playable (see GAME.md's Pieces): the coil from its vending machine (chamber 7+) and the Ama Zing! Basics recipe (4 any), laying it on a leash, two critters on one tube, liquid through it, loops where it crosses liquid, unscrewing it. Checked end to end in Play mode with the Sim driver (`AgentScripts/PexE2E.cs`): laid by hand with the real controls, liquid through it and out the far end, 1 loop over the wet pipe under it, the leash limit, unclipping, a steal mid-run, a second critter taking the first end and re-clamping it, unscrewing a dry tube. **Not yet playtested by people.** Still to do:
  - **Wall 3D printer (chamber 9 for now):** on the right wall, toward the front and clear of the secret door; slides with the wall when the room grows. Feed it **one piece of any kind** (special pieces too, even a PEX) and it prints a PEX coil in **30 s**; take it from its tray. Upgrades later (speed, tray size, …).
  - **Mobile printer (late-game upgrade):** prints straight into your backpack (or delivers it). Fine with the backpack rule: the backpack has its own button and never changes what Use does; that doesn't stop other things putting pieces in it.
  - **Reach upgrade:** an Ama Zing! tune-up (e.g. PEX TUNE-UP: LONGER COIL, 3 → 4 → 5 tiles), feeding `pexReachTiles`.
  - **Better recipes** at the special-blueprint shop (not built).
  - **Looks:** craft tiers on PEX (Bootleg / Handmade / Artisan; it stores the tier but shows nothing yet) and the printer's **Printed** look (layer lines, a faint seam); tucking under pipes placed later (it only drapes over what was there when it was laid); gold clamps on the fittings and latch sparks at PEX joints; a proper burst (it just vanishes); patterned liquids show plain in it; the coil is big in small critters' hands (`PexTube.CoilRadius`).
  - **Check in play:** the leash feel (tug-of-war between two critters), aiming the edge with rotate, picking a fitting vs. the tile's pipe when both are in the same tile (the fitting wins within 0.4 of a tile of your hands), the loop payouts over crosses (nesting), the 1 s/tile fill against the spill buffer, and the ghost (untested with PEX).
  - *Calls I made:* the reach is measured fitting to fitting (each fitting's tube end); holding the coil end, your body stays within the reach minus your hold distance. Both critters of a two-handed run pull on each other equally. Stealing the first end out of someone's hands isn't possible (only the coil). The coil holder can't clamp the second end while the first is in someone's hands. The tube's loop cheer pops over the pipe it crossed.

### Blueprints, the workbench and recipes (decided direction, not built)
- **Blueprints:** buying one unlocks a recipe for the team; it doesn't hand you anything. You still go to the **workbench** and make the thing yourself, by bringing the ingredients. Blueprints are **found in the shop**, each from a minimum chamber on.
- **Two kinds (decided):** **pipe blueprints** are recipes in the recipe book (many-to-many: identical ingredients can make different pipes, and a pipe can have several recipes). **Bench upgrades** (faster builds, bigger input/output, automation) are like blueprints but **applied**: upgradeable items in the item table, marked `workbench`.
- **Data built** (see GAME.md's Workbench data): the recipe book with blueprint ownership, the four bench-upgrade items, and the bench's baseline slots. The bench starts knowing CROSS = 2 straights + 1 corner.
- **Ama Zing! (decided):** bench upgrades are bought from a separate device right next to the workbench: a little parts-ordering terminal, vending-machine-like but flavored for the bench, styled as an online parts store called **"Ama Zing!"** (its own look: no real store's logo or colors). It works like the lockers: walk up, press Use, and a panel of rows lists what you can order (each row: the upgrade, its next level, its price); up/down picks, Use buys. An order could arrive by drone or a cardboard box dropping onto the bench, with the box's tape and branding.
- **What Ama Zing! sells (decided):** bench upgrades, special-pipe tune-ups (money plus a couple of pieces, fitted at the bench), and only the **worst** recipe for each standard piece (3–4 pieces in, "any" pieces for parts; "any" now means any piece, special ones included, standard ones used first). The good recipes are random-shop exclusives. Data built, see GAME.md's Workbench data. **Changing (decided 2026-12-01):** special pieces get blueprints too: crappy versions at Ama Zing! (first: PEX = 4 any), the good ones at a shop that sells special blueprints (not built; GAME.md still says nobody sells them).
- **Craft looks (decided, built):** cosmetic only. Bootleg / Handmade / Artisan by recipe (Factory for belt pieces); see GAME.md. More looks to consider later: **Salvaged** (pit-rescued pieces, scorched and dented), **Prototype** (glowing seams, the ??? world), **Robot-made** (the ROBOT ARM upgrade's eerily perfect pieces), **Printed** (decided: the 3D printer's PEX, layer lines), **Cursed** (a random-shop oddity).
- **Built (2026-12-01): the bench and Ama Zing!** (see GAME.md). Compiled and the room loads with no errors, but **not played yet**: CLI key presses don't join a player, so nothing was tried hands-on. Check in play: reaching each zone from the floor strip (and that standing there isn't on the belt); the prompts; hold-to-build and the progress ring; the order screen's scrolling and details; the box drop; fitting a tune-up kit; the new left strip in narrow 1–2 player rooms and with the fixed camera; whether the "ama zing!" sign lettering shows (it was hidden inside the sign box once and has been moved out).
- *Still to do:* choosing a set of recipes for DYNAMIC-AUTO (it currently tries everything it knows); icons for the bench upgrades (`item_bench_*`) and for blueprints; the ghost at Ama Zing!; recipes for the corner cross and double-loop cross once those pieces exist; an "any standard pipe" ingredient for item upgrades like the Rocker; a more distinct kiosk model.
- **Level tables: built** (the item table, see GAME.md's Shop rules). Every item has a list of level rows (label, price, named stats). Still to add when blueprints arrive: an ingredients list per row ("any standard pipe" for the Rocker), and a look per level beyond the label.
- **Recipes in their own file** ("Minecraft mod" style, one place to add more): a `Recipes` asset (a ScriptableObject like `SongDef`) listing ingredients → result per pipe piece. First recipes:
  1. Cross = 2 straights.
  2. Cross = 1 straight + 1 corner (the corner is the bridge).
  3. **Corner cross:** its own model where two turning channels really do cross (one bends over the other through the middle of the tile, unlike two plain corners, which never touch); pays a loop bonus once both are filled. Its blueprint gets cheaper as it levels up: L1 = 2 straights + 2 corners, L2 = 1 straight + 2 corners, L3 = 3 straights (straights are the commonest piece on the belt).
  4. **Double-loop cross** = 1 cross + 2 corners: works exactly like a cross, but the bridge loops around the straight and crosses it twice, so a loop through it pays double.
  5. Double-loop cross = 1 straight + 4 corners.
- **The workbench (decided):** in every room, against the middle of the **left wall**, on the floor outside the belt (between the belt's left run and the wall), lying along the wall. It works like PlateUp's sink line, except you pick what to make:
  - **Input (the end nearest the camera):** press Use holding a piece to drop it on; they queue up there. How many it holds is upgradeable.
  - **Selector (the middle):** choose what to make or upgrade from the blueprints you own (likely a guide like the valve and lever: rotate to step through recipes, Use to start). It shows what the recipe needs and what's on the input.
  - **Output (the end nearest the back wall):** finished pieces wait here to be picked up. How many it holds is upgradeable.
  - **Bench upgrades:** blueprints and upgrades around the bench itself: build faster, hold more input pieces, hold more output pieces, etc. (each a level table, like everything else).
  - **Room for it (decided):** you must be able to stand in front of the bench without being on the belt. Today the strip between the left belt's outer edge and the left wall is a hard-coded 1.3 m (`GameBootstrap.ComputeLayout`: `L.roomL = L.xL - hw - 1.3f`), about 1 m of it walkable: too narrow for a ~0.6 m bench plus a critter. Widen the **left side only** (the right side holds the secret door) with a new GameConfig setting (e.g. `workbenchStripWidth`, about 2.2 m), and check what hangs off `roomL`: locker positions (`closetXs` start at `roomL + 1.5`), the belt's entrance chute in the left wall, the walls, fog and camera framing.
  - *Check when building:* people can still walk past the bench; it stays clear of the pit and the belt's entrance at the top-left; and when the room grows (rows are added at the bottom) the bench re-centres on the left wall, like the vending machines slide.
  - **Building is manual (decided):** someone has to stand at the bench and work it (like PlateUp's sink), and some recipes take longer than others. Upgrades unlock in order: **faster** building → **semi-auto** (start a build and walk away) → **auto** (keeps building the same piece while it has ingredients) → **dynamic-auto** (builds any of a chosen set of recipes it has the ingredients for).
  - **It works mid-round (decided):** feeding spare belt pieces in to make crosses on the fly is part of the route puzzle.

### The random shop (idea, agreed direction)
An **addition** to the vending machines, not a replacement: the machines (backpack upgrades and the rest) always sell what they sell.
- A stall with about 9 level-appropriate random slots: unseen blueprints, ingredient piles, one-off deals, odd consumables. Buying a blueprint there makes it permanent, so the randomness decides what you **discover**, never whether you can get something you already own.
- A physical reroll lever (worked like the belt lever): each pull costs more, and the price resets next visit. Luck hook: better odds of rare slots, or a free pull.
- Restocks between chambers and on the first visit each session, so it can't be farmed.
- *Open:* where it lives (a door in the base, or a floor in the teleporter room every few chambers). A true roguelike version (run-only bank, random shop as the only shop) could be endless mode past chamber 10.

### The angry slime: ideas still open
- Can players fight back? E.g. a piece/item that blocks him.
- Its own stat (a "tantrum" counter) and a cosmetic for surviving the longest crawl.

---

## 3. Next up

0. **Readability: white pipes on a white floor (serious, do first).** Seen in a 7-player room with an angled camera, but it's a problem at any size: empty pipes (`Mats.PipeBody`, near white) on the pale board tiles and plates (`Mats.Plate`) blend together, so the route (the puzzle) is hard to read. Ideas to brainstorm, best first:
   - **A dark board floor:** the board's tiles (only the board, not the room) in a dark slate or a blueprint blue with light grid lines, so white pipes pop. The room stays the sterile white lab; the board reads as "the work surface". Grime can still dirty it.
   - **Darker base plates** under installed pieces, so each placed piece sits on its own dark pad.
   - **Contact shadows:** a soft dark blob or ambient-occlusion strip under every tube.
   - **Outlines:** a thin dark outline (inverted hull) around pipes; works on any floor and with any liquid color, but adds a renderer per tube.
   - **Tint the empty pipe:** a light steel grey or a pale color instead of white (the liquid fill still shows over it).
   - Check every idea against: the grime levels (dirty rooms darken the floor), the follow camera, 8-player boards, the placement preview's white "not connected" ghost (`previewGlow`), and the liquid colors (WATER is pale too).
1. **Chambers 1–10, hand-designed,** each teaching one thing (first filter, first `+` liquid, routing streams so they don't meet). This doubles as the tutorial.
2. **Money rebalance** once the chambers set the pace: flow-speed pay, the two filter bonuses and endless `+` chains all changed recently.
3. **Pipe Burster achievement and the pipe bomb** (below), as one self-contained chunk.

---

## 4. To-do list (not yet built)

### Items and economy
- **Delete items from your inventory:** roguelike insurance, so a build that's gone off the rails can be undone. Deleting keeps the record of what you bought: re-buying the serum costs full price (more than a refill); a deleted backpack can be picked up again for free, at the level you'd upgraded it to. Anything upgradeable keeps its upgrades.
- **Hazmat suit** (planned for chamber 5): −50% toxic slime vulnerability. **Blocked:** toxic slime doesn't hurt yet (a spray only splashes). First design a "sick" state (e.g. slowed, green, hiccupping) from toxic sprays, then the suit halves it. It could also be wearable.
- **Balatro-style scaling:** later items like +1000% luck or money, so the 5× backpack prices become reachable.
- **More luck hooks:** e.g. better belt pieces, a spill grace (one extra pipe), unlock rate. Always show LUCKY! when luck made the difference.
- **Count Ant and peg leg on the critter:** deliberately skipped for now (Haste-style). The peg leg would replace a leg (one shoe + one peg).
- **Backpack at high levels:** if the hover rig gets too much, make it gradually transparent. **Tune the pack and stack position per species** (it's estimated from body size).
- **Drill / jackhammer items;** a rivets item idea that was saved for the drill.
- **Bottle refills via a fountain** (the Funnel partly covers this).
- **Fill the remaining out-of-order slots** with future chambers' own items.

### Pipe Burster (achievement) and the pipe bomb
- **Pipe Burster achievement** from the `pipebursts` team stat, with bigger tiers later (e.g. 10, 100). Tie cosmetics to it (soot-blackened finish, a frayed pipe-stub hat or cigar) and the pipe bomb unlock.
- **Burst grade effects (backburner):** a burst should splash all three: each torn end's own grade plus the merged puddle. For now the spill grade is just the worse of the two streams.
- **Pipe bomb (shop item, unlocked by the achievement):** single use, leaves the inventory when used, cheaper than most items and rebuyable.
  - The pipe on the bomb's tile is destroyed, leaving a scorch mark (no un-pickupable halves to get stuck on).
  - The surrounding pieces are knocked off their brackets and become loose pieces.
  - Bombing a pipe with liquid in it bursts it and ends the run (counts toward the burst stat).
  - Critters in the blast get a short stun (the stun state is also needed for debuffs later).

### The ghost (mouse player)
- **Its look:** maybe show the old species' ears/horns through the wisp (the locker already picks its colors).
- **Teleporter gag:** during the strike the ghost flickers and grins instead of just popping.
- **Split the interaction code out of `PlayerController`** if a third kind of controller appears (the ghost is a mode flag for now).

### Liquids and filters
- **Liquid chain ideas:** VOID purifies to IRRADIATED and IRRADIATED to TOXIC SLIME, so the nastiest liquids take the longest to clean. PRIMORDIAL SOUP / DARK MATTER as named stops before the ??? chain's `+` begins. Maybe fold VOID into the ??? world.
- **Pay cap:** filter pay is uncapped, but `LiquidGrade.level` (generic water's name and color, and `Lethal`) still stops at 3 passes. Decide whether anything else should keep scaling.
- More purity effects per grade, and very pure water being valuable, possibly tied to **etching silicon wafers**.
- Maybe a visual cue for which outlet purifies (e.g. a blue band on the clockwise arm once liquid enters), if the clockwise rule isn't readable.
- **Liquid proximity effects** (liquids affecting nearby things); see "Blockers with an area effect".

### Music
- **Stem labels:** the Song asset already gates variants by music grime (per chamber). Next: tags like busy or calm so `Music.PickVariant` can also choose by what's happening (countdown, flowing, panic, off the clock).
- **Time-stretched tempo** for stems (e.g. pre-rendered speed versions via ffmpeg) instead of pitch-based, and slower melancholic music below 1× flow.
- **Riser when you lay pipe:** right now it just sinks back toward the rumble. Idea to try: step it down (e.g. by fourths) so each pipe reads as a clear "phew".
- More songs, longer songs.

### Achievements, almanac and easter eggs
- **Lab almanac terminal (base):** a clunky lab computer in the shop area where the critters "type up" their mandatory science time logs: lifetime stats, achievements, discoveries. Home for the achievement system (and the unlocks).
- **Money tick feel:** if the NES tick gets annoying in play, try casino-style or juicier sounds, or design a sound for the fast, ramped-up count.
- **$8,388,608 (2²³), the original Pipe Dream's integer overflow score:** when the bank crosses it, everything starts glitching as if the game broke, then glass shatters like the dimension is breaking, and an achievement/notification appears: **"Escaped the Dream of Pipes"**. Needs a small achievement/notification system.

### Base and progression
- **A second teleporter room for floors 11+:** the current room holds floors 01–10 (with 10 as the boss floor). Deeper floors only get NEXT for now. Maybe a door from the first room, or one room per ten floors. `GameManager.FloorCount` / `BossFloor` and `FloorSpot` are where the layout lives.
- **Boss floor flair:** floor 10's teleporter is only red so far. Ideas: a bigger or meaner teleporter, warning lights, its own sound when it rises.
- **Per-floor records** next to each floor's teleporter: best distance, fastest pass, spills.
- **Display wall** in the base of locked or unaffordable items (glass cases with prices and "???" silhouettes).
- **Practice corner** (the base board already works in free play; a dedicated small board was suggested).

### Chambers and endless mode
- **Scripted chambers to 10, then endless:** 1–10 are hand-designed and teach one piece or mechanic at a time. After that, endless generates chambers that each change one thing: pressure speed, piece mix, dead cells, a second spout or drain. "Deepest chamber reached" goes in the almanac.
- **Growing the grid, with a cap:** add a row or column every few chambers, and refit the fixed camera to the board each round. Stop at the largest size where the placed piece and the critter still read at a glance (check with screenshots). Past the cap, difficulty comes from constraints instead. The room already scales with the board (lanes, belt, pit, lever, secret door and teleporter room); check the spout placement, and that the teleporter room still fits its rows on a much smaller board.
- **Follow camera during rounds:** it exists as an opt-in setting. A full chase cam hides the whole route (the puzzle), the placement preview and off-screen leaks, so fixed stays the default. If the size cap proves too small, try a camera that frames the board but leans toward the critter.
- **Dead cells / blockers:** tiles you can't build on, which force longer routes. Ideas: a **hole in the floor** (maybe dropped or carried pieces fall in), or a **giant futuristic, alien or monster thing** taking up one or more tiles.
- **Blockers with an area effect:** a blocker can affect the tiles around it and **change the liquid flowing near it**: e.g. freeze it (slower flow), boil it (faster, steam), contaminate it (toxic), purify it, or charge it. Route past it for the bonus, or around it to avoid the penalty. Same system as liquid proximity effects.
- **Money curve:** if endless pays more as chambers get harder, plan the payout curve in the money rebalance so it doesn't run away by chamber 30.

### Characters and cosmetics
- **Remaining species:** **gremlin** and **robot** (square robot). The **human** is parked (uncanny valley).
- **Sharc:** maybe blend the head into the body.
- **Remake the torso cosmetics** (bad placeholders), in 3 sizes.
- **Hair and beard cosmetics** (code exists in the parked human factory).

### Visual polish
- **Reflection probe** in the lab so CHROME, GOLD and GUNMETAL look truly metallic.
- **True iridescence** (a thin-film shader) instead of a whole-body hue shift.
- Generalise the vending machine "product" models if items get their own Blender models (one model for shelf, tray and icon).

---

## 5. Verify in playtests

- Filter: is the clockwise-purifies rule readable? Do two streams feel good-hectic? Does the canister sit well next to crosses when walking over? Do the outlet labels still overlap anywhere?
- Liquid chain: do the `+` colors read? Does the pay feel right with both filter bonuses?
- Lethal drink flow (`+++` and deionized), contaminated sip effects, the Funnel catching the right stream. DIRTY WATER counts as water (refills the bottle); rename it if that's wrong.
- Leaving while holding the flow valve or belt lever.
- Tension riser: is 20 s of build-up a hint or a nag? Does the pressure riser build well, and does its splash land at the spill (next to the spill's own sound effect)? Does sliding back when you lay a pipe read as "phew"? Is the duck/muffle too much with the stems? Is the heartbeat audible but not annoying (one vs two per pipe)? Is 8 s the right point for the klaxon and LEAK IN n?
- Ghost: speed and snap (`ghostSpeedMultiplier` 1.6, `ghostFollow` 6)? Do click-orders feel good, and is a 4 s expiry right? Is the lure visible against every floor and liquid? Is scrolling to rotate reliable on a notched wheel and a trackpad? Is it too strong (floating over everything, one-click unscrews) or too weak?
- Crossing Sign tags (they persist for the whole belt ride).
- Backpack hover rig placement on each species; stack height at LV 9–10.
- Locker panel with 9 rows fits on screen. Does the leftmost locker's floating NEW! sign clash with the chamber number sign? Does the monitor crowd the sign?
- Pit respawn at the locker: is the walk back too punishing?
- Grime rings: see "In progress" above.
- Simultaneous spills: a filter's two outlets the same distance out both spill (two splashes, two puddles, both funnel catches). The ghost can buy the piece machines (filter, drain, merge, outlet) by clicking them.
- Chambers 4+ now have four piece machines plus their own item: check they fit in the narrow 1–2 player rooms.
- `testOwnAllItems`: bottles start empty (no purchase ran).
