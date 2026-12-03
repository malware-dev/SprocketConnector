# Malware's Connector Exchange

A Space Engineers mod, the second integration mod for Sprocket Automation (`..\Sprocket`) after Hover Repulsors: it
plugs into Sprocket through Sprocket's mod API, and Sprocket depends on it, so it is always installed beside Sprocket.

**Named Malware's Connector Exchange** (Mal, 2026-11-24), chosen over Sprocket Connector and Sprocket Connector
Exchange: many players never use Sprocket and would come to this mod for its connector features alone, by search, so
the name stands on its own. It is still a proper Sprocket companion and marked as such. The name is the Workshop title,
the license line, and the terminal and action ids (`ConnectorExchange_*`), fixed once released. The code keeps its
working name, `SprocketConnector` (namespace, projects, folders, text keys, and so the network channel), as does the
repository (Mal: "I don't mind the repo being called SprocketConnector"). `DockedConstruct` keeps its id, agreed with
Sprocket.

**Workshop:** "Malware's Connector Exchange (Bleeding Edge)" is item 3845156514, public since 2026-12-03 (made
unlisted 2026-11-24 on Mal's word, from `319bb7c`; stage 6 uploaded and made public 2026-12-03, from `6a765e9`, after
Sprocket's Bleeding Edge with the mod API); there is no stable item yet. Its deploy folder is
`E:\Data\sesaves\Mods\Malware's Connector Exchange (Bleeding Edge)`, whose `modinfo.sbmi` holds the id. There is no
`bleeding-edge` branch or mdk.ini section yet: an update packs the approved commit with MDK's packer to a scratch
folder, robocopies it over the deploy folder with `/MIR /XF modinfo.sbmi metadata.mod`, and pushes with `swpub` (the `swpub`
skill; see "Workshop uploads" in `..\CLAUDE.md`), a dry run first, only on Mal's word. Its page is `Workshop/description.bleeding-edge.txt`, in Mal's voice: a sales
pitch and a getting started, never details (Mal, 2026-12-03: "A workshop page is a 'sales pitch' and a 'getting
started'. It does _not_ hold details"), as it had grown past Steam's 7999-byte limit, which swpub's dry run checks.
A new feature gets a line, not a section; details belong in the setup screen's tips or Sprocket's mod API guide. On
every Workshop item of the mod, Maltek Symbols (3807241468) and Space Engineers Font Styles (3814731076) must be set as
dependencies (Mal, 2026-11-24: "it must be a dependency"), as the page tells players they come with it. Every push
passes `--dependencies 3807241468,3814731076` (swpub, since 2026-12-03), which makes the list exactly that and checks
it after the upload; `swpub show` prints them as `Requires:`.

**Thumbnail** (Mal, 2026-11-24): Sprocket's Companion layout (sprocket-main's
`..\Sprocket\art\thumbnail\build_companion_thumb.py`), titled "Malware's" over "Connector Exchange", with the Sprocket
Automation Companion stamp. The picture is a real game shot, for the item icons: the setup screen zoomed in, centred,
with the docked connectors' green lights just above it as an easter egg. `Assets/Screenshots/setup-docked.png` (4K) is
taken by `-Only thumbnail` in the client (`ThumbnailGameTest`), cut at the crop `0.24979 0.09213 0.75021 0.45787`:
`python <Sprocket>\art\thumbnail\build_companion_thumb.py --over "Malware’s" Assets\Screenshots\setup-docked.png
"Connector Exchange" SprocketConnector\thumb.png 0.24979 0.09213 0.75021 0.45787` (`--over`, with the curly
apostrophe, is sprocket-main's; until merged it is only in Sprocket's `expression-drag` worktree). The csproj packs
`thumb.png` with the mod. The
test world loads Maltek Symbols and Space Engineers Font Styles, without which the window's marks draw as letters.
Since Lumel 1.0.0-beta.7 every window of the mod's (the setup window, the picker, its message boxes) has its fill follow
the game's interface background opacity (`FollowsUserBackgroundOpacity`), as the game's own screens do (Mal,
2026-11-24: "the mod should enable it"). The game's default is 80%, so the windows are a little see-through unless a
player sets it higher; the thumbnail is shot at that default.

## What it is for (settled with the maintainer, 2026-11-10)

- **Push and pull across a connector.** Taking items from, or sending items to, a docked construct, with the docked
  side's logic approving or rejecting each request. The connector gets a setup screen of its own.
- **The docked construct's name.** A read-only terminal property: the largest grid
  (most blocks) among the grids joined to the other connector's grid by pistons, rotors and hinges, never by
  connectors. A locked connector joins the station's terminal group, so the game's own name for the remote side would
  be the station's. Which grid is largest is kept per connector and worked out again only after the docked construct's
  grids or blocks change, on every machine (Mal, 2026-11-29, replacing "never cached": "Performance is paramount");
  the name is read from that grid each time, as a rename raises nothing (`DockedConstruct.cs`).
- **Sprocket's `docked ship`** reads that property with no fallback, keeping its id.
- The connector is a deliberate exception to Sprocket working within one construct, because of what a connector is. It
  changes the rule nowhere else.
- Cross-construct item work is designed here, not inside Sprocket. Anything Sprocket must expose for it is mod API work,
  owned by the Sprocket session (`sprocket-main`): ask it, never change Sprocket's code from here.

## Transfer model (settled with the maintainer, 2026-11-20)

- Each connector has an offer list and a request list; each moves only what it names, or all except as it names. Gases (hydrogen, oxygen)
  sit beside items in both lists, under the same model.
- **Push** on A moves the intersection of A's offers and B's requests from A's construct to B's, over several ticks
  for performance. **Pull** on A is push run on B: one transfer routine, not two.
- An entry's count is optional. A plain count is a stock level: a request for 1000 steel plates when the construct
  holds 900 moves 100, and moves nothing at 1000.
- On an offer, a plain count is the stock kept back: offering steel plates with 200 offers everything above 200. The
  setup screen must make this very clear, since it reads the other way round from a request's count.
- An entry can be "only this many, ever": the count drops as things move, and the entry deletes itself at zero.
- A construct is the game's term: the grids joined by mechanical blocks (pistons, rotors, hinges), never by
  connectors. So a docked ship's inventories are never this construct's.
- The inventories taking part are every inventory in the construct's conveyor system (connectors, assemblers,
  refineries, modded blocks), not just cargo containers, because that is how the game works.
- A connector with no setup behaves exactly as one without this mod. The setup here is the offer and request lists
  (Mal, 2026-11-30: "Without a _filter setup._"); Keep clear, on by default, is not part of it.
- The setup screen is a separate screen built with Lumel, opened from the connector's terminal (Mal, 2026-11-20: "It's
  the _only_ way to do this").
- The screen has two tabs, Offers and Requests (Mal, 2026-11-20: tabs rather than two columns), each with its mode and its entries. A limit's choices are single
  words to fit the drop-down (Mal, 2026-11-21: "As short as we can get away with"): All / None, Hold back (offers) or Stock
  (requests), Total; its tip says each in full. Adding an entry opens a
  searchable picker, from an "Add..." button right of the mode, over every item and gas, modded ones included: there are a great many.
- Each list has a mode, "only these" or "all except these" (Mal, 2026-11-20, in place of an "everything" switch). An
  empty only-these list moves nothing, the same as no setup; an empty all-except list moves everything. Entries keep
  their limits in both modes, but each mode offers only the choices that make sense in it: only-these has All, the stock level and Total; all-except has None and the stock level, never a total
  (Mal: a total makes no sense for "except"). Switching to all-except turns a total entry into None.
- The picker lists every item the game marks Public, Enabled and CanSpawnFromScreen, and every gas a public tank block
  stores: those flags drop only what is no real inventory item (trees, retired items). Nothing is left out by type (Mal:
  they are all valid). The game defines gases no block stores, such as water (Mal, 2026-11-25: "There is no water
  storage in the game"), so a gas is listed only where some tank's stored gas is it, a modded tank's included. The list is the game's, not the
  construct's; filtering by the blocks on the construct is a fair question, parked (Mal, 2026-11-25: "not _now_").
- Each entry is one line: the item's own icon and name, a drop-down for its limit, its amount where it has one, and a
  remove button (Mal, 2026-11-20: never several controls per limit).
- Row actions and window chrome carry Maltek Symbols marks, not words: "d" removes an entry, "x" closes the setup window, as Sprocket's windows close (Mal, 2026-11-21). A dialog's own answers keep their words: the picker's "Add (n)" and "Cancel". So the mod requires the Maltek Symbols mod and,
  through Lumel, the Space Engineers Font Styles mod.
- A whole kind's row carries its kind's mark from Maltek Symbols, glyphs redrawn by the `Symbols` session from the
  game's inventory filter icons for small sizes (Mal, 2026-11-21; the filter icons themselves are too faint): ore "O",
  ingot "M", component "X", ammo "Z", tools "Y" (a grinder), weapons "z" (a pistol), food "Q", bottle "|", gas "~", other "N" (inventory). Tools and weapons are separate kinds (Mal, 2026-11-21): both are PhysicalGunObject,
  and a weapon is told by its definition being a MyWeaponItemDefinition.
  `Symbols.MarkOf(ItemKind)` holds the mapping. They show in the game only after a full restart.
- `SprocketConnector.Shots` draws the setup screen to pictures through Lumel.Sim, for judging looks without the game.
- `SprocketConnector.Tests` (xunit, `dotnet test`) tests the rules that need no running game: the saved setup and how
  much moves. It compiles the mod's own files over the game's assemblies, and fills the game's object builder type table
  first, as item ids are read back by type name.
- `SprocketConnector.GameTests` runs in the real game client (the game-tests skill), against the world
  `SprocketConnector.TestWorld` writes from `Template - Empty` into `E:\Data\sprocketconnector-gametest-worlds`. It
  places a station and a ship (connector, cargo, battery each) and checks the automatic exchange, Pull by action, Keep
  clear and that no setup moves nothing; all pass (2026-11-22). The mod has no Workshop item, so the world names it by
  a placeholder, `-WorkshopId 1`, which the runner points at the build. Run with `Run-GameTests.ps1 -Mode Client -Mod
  SprocketConnector\SprocketConnector.csproj -Tests SprocketConnector.GameTests\SprocketConnector.GameTests.csproj
  -World "E:\Data\sprocketconnector-gametest-worlds\Scenario - Sprocket Connector - Game Test" -WorkshopId 1 -AppData
  E:\Data\sprocketconnector-client-test`, only while Mal is away from the computer, and tell sprocket-main first.
- **Dedicated server tests** (Mal, 2026-12-01: "We can NOT publish this without it being tested there"). The world
  writer's `--server` writes "Game Test Server", naming the mod by its Bleeding Edge item (a server loads only
  published mods; the runner puts the build over the server's copy), online as PRIVATE so players can join. Every test
  runs there too: `Run-GameTests.ps1 -Mode Server ... -World "...\Scenario - Sprocket Connector - Game Test Server"
  -WorkshopId 3845156514 -Instance E:\Data\sprocketconnector-ds-test -Reload`, under the lease's server mode, any time;
  28 and 3 after the reload pass (2026-12-01). Waits count game frames, not plugin updates (`ConnectorGameTests.Run`):
  the server calls a plugin every frame, so Mal.SeScenario's `GameTestTime` waits half as long there. The instance
  ignores its last session (`IgnoreLastSession`), or it loads the world it ran before.
  **Joined:** `SprocketConnector.GameTests\Run-JoinedTests.ps1`, under the lease's joined mode, a client through
  SevrLoader joined to that server; it takes the screen, so only while Mal is away or on his word. The server's part
  (`JoinedServerGameTest`) places the grids, makes the player an admin and checks its side; the client's
  (`JoinedClientGameTest`) works the mod as a player; they signal by files (`Signals`). It covers the Automatic switch,
  the setup screen granted, a new group's lookup and the lists reaching the server, a screen another player holds
  refused then granted, a Pull from the player's toolbar with items and gas, `is_exchanging` on the player's machine, a
  press on an enemy's connector moving nothing (the same pull run on the server moves), the admin window both ways, a
  player arriving late learning the setups and the exchange, and the carrier never reaching a player: 10 and 18 pass
  (2026-12-01). The server and the game must be on the same version: both were on Steam's `steamctg` branch from
  2026-12-01 and are back on the public branch since 2026-12-03; switch one, switch both. A message box the client opens is written to its report.
  **With Sprocket:** `--server --sprocket` writes "Game Test Server With Sprocket", naming Sprocket's Bleeding Edge item
  3807234771; Sprocket's build (sprocket-main packs it into `E:\Data\sprocketconnector-sprocket-build`) is copied over
  the instance's copy of that item before `-Only sprocket`: 5 pass on Sprocket's release build, `update` at cb0eb273
  (2026-12-03, public game).
- **The link itself is vanilla** (Mal, 2026-11-30): a docked ship's stockpiling tank draws gas from the station across
  the lock, and its sorter's Drain all pulls items, both outside the lists. An opt-in to remove Stockpile was considered
  and dropped ("So would a sorter be." ... "We leave it."): the mod adds a controlled exchange, it does not police what
  vanilla does across a lock. Trading mode and ownership are the vanilla tools for that.
- **Keep clear** (Mal, 2026-11-20): a checkbox in the connector's terminal, saved with the setup, on by default (Mal,
  2026-11-30: "Keep clear should also be on by default"; stored as off, `StoredSetup.IsKeepClearOff`, member 6, as
  Automatic is; member 1, the old on flag, is retired). Whatever ends up in
  the connector's own inventory is pushed to a nearby inventory on the same construct, on the inventory's change event,
  on the server. Never into a connector, so connectors never pass items back and forth, and not while the connector
  has Collect all on, which pulls items in from the conveyors (overnight choice, for Mal to confirm).
  Nor while the connector trades (goods put there to sell stay) or throws out (Throw out wins; overnight choice, for Mal
  to confirm; the game throws nothing out of a locked connector, so then Keep clear clears it). Built in stage 3; it wakes on the inventory's change
  event, and where items cannot go now, or Collect all, trading, or Throw out while unlocked is on, rests 10 seconds
  and looks again, as turning
  those off and room being made raise nothing.
- Inventories are tried in tiers (Mal, 2026-11-20, from his earlier logistics mod): cargo containers first, then every
  other inventory of the construct's conveyor system, nearest first within a tier. An inventory's own constraints
  decide what it takes, so a reactor takes only fuel. The same tiers place what a push or pull delivers into the
  receiving construct (Mal, 2026-11-20). Nothing is ever put into a connector, by either.
- The picker is multi-select as Sprocket's block picker is (Mal, 2026-11-21: "check how Sprocket does multiselect"):
  each row has a box at its head that takes it as well as the rest; a plain press takes that row alone and a second
  press in quick succession adds it at once; Ctrl takes it as well; Shift takes the run from the last row pressed.
  Ticks are kept across searches and added together with "Add (n)". Kind headings carry their kind's mark. Ticking a kind's
  heading picks the kind itself, never the items it shows (Mal, 2026-11-21: "If they say all ingots, they _mean_ all
  ingots", not the ones this world has now). Its rows show as covered and cannot be ticked on their own.
- A whole-kind entry (saved as `kind:Ingot`) covers every item of its kind when things move, by item type, so items a
  mod adds later belong to it. It moves all or nothing: no limit, no amount (Mal, 2026-11-21: "You offer all ingots,
  or you request all ingots. Period."). A list never holds a kind and single items of it together (Mal: "You can't
  have both"): adding the kind replaces them, and the picker shows a kind held whole as covered. Reading a saved setup keeps whatever it holds, as which kind an item is can hang on the mods loaded at the time; the rule is the screen's.
- In the list, a whole kind is a row of its own ("All ingots": name and remove button, no limit), among the items (Mal,
  2026-11-21: no headings in the list). The list is sorted alphabetically by the name shown and searchable by name (Mal, 2026-11-21). Adding a kind over single items of it, picked here or in
  the list before, asks first in one short sentence naming only the kinds and a count, never the items: a kind can hold
  a great many.
- **Localized** as Sprocket is, being a true Sprocket companion (Mal, 2026-11-21): every text the mod says is a key in
  `Content/Data/Localization/MyTexts.resx` (English; a translation is `MyTexts.<lang>.resx`), loaded into the game's
  table by `Texts` and reloaded when the language changes. Texts are whole sentences or labels with `{name}`
  placeholders, never assembled from fragments, and as few as will do: a limit's tooltip is one fixed sentence per
  choice and tab, "this amount" rather than many/much. Terminal controls take the keys as ids.
- The setup screen edits a draft and sends it once, when it closes, never while it is open (Mal, 2026-11-21: "This
  should not be live. At all."). One player at a time may have a connector's screen open: the server keeps the
  holds, and anyone else is told "This screen has been opened by another player" (Mal, 2026-11-21).
- Every `ShipConnector` subtype in the game is a real, docking connector, so the mod's logic and controls go on all of
  them. There is no ejector block any more: Keen turned it into the Small Connector (`ConnectorSmall`), and throwing
  out lives on as every connector's "Throw out" toggle (Mal, 2026-11-21). A review claiming otherwise is out of date.
- Built in stages.

## Moving on the server (learned from the game's sources, 2026-11-21)

Stage 3's base. In our own words; the sources are Keen's and are never quoted here.

- **Inventories sync themselves.** Each inventory is its own network object, streamed with its grid, and any change
  the server makes through the mod API reaches every player that has the grid: a player streaming it in later gets
  the whole contents then, and one not looking at it may get the change late, never not at all. So all moving is
  done on the server, and a player's machine only asks for a push or pull. On a player's machine a transfer does
  nothing.
- **Across a docked pair.** The mod API's transfer works between any two inventories, on any grids. The overloads
  taking item indexes have a `checkConnection` flag: on, it runs the conveyor test (path, tube size, the source
  block owner's access); off, there is no check at all. The mod always leaves it on, and adds no ownership check on the inventories items
  move between (it does check a player's access to the connector pressed, under Push and pull). A locked
  connector joins both conveyor networks, unless either side trades, so the checked transfer works across it too, once the game has
  recomputed them.
- **A transfer's true result is not what it returns.** It reports success once the connection test passes, even
  when nothing moved: the destination refusing the item, refusing everything, or full. It may also move only what
  fits. Compare amounts before and after.
- **Adding items** (`AddItems`) skips the destination's item rules and drops silently what does not fit: test with
  `CanAddItemAmount` first, which checks volume, mass and the rules. Volume, mass and slot limits apply only to
  constrained inventories, which every block's is.
- **Gases.** A tank's level is set with `IMyGasTank.ChangeFilledRatio`, with `updateSync` on so the game sends it to
  every player, as its own filling does. Changes smaller than a ten-thousandth of the tank are kept on the server
  until a larger one goes out.
- **Keep clear's trigger.** An inventory's base type (`MyInventoryBase`, whitelisted for mods) raises events as items
  arrive (`ContentsAdded`, `ContentsChanged`), and a connector collecting items or picking them up raises them on the
  server. It wakes on that event; it looks again on a 10-second rest only while something that raises no event holds
  it back.

## What the game does, for stage 3 (learned from the game's sources, 2026-11-21)

In our own words; the sources are Keen's and are never quoted here.

- **Where an action runs.** A player's own toolbar (character or cockpit) runs a mod's action only on that player's
  machine, never on a dedicated server; a listen host is both. A button panel, timer block, event controller or
  programmable block runs it only on the server. Activating a toolbar slot sends nothing over the network, so the
  client path needs the mod's own message, and one press never runs on both machines.
- **Lock and unlock.** `IMyShipConnector.IsConnectedChanged` fires on both connectors, on the server and on clients, as
  the lock flag flips; on lock it fires before the game links the grids and flags its conveyor rebuild, and before the
  second connector's back-reference is set. `OtherConnector` is also set while only Connectable, so check
  `Status == Connected`.
- **Trade mode** is read with the terminal property `GetValueBool("Trading")` (no API member). Throw out and Collect
  all are `IMyShipConnector.ThrowOut` and `CollectAll`.
- **Collect all** pulls items from the conveyor network into the connector (about 5% of its volume a tick, up to 90%),
  and does not pick up floating objects: with Keep clear on too, the two would pass items back and forth. So Keep
  clear does nothing while Collect all is on (decided overnight, for Mal to confirm).
- **Constructs.** `GridLinkTypeEnum.Mechanical` groups grids joined by rotors, hinges, pistons and wheel suspensions,
  never connectors. `MyAPIGateway.GridGroups.GetGridGroup(Mechanical, grid)` gives a group with `OnGridAdded`,
  `OnGridRemoved` and `OnReleased`; groups are pooled, so handlers come off on release.
- **Inventory events** live on `VRage.Game.Entity.MyInventoryBase` (open to mods; an `IMyInventory` casts to it):
  `ContentsAdded`/`ContentsRemoved` (item, amount), `ContentsChanged` (inventory). Items a mod adds raise no `ContentsAdded` (game test, 2026-11-22): Keep clear wakes on `ContentsChanged`. Its `GetItems()` is the live list,
  read-only, the cheap way to find a stack's index for a transfer.
  Inventory changes, and so these events, run on the main thread on a server: the game's worker threads only find
  conveyor paths and cut voxels, handing results back to the main thread (its sources, 2026-11-22). Only a mod changing
  inventories from its own parallel job would raise them elsewhere.
- **Sorters.** `IMyConveyorSorter.GetFilterList` (entries with `ItemId`, `AllSubTypes`; order not stable), `Mode`,
  `DrainAll`. No change event.
- **Counting** one type in an inventory: `IMyInventory.GetItemAmount`, one pass, no allocation. A transfer's amount
  null means the whole stack, cut to what fits; fractions of ores and ingots move to six decimals, counted items in
  whole units.
- **Cost.** Many transfers a tick send no packet each: an inventory is marked dirty and replicated once, and grid mass
  is updated once a tick. The real costs are each transfer's full conveyor search and the events every change raises.
  So whole stacks, or what fits, rather than many small moves.

## Reachability cache (agreed 2026-11-21)

Moving uses the game's conveyor check (Mal: "Of course it must"), cached and updated only when it has to be.

- What the game gives mods: no signal when a conveyor network changes, and only a per-pair check that searches the
  whole network on every call (its one-pass query is not open to mods). Reachability differs per item (sorter
  filters, the large-tube rule for items over 0.25 m) and per direction (one-way lines).
- Each job lists its construct's inventories in tiers (cargo first, then the rest, nearest the connector first) as it
  plans: a walk over the blocks, no search. Each locked connector pair caches which moves across it the game refused,
  per inventory pair and item type, and is dropped on undocking. Only refusals are kept (as built, 2026-11-21): the
  tiers already say what to try first, so a success teaches nothing.
- Events forget a pair's refusals, at most once a second: blocks added or removed, block ownership, grids split or merged
  (on every grid of both constructs, watched again on next use), subgrids joining or leaving, and faction changes (the
  session's faction event). Damage is left to the refusals' expiry, as welding raises it every tick. No move starts
  between connectors of one construct.
  Locking and unlocking start and drop the pair.
- Changes that raise nothing a mod sees: a sorter's filter, mode and switch, a connector's trading setting and switch,
  and a grid's power. Other blocks being off does not change conveyor paths. Each job compares the constructs'
  sorters and connectors with what the refusals were learned under as it plans, and forgets them on any difference;
  a change during a job is seen by the next plan. Power has no sign at all: refusals expire after a minute, so an
  inventory that becomes reachable that way may be skipped for up to a minute.
- Every item transfer runs the game's check (gases are set on the tank, outside it, and get their own check in
  stage 5), so a stale cache never moves what it should not: it decides only what is worth trying and in what order.

## Agreed with Mal 2026-11-24 evening, built the same night, not yet run in the game (overrides the sections below where they disagree)

- **One record per docking.** Each direction of a locked pair has its record for exactly as long as the pair is
  locked (made on lock, or as the load window ends for pairs restored on load; dropped on unlock). Mal: even Automatic
  off has a record, "the record says 'want nuthin', give nuthin''". Automatic off, trading or an unreadable setup
  means it plans nothing and is off the timetable; a press runs it one round. Only an error makes it rest (10 s, then
  a minute). Gone: `KeepOpen`'s opening, the 10-second wait after an end, the separate failure records, and the
  stage 3 rule that restored links start nothing. As built: `Moving/DockedPair.cs` holds a locked pair's two records
  (`MoveJob`) and its cache, made by `MoveJobs.Dock` and dropped by `MoveJobs.Drop`; trading and the two becoming one
  construct are looked at on the pair's own shift, once in 100 ticks (`MoveJobs.Check`), and at once on the next tick
  when a record finds the pair no longer linked. Only presses are saved with the world (`SavedMove` is two ids); a
  pair's automatic records come back with it.
- **A timetable as Sprocket's `Rota`** (`..\Sprocket\src\Sprocket.Host.SpaceEngineers\Framework\Running\Rota.cs`),
  written here as the mod's own code: the mod must run without Sprocket (Mal). A tick visits only what is due: idle
  records once at their sweep, woken ones a second after their last plan, moving ones every tick sharing the 10
  transfers, trading checked per pair once in 100 ticks. No pass over every record on any tick. As built:
  `Moving/Rota.cs` and `Moving/Shift.cs` (unit tested, `RotaTests`); every job (`IJob`) says when it is next due
  (`DueAt`), a tick steps only the active ones, and one not due goes back on the timetable, or off it until woken.
  Keep clear runs on it too.
- **Stock levels.** What a construct has promised out counts as its own until it leaves; what is promised in counts
  as held. A transfer out of a construct nudges the moves putting into it (at most once a second each), as a delivery
  into one nudges the moves taking from it. The same for every construct; the mod never knows station from ship.
- **Storage: the game's own systems** (Mal: "We don't write our own parser unless it's actually necessary"). Setups
  and saved moves are protobuf through `MyAPIGateway.Utilities.SerializeToBinary`, base64 in storage, the same bytes
  on the network; the text formats and parsers go (as built: `GameBinary`, `Setup/StoredSetup.cs` and its list and
  entry, `Moving/StoredMoves.cs`; tests describe setups in a notation of their own, `SetupNotation`, in each test project). Start clean: old text is not read (no backwards compatibility
  before a real release). The server still bounds what clients send (200 entries a list, unknown ids dropped).
- **Bad setups.** The window is where the rules live; a saved setup is not for editing by hand, and one that breaks
  the rules only has to not crash ("it's your own fault"). No error marks for it.
- **Setup groups.** Connectors on a construct share setups by group. Every connector starts in "Default". A group's
  setup is kept in one connector of it, its hero, as Sprocket keeps a program in one programmable block; the others
  hold none. The hero lost, the setup moves to another connector of the group. A split leaves each part a copy of
  each group with connectors on it. A join keeps groups as they are, identical ones becoming one; the smaller
  construct's differing Default is renamed after that construct's name as it was (its largest grid's), numbered
  "(2)", "(3)" only on a clash. Names are trimmed and case-insensitive ("  default" is Default); the first spelling
  shows. A group with no connectors is gone. Typing a new name starts the group as a copy of the setup the connector
  had; picking an existing group shows its setup, asking first if the draft was edited. No renaming for now. A total
  counts down once for the group; one player at a time holds the group's setup. In the window: "Setup group" with
  Lumel's ComboBox (1.0.0-beta.8) above the tabs, and a grey line "Shared by {count} connectors on {construct}" or
  "Used by this connector only" (Mal: "This can work"). The game's block groups were considered and dropped: a
  connector can be in several, made for other reasons. Every connector sharing Default from the start is kept for now,
  with Mal unsure it is the right default (2026-11-30: "is that a good default? I honestly don't know right now. ...
  We'll keep it this way for now"): changing one connector's setup changes every connector of its construct still in
  Default. Keep clear and Automatic stay per connector (Mal: "1 Per
  connector, yes"); a group shares only the lists.
  As built: the server alone sorts groups (`Setup/SetupGroups.cs`, `SetupGroup.cs`, `GroupNames.cs`), on the tick after a
  connector comes or goes or the game regroups a construct holding one; on the server `ConnectorBlock.Setup` is the
  group's lists, one object, so a total counts down once (game test `OpenExchangeGameTest.RunSharedTotal`). Each
  connector stores its group, its switches and, only as hero, the lists (`ConnectorBlock.ToStored`); the server tells
  every player each connector's storage as it changes (`SetupSync.Tell`), so a blueprint made on any machine keeps the
  lists. The player opening a screen is sent a `SetupView` first: its group with its lists, the names and member counts
  of the construct's other groups (left out where they would not fit a message), and the construct's name. Nothing can
  be lost unshown (Mal, 2026-11-24: "NOTHING can be lost unshown"): a name typed or picked is asked of the server
  (`GroupLookup`), which answers with the group's lists, holding it for that player too, or that the name is new, or
  that another player has it open; the window takes the group only on that answer, asking first where the lists were
  edited. The server keeps lists sent back only for a group whose lists it showed that player, or a new one, and
  otherwise says the changes were not kept. Holds are per group (`SetupHolds.IsHeldBeside`), a group looked up
  counting as held. A connector's lists set before its first sorting, or read from a save, are taken by a group made
  empty for it. A group looked up is let go as the screen names another. Known limit: the terminal does not show the
  group yet.

## Exchanges: normalize first, transfer later (agreed and built 2026-11-24; replaces the jobs below)

As built: everything is per construct, as the source of every move is a construct (Mal, 2026-11-24: "I thought it
would be obvious that it would be per-construct since the _source_ is the construct"). Each construct a move touches
has one record (`Construct`, keyed by the game's mechanical grid group, dropped as the game lets the group go): its
counts, shared by every move on it until a move changes it, and running totals of what is promised out of it and into
it, kept by each move as its promises change, so a lookup is one read however many ships dock. Each direction of a
docked connector pair is still a `MoveJob`, its two directions partners.

The loop rule (Mal, 2026-11-24, "Who's to say the connection is by just two connectors?"): constructs dock in chains,
hubs and rings, and by several connector pairs at once. For each type, every docked connector pair, both ways round,
whether or not a move is open on it (so a press and a later press back count as much as an exchange), is an arrow from
its giving construct to the other, where its two connectors' lists allow the type, judged from the lists alone; a type passes through a
construct from an arrow in to an arrow out where the construct both wants it below some stock and gives it above a
lower one (`TransferRules.PassesOn`). An arrow on a loop moves nothing of the type; two constructs sending it to each
other are the smallest loop, which is the stage 3 both-ways rule (`MovesBothWays`, kept for that case). Worked out per
type only after the network changed (`MoveJobs.IsLooped`). Judged from counts instead, an open exchange let a type go
one way on one sweep and back on the next (review, 2026-11-24). The game test `OpenExchangeGameTest.RunLoop` docks a
ship by two pairs whose lists would send steel round: none moves, and iron, on no loop, does; with the rule switched
off, 500 plates went round.

What others will put into a construct counts as held for its stock levels; what it has promised out still counts as its
own until it leaves, so a promise out that fails never leaves it above a stock level (review, 2026-11-24): refilling
what left waits for its sweep. A resting move lets go of its promises. A
transfer that moved something wakes every open automatic move taking from the construct it delivered into
(`MoveJobs.Delivered`, from the construct's record), not its own partner; a move busy moving is not stopped by it, but
normalizes again once its plan is done. A press on an
open exchange makes it the player's until carried out: it rests and retries while docked, and Automatic going off does
not end it. Docking is checked once a second, not every tick, and a pair ended by it forgets its refusals; each
transfer also checks the pair is still locked to each other, two constructs, with setups this version reads.
Every locked pair is kept in a list until it unlocks, and once a second (`MoveJobs.KeepOpen`) every direction of a
pair with both connectors Automatic that has no open move opens: one with nothing to move as it docked, one a press,
trading, a failure or Automatic going off ended, and links the game makes again as a world loads, once its load window
is over. That changes the stage 3 rule that restored links start no exchange: with exchanges open while docked, a pair
docked when the world saved is open after loading too (2026-11-24, for Mal to confirm). A type with nowhere to go
lets go of its promise at once, so one full ship never keeps others from a station's stock. A direction whose move
failed opens again only after 10 seconds, then a minute, and a pair with a setup this version cannot read stays closed. Any
end waits 10 seconds before its direction opens again, so an end that would recur at once costs little. Known limit:
a setup or trading change, or a docking elsewhere, that makes or breaks a loop reaches other open moves only as they next normalize, within
the 30-second sweep.
The game test `OpenExchangeGameTest` docks a welder ship at an empty station, then a cargo ship elsewhere on it, and the
welder ship gets its plates with no press. The game test measuring many docked pairs is `PerformanceGameTest`, a run of
its own (`-Only performance`): the worst case Mal asked for (2026-11-26: "an unnaturally large base"), 40 ships at one
base whose 1600 small cargo containers hold 11200 stacks of 57 item types, docking at once, idle a minute, all pressed
at once, and undocking. The mod counts its costly steps and times its update and their parts (`Moving/WorkCounts.cs`,
`MoveJobs.Counts`); the test reports them per phase and checks that idle records move nothing, plan only at their
sweeps and are visited only when due, and that moving averages at most 2 ms a tick. First run (2026-11-26): 11 ms a
tick while moving, 64 ms at most, as every transfer had the base counted again (1800 passes of about 1 ms in 2 s) and
ten conveyor searches a tick cost 0.6 ms each, the game's own. Now counts change by what moved and last a second, walks
over a construct's blocks are shared within a tick (`ConstructWalks`), and the tick's work stops after 1 ms: moving
averages 1.3 to 1.5 ms a tick, 5 ms at most once warm (one search of the game's can take 5 ms), idle 0.1 ms; the 40
ships are served in about 15 s instead of 2. The first moving of a session has one step of 30 to 40 ms, its
code's first run: one ship docked first at a small station of its own took it all (27 ms), and 10 ships docking after
it peaked at 4.7 ms a tick, against 33 ms without it (2026-11-26). Its slowest parts were the mod's planning (10 ms) and
listing (7 ms), and the game's first conveyor search and transfer (5 ms each). Warming the code as the world loads was offered and declined (Mal: "No
we'll risk it"). Of the three costs a review flagged, loops (2 searches) and the network (1 listing)
cost nothing measurable; each direction still lists its station once a sweep (306 listings a minute idle, 0.6 ms each,
spread out).

Mal, 2026-11-24: one exchange, not two jobs: "Normalize request: What goes to A, what goes to B? Run transfers." Where
this and the stage 3 notes below disagree (two jobs a docking, the both-ways rule, topping up on docking only), this
section holds.

- **One exchange a docked pair**, both directions, while the pair stays locked and both are Automatic. A press of Push
  or Pull is an exchange in one direction only, and the two directions meeting are normalized the same way.
- **Normalize.** For each item type, from both sides' lists and counts, decide its direction and amount. A count is
  what a construct holds less what other open exchanges have reserved on it, so a station serving two ships promises
  its spare once. Where both directions would move a type, nothing moves (for now; netting the difference, and
  balancing "all" against "all", are parked: Mal, "it feels like a trap since storage will likely differ"). Judged from
  the lists, as the both-ways rule below, so a type never reverses while docked and nothing bounces.
- **Reserve.** What the plan takes out of and puts into each construct is booked per exchange, and counts against
  every later normalizing, until the exchange's plan is done, it undocks, or it fails.
- **Transfer, with a fallback.** Before each transfer the count is taken again (as built, 2026-11-26: a count lasts a
  second, changed meanwhile by what the mod moves; the transfer reads the live stack), and the least of what is left of
  the plan, what is there beyond others' reservations, and what fits moves. Players, drills, assemblers and other mods
  take and move items regardless (Mal: "there must be a failover"), so what cannot move is let go from the
  reservation, not chased. Totals count down only by what moved.
- **Open while docked** (Mal, 2026-11-24, replacing "tops up on docking only"): a done exchange stays open, idle, and is
  normalized again when it may have something to move: at once, at most once a second, when the mod delivers into its
  construct (ship B unloading steel at a station tops up ship A waiting for it); and on a slow sweep, every 30 seconds
  for each open exchange, for what arrives any other way. Not on inventory events, which assemblers and refineries
  raise without end.
- **Performance** (Mal: "we must be _oh_ so careful with this, because inventory movement is notoriously performance
  heavy"): an idle open exchange costs nothing between its triggers; normalizing counts both constructs in one pass and
  searches no conveyors; a construct is counted once a second however many exchanges share it (once a tick before the
  performance test); triggers are bundled per exchange; sweeps are spread over the ticks, each exchange at its own
  offset; counting passes and transfers share one budget, 10 a tick and 1 ms of it after the first step; amounts below the noise floor never start a transfer. Measured by
  `PerformanceGameTest`, above. Server admins may change the 1 ms (Mal, 2026-11-26: "we could - and should - allow
  server admins to adjust that setting"): `ConnectorExchange.ini` in the mod's storage of the world, `[Moving]`
  `millisecondsPerTick`, 0.1 to 16, read on the server as the world loads and written there with its default where
  missing (`Moving/MovingSettings.cs`). Persisted, never to change: the file's name, section and key.
  **Admin window** (Mal, 2026-11-30, as Sprocket and LINK have one): an "Admin..." button in the connector's terminal
  (`ConnectorExchange_Admin`, fixed once released; no toolbar action), shown only to an admin, or higher, with creative
  tools on or in a creative world (`AdminDesk.IsAllowed`, the test Sprocket and LINK use; the game tells a mod of
  creative tools only through copy and paste being on). The server takes an ask only from a player ranked admin. The
  window (`Admin/`) sets the budget in a number box (Mal: "Number box"), taken at once and written to the ini, and shows
  the server's last second, told once a second only while an admin watches: the mod's update time (average and
  longest), the ticks moving stopped with work left (`WorkCounts.Limited`), transfers tried, and locked pairs and how
  many exchange. Mal on the stats: "a great idea for _all_ these mods. Spread it!" (told to sprocket-main and LINK).
  Not yet run in the game; `SprocketConnector.Shots` draws it (`admin.png`, `admin-waiting.png`).

## Push and pull (agreed 2026-11-21)

- **Automatic** (Mal, 2026-11-21: "this is all intended to be fully automatic"): the mod itself runs one exchange
  as two connectors lock, both ways (A's offers against B's requests, and B's against A's). It tops up stock levels
  on docking, not for as long as the ship stays. A terminal checkbox, Automatic, on by default and saved with the
  setup, turns it off for a connector; an exchange runs by itself only if both connectors have it on (Mal,
  2026-11-21), so either owner can make every exchange a manual one. Locks in the first five seconds after a world starts
  are taken as links the game makes again on loading, and start no exchange; a ship pasted already docked later counts
  as docking (accepted overnight, 2026-11-22). One exchange a docking, however late the second connector's event comes.
- "Push" and "Pull" are terminal actions on the connector (toolbars, button panels, timer blocks, later Sprocket),
  whatever Automatic says: by hand where it is off, and to exchange again while docked. No terminal buttons for them
  (Mal, 2026-11-21).
- **Access follows the game's rules** (Mal, 2026-11-21). An action run on the server (timer blocks, programmable
  blocks, button panels, a host's toolbar) starts the move with no player check: the game applied its own rules
  when the block's toolbar was set up, and an owner who puts Pull on a button panel anyone may use lets anyone pull.
  On a player's machine an action sends one message (connector and direction), with no reply; the server moves only
  for its sender, as the network reports it and never an id in the message, with terminal access to the connector
  pressed (the setup screen's test). Either way the connector must be locked to another and both setups readable.
  Access to the other side is not needed: its lists are its owner's consent.
- **Ownership direction.** The game's check is against the owner of the block items leave: for Pull on A the items
  leave B, so B's owner's standing with A's blocks decides, besides B's lists.
- **Trade mode.** The game joins two connectors' conveyors only when neither trades, and refuses a trading connector
  as a conveyor endpoint: items cross it only by the game's trade screen. So with trading on either side nothing
  moves, by the game's own check, and the mod adds nothing to it.
- No feedback in stage 3 but the items arriving; a "last push" line in the connector's terminal may come later.
- **Amounts.** Per item type the amount is the least of what is offered, what is wanted and what fits; nothing moves
  at 0. Offered, with H held by the source construct: only-these gives All H, Hold back n max(0, H - n), unlisted 0;
  all-except gives unlisted H, None 0, Hold back n max(0, H - n). Wanted, with D held by the destination:
  only-these gives All no limit, Stock n max(0, n - D), unlisted 0; all-except gives unlisted no limit, None 0,
  Stock n max(0, n - D). A Total n offers min(H, n) and wants n, whatever is held (only-these lists only), and
  each transfer counts both sides' totals for the item down by exactly what moved, removing one used up (stage 4), so
  no total is ever sent twice. A whole kind is All (None in all-except); where a saved setup holds an item beside its
  kind, the item's own entry wins. A connector with no setup offers and requests nothing, so pushing to a ship
  without the mod moves nothing.
- **Both ways.** An item type that both directions' lists would move moves in neither, for an exchange and a press
  alike: the two sides' lists contradict each other, and moving it would only send it back and forth. Judged from the
  lists alone (each would send it to the other at some stock), never from what is held, so no later count lets it
  go back.
- **Where.** Items are taken from and put into inventories by the tiers (cargo first, then every other inventory,
  nearest first), with no exceptions for what is taken (Mal, 2026-11-21: "No such limitations. If they don't want
  those gone, they must not set that up."): a reactor's uranium or a turret's ammo goes if the lists say so. Nothing
  is ever put into a connector, or into a production block's output inventory, which the game fills only from the
  block's own work (as built overnight, for Mal to confirm). A block with "Use conveyor system" off is neither taken
  from nor put into, by any move or Keep clear (Mal, 2026-11-26; `Moving/ConveyorUse.cs`, read before each transfer from
  the block's terminal switch, as the game's conveyor check ignores it; its contents still count toward stock levels).
  Gas tanks report it off in code with no switch to show for it, so the switch, not that, decides. Every move is the game's transfer, never adding items,
  so each inventory's own rules decide what it takes.
- **Jobs.** A direction of an exchange, or a press, is a job on the server, keyed by the connector pair and the
  direction: Push on A and Pull on B are the same job, and an automatic exchange is two jobs. A press for a job
  already waiting or running joins it: the job becomes a pressed one and plans again. No job starts where one side
  offers nothing or the other requests nothing (no setup costs nothing), where either connector trades, or between
  connectors of one construct. A job first waits until the game reports the two sides connected (it joins their
  conveyor networks only at a later rebuild), checking once a second for the first 10 seconds and every 10 seconds
  after, until undocking. A job's plan is only the item types that may move: before each transfer that type's amount
  is worked out again from live counts of both constructs, and every job's counts are forgotten after each transfer,
  so jobs running at once (a station serving two ships) never overshoot a hold back or a stock level. A few
  transfers a tick run across all jobs, each a full conveyor search, starting at 10 calls a tick and tuned in the
  game; each goes straight from a source inventory to a destination inventory and is checked by the amounts before
  and after. A type no inventory can take now (full, or refused) is passed over; once none can go, an automatic job
  rests 10 seconds once and then ends, as it tops up on docking only (the rest lets a refusal just after the
  conveyors join pass), and a pressed one rests 10 seconds and tries again while docked; a rest holds against grid
  changes, and a press or setup change ends it. A job ends
  when no type has anything left to move, on undocking, or when either side starts trading. A setup change, or
  Automatic going off for an automatic job, makes it plan again or end.
- **Saved with the world** (Mal, 2026-11-24, as Sprocket saves its runs): the jobs under way as the world saves are
  written to the mod's carrier (`Moving/Carrier.cs`), an entity of its own with no model that the game sends to no
  client and keeps in its backups; a world variable would reach every player who joins, and a block's storage travels
  with its blueprints. Only each job's two connectors, its direction and automatic or pressed are kept
  (`Moving/SavedMoves.cs`, text with a format line), never amounts, which are always counted afresh, nor a job's
  rest: a resumed job plans, and rests, as a new one. Written in the session's `GetObjectBuilder`, which the game calls
  as it saves and also as a player joins (its sources); the carrier is made in an update, with the world's first job,
  never there, so a world that never moved anything has none. Read in `BeforeStart`, and taken up once a second from
  the end of the five-second load window for 30 seconds, as the game links docked pairs again: each only where both
  connectors are locked to each other with readable setups, and an automatic one only while both are still automatic;
  it then waits for the conveyors to join as on docking. Saved text this version cannot read, as a newer one's, is kept
  as it was until a job of this version's is saved over it. A save in the tick a world's very first job starts, before
  the next update makes the carrier, does not keep that job. Open, older than this: a pair the game links
  again only after the five-second window counts as docking, and exchanges; one with a saved press then also runs that
  exchange beside it. Telling such a late link from a real docking was tried and dropped (2026-11-24): every way found
  had holes, for a case not yet seen in the game. Persisted, never to change: `Carrier.Key` (claimed in
  `Content/Data/EntityComponents.sbc` beside the setup's key), the variable `sprocketconnector.carrier`, and the
  format's words.

## Sprocket's mod API

- The wrapper is the package `Mal.MdkModMixin.SprocketModSupport` (1.0.0-beta.2 since 2026-12-01; before that a shared
  project imported by path). Texts given as a `MyStringId` reach each player in their own language.
- A mod's blocks are named by block type and subtype only, never by interface and never by a test on a single block.
- Events first; polling only where the block has no event.
- Nothing is published before a game test.

## Stages (agreed 2026-11-20)

1. Project skeleton and the docked construct name: the connector's read-only terminal property `DockedConstruct`,
   whose id never changes once released. Written; not yet game tested.
2. Setup data: offer and request lists, their modes, counts and "ever" entries; saved on the block, synced, edited
   on a basic setup screen. Built, and tried in the game by Mal (2026-11-24: "The setup screen _is_ tested in the
   game"). A gas's Stock and Hold back are percentages only, for now (Mal, 2026-11-27: "I genuinely don't know. So we'll start
   with percentages for now."); litres would be one more value on the entry, so adding them later breaks no setup. If they come, they come
   for every gas amount, Stock and Hold back alike (Mal, 2026-11-27: "it'll be for everywhere though").
3. Item push and pull: the automatic exchange on lock, with its Automatic checkbox, and Push and Pull as terminal
   actions (toolbars, button panels, timer blocks; no terminal buttons), and Keep clear's moving: the mod works on its own, without Sprocket
   (Mal, 2026-11-20), and Sprocket is one more way to call them. Built 2026-11-21 to 22; its automated game tests pass
   (SprocketConnector.GameTests), and the stage 3 checks listed below are still to be done.
4. "Ever" entries counting down and deleting themselves. Built 2026-11-24. Each transfer counts the totals down on the
   server (`TransferRules.CountDown`); the players are told the counted setups at most once a second
   (`SetupSync.Update`), never a message a transfer. A screen open meanwhile: the server notes the setup it showed as the
   screen opens, and as it closes, totals the player left as shown keep the server's value, or stay gone if used up
   (Mal, 2026-11-24, `ConnectorSetup.KeepCounted`); a total the player changed or added is the player's. A total's least
   is one counted item, or 0.000001 kg of an ore or ingot (Mal, 2026-11-24: the game keeps them to six decimals), and
   a remainder below a kilogram is kept as it is on reading. Gas totals wait for stage 5. Below 0.01 kg an ore's or
   ingot's amount is noise and does not move, except a total's last remainder, which moves down to 0.000001 kg.
   A used-up total always goes; where a saved setup also holds the item's whole kind (which the screen never makes),
   the kind then covers the item, as the list says (decided 2026-11-24, for Mal to confirm; keeping it as a total of
   0 was tried and dropped for the dead rows it left).
   Known limit: an edit that lands on the number shown (a total of 50 removed and added again at 50) reads as no edit,
   so it takes the server's count; telling them apart would need the screen to mark edited entries.
5. Gases. Next (Mal, 2026-11-26: "Very important one"). A tank switched off or set to Stockpile is never a source
   (Mal, 2026-11-26: "Make sure you respect stockpile and on/off for tank sources").
   Agreed 2026-11-27: the mod moves gas itself, taking it out of source tanks and putting the same amount into target
   tanks by their fill ratio (`IMyGasTank.ChangeFilledRatio`, which ignores on/off and stockpile, so the mod checks them),
   at the game's own pace: at most 5% of a tank's capacity a second into each tank and out of each, the cap the game
   puts on every tank's filling, stockpiling ones included (its sources). Mal: "If yes, then I'm happy with that."
   A tank that is off, not working or unpowered neither gives nor takes; a stockpiling one takes but never gives.
   Only tanks on the connector's conveyor network take part (Mal, 2026-11-27: "Gas needs a connected conveyor to
   transfer. It doesn't teleport."): a mod cannot ask the game's gas network, so a tank counts where its own inventory
   has a conveyor path to its construct's connector's (`IsConnectedTo`), checked as the construct is listed, not each
   tick. A game test is to show whether that check is stricter than gas anywhere, as at a sorter.
   A gas's Stock and Hold back are fill percentages of the construct's joined tanks of that gas together (on the
   connector's conveyors, on, working and powered, stockpiling ones included): what they hold against what they hold
   when full, never each tank's own level (Mal, 2026-11-27: "that's what the percentage means"). A Total is litres.
   Gas moves as the game moves it (Mal, 2026-11-27: "we will mirror the _game._"): the game changes a filling tank's
   level every tick on the server, and sends it to players each time it crosses another 0.01% of the tank (its sources),
   so the mod steps every tank it fills or empties every tick, a sixtieth of the 5% a second, with `updateSync` on. All
   joined targets fill at once and all joined sources give at once, each within its own cap, shared evenly where the
   sources give less than the targets take. It counts against the tick's moving budget.
   With the world's Oxygen setting off, the game's oxygen tanks store nothing, neither filling nor giving (the tank's
   own code; not the pressurization setting), so the mod moves no oxygen there; other gases move. Setting a level
   ignores the world setting, so the mod checks it.
   As for items (Mal, 2026-11-28: "Yes"): a gas Total counts down by the litres moved and goes when used up; the loop
   and both-ways rules hold per gas; exchanges, presses, sweeps, wakes and promises work alike; trading moves none.
   As built 2026-11-28, game tested the same night (all pass): a record plans the gases its side's joined tanks hold beside the items
   (`MoveJob.Plan`), counts them live from each side's own joined tanks (`ConstructSide.GasHeld`, `GasCapacity`), as
   which tanks are joined hangs on the connector, and a gas step (`MoveJob.MoveGas`) moves one tick's worth across every
   joined tank at once, within each tank's pace (`TankFlows`, shared by every move, a tank stepped less than every tick
   taking up to a second's worth it missed). The rules for tanks are `TankUse`. A side lists its tanks with the
   construct, one conveyor search a tank; Keep clear lists none. The game test is `GasExchangeGameTest`
   (the runner's `-Only gas` runs it with `ConveyorSwitchGameTest`, which proves a reactor with its switch off keeps its
   uranium and gives it once on): a small hydrogen tank fills at the game's pace (201667 L of a million in 4 s), the
   station gives litre for litre what the ship gets, a stockpiling or switched-off tank gives nothing, and a total of
   100000 L moves exactly that and goes. The game's own flow and the mod's are not added up: a tank both fill may take
   more than 5% a second.
   From the game's sources: a locked connector already joins both sides' gas network (one resource distributor for the
   grids, gas needing a conveyor path, small tubes included). The game itself moves no gas between two plain tanks across
   a lock: with no setups, a full station tank and a half-full ship tank stayed as they were for 6 s docked (game test,
   2026-11-28). A small reactor's conveyor port is below it, not at its sides (the same test).
6. Sprocket integration: push and pull as Sprocket actions, and whatever the mod API lacks, asked of `sprocket-main`.
   Sprocket is not a concern until the connector mod works on its own (Mal, 2026-11-20). `sprocket-main` holds the
   agreed `docked ship` change (read `DockedConstruct`) until then: tell it when the mod is well along.
   Mal, through sprocket-main (2026-11-29): this mod is the worked example in Sprocket's mod API guide, for later than
   the next release, as it needs new Sprocket features first. Proposed: whitelist
   `DockedConstruct`, Automatic and Keep clear; push and pull as awaitables (done when the direction has nothing left,
   failing on unlock, trading or an unreadable setup, stuck while what is left is full or refused, a stop dropping the
   press); read-only setup group and exchanging state; signals docked, undocked and exchange done. Sprocket runs a
   mod's values, actions and signals on the server, so these fit (a mod may perhaps mark an action to run on the client
   later). A one-off fetch(item, amount) is for later, not the example. The namespace is `malware.connector_exchange`,
   fixed once released. The API gets no item type, and the example offers no item functions at all: none built from
   text or other types either. Mods adding their own types, lists and editors to Sprocket is definitely later; the
   guide explains only what is supported, so the example is the values, push and pull, and the signals. Nothing is built until Mal says go; sprocket-main sends the
   import path then. The path import is for building only: before a Bleeding Edge with stage 6 goes out, the API's
   package is published and the mod takes it from there (Mal, 2026-11-29: "obviously the package will need to be
   published too"), and Sprocket's side reaches players. Mal wants stage 6 in the first publicized Bleeding Edge.
   **The Workshop page's Sprocket section** is one short paragraph since 2026-12-03 (Mal's page rule, under
   Workshop above): what Sprocket programs can do with connectors, by example, and that it needs Sprocket's Bleeding
   Edge. It lists no functions and no plans (the 2026-11-30 "more is planned" line went with the rewrite); keep it in
   step only where a change alters that example or the requirement.
   Released 2026-12-03 with Sprocket's Bleeding Edge (1.2.0-beta.1, uploaded from `update` at 6e42062f, format alpha
   6; its mod code is cb0eb273's, the commit between only README and Workshop text, per sprocket-main), tested after
   the switch back to the public game on the DS (28, 3 after reload, With Sprocket 5 on the cb0eb273 pack) and
   joined (10 and 18). The mod API guide (https://malforge.github.io/spaceengineers/sprocket/) uses this mod as its
   worked example.
   Game tested 2026-11-29 in the client (`SprocketGameTest`, `-Only sprocket`, on the world the world writer makes with
   `--sprocket` and an appdata holding Sprocket's local Bleeding Edge build): all 6 pass. Docking starts a program's
   sequence, its push completes, a push from a station offering nothing fails `nothing_listed` into the program's catch,
   and with the ship full the push waits and completes once room is made. Sprocket first passed over `DockedConstruct`, as
   it read only text properties the game types StringBuilder; fixed on Sprocket's side, and the rerun's log is clean.
   Built: `Automation/SprocketSupport.cs`, against the copy of Sprocket's API in
   its `expression-drag` worktree, the one its package will be made from (`Sprocket.ModSupport.projitems` imported by
   path; sprocket-main, 2026-11-29: the copy on `update` is older, and a mod built on it is not heard by that Sprocket). A press reports its end to whoever waits
   (`MoveJob.PressEnded` with a `PressEnd`, `PressRested`); a stop from Sprocket drops the press (`MoveJob.Unpress`), and
   an automatic exchange carries on. `MoveJobs.PairDocked`, `PairUndocked` and `Exchanged` raise the signals; docked is
   not raised for links the game makes again as a world loads. `is_exchanging` is synced (Mal, 2026-11-29: "it needs to be
   synchronized, if it's to be visible on the client"), as Sprocket's editor reads a value on the player's machine: the
   server keeps `ConnectorBlock.IsExchanging`, true while either direction of its pair has something planned and is not
   resting, looked at after each step (`MoveJob.LookExchanging`), and tells every player as it changes; a player's
   machine asks once per connector as it first updates there, so joins and streaming learn it (`Moving/ExchangingSync.cs`). Every name and failure is a key in `MyTexts.resx`
   (`SprocketConnector.Sprocket.*`). Persisted, never to change once released: the namespace, and the ids `setup_group`,
   `is_exchanging`, `push`, `pull`, `docked`, `undocked`, `exchange_done`, `not_docked`, `undocked`, `trading`,
   `nothing_listed`, `stopped_elsewhere`.

Toolbars over the network, as Sprocket has proved in the game (sprocket-main, 2026-11-24): a ship's toolbar (cockpit,
control seat, remote control) runs an action only on the pressing player's machine and sends nothing, so the mod's own
message is needed, and the server must check the sender may use the block, as it does; a button panel pressed by a
client and a sensor run it on the server. Toolbars are toolbars (Mal, 2026-11-25): they work the same for every block,
so what Sprocket proved holds here, with nothing more to check per block.

To check in the game before stage 3 counts as done: how long the conveyor rebuild after a lock
takes. Checked on a dedicated server (2026-12-01): a player's press on a connector they may not use moves nothing, and
a world saved with a pressed move resting on a full hold takes it up again on loading and sends no player the carrier.

Licensed MAL-SEMods 1.0. Repository: `malware-dev/SprocketConnector`, public since 2026-12-03.
