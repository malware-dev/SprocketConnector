# Sprocket Connector

A Space Engineers mod, the second integration mod for Sprocket Automation (`..\Sprocket`) after Hover Repulsors: it
plugs into Sprocket through Sprocket's mod API, and Sprocket depends on it, so it is always installed beside Sprocket.

Name not settled (2026-11-20). Mal named it Sprocket Connector because Sprocket will list it as a dependency, so
players meet it in their mod list beside Sprocket. But Sprocket is an advanced mod many never use, and they would come
to this one for its connector features alone, by search, so a name that stands on its own matters too. Also proposed: Malware's Connector Exchange, Sprocket Connector
Exchange. Nothing renamed yet. Settling it
touches the license line, the terminal ids and channel name (fixed once released), and on Mal's word the repo name.

## What it is for (settled with the maintainer, 2026-11-10)

- **Push and pull across a connector.** Taking items from, or sending items to, a docked construct, with the docked
  side's logic approving or rejecting each request. The connector gets a setup screen of its own.
- **The docked construct's name.** A read-only terminal property, read on every call and never cached: the largest grid
  (most blocks) among the grids joined to the other connector's grid by pistons, rotors and hinges, never by
  connectors. A locked connector joins the station's terminal group, so the game's own name for the remote side would
  be the station's.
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
- A connector with no setup behaves exactly as one without this mod.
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
- The picker lists every item the game marks Public, Enabled and CanSpawnFromScreen, and every gas: those flags drop
  only what is no real inventory item (trees, retired items). Nothing is left out by type (Mal: they are all valid).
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
- **Keep clear** (Mal, 2026-11-20): a checkbox in the connector's terminal, saved with the setup. Whatever ends up in
  the connector's own inventory is pushed to a nearby inventory on the same construct, on the inventory's change event,
  on the server. The setting exists; the moving is built with stage 3.
- Inventories are tried in tiers (Mal, 2026-11-20, from his earlier logistics mod): cargo containers first, then every
  other inventory of the construct's conveyor system, nearest first within a tier. An inventory's own constraints
  decide what it takes, so a reactor takes only fuel. The same tiers place what a push or pull delivers into the
  receiving construct (Mal, 2026-11-20).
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

## Sprocket's mod API

- The wrapper is `Sprocket.ModSupport` (`..\Sprocket\src\Sprocket.ModSupport`), to become the package
  `Mal.MdkModMixin.SprocketModSupport`. Until then it is imported as a shared project by path.
- A mod's blocks are named by block type and subtype only, never by interface and never by a test on a single block.
- Events first; polling only where the block has no event.
- Nothing is published before a game test.

## Stages (agreed 2026-11-20)

1. Project skeleton and the docked construct name: the connector's read-only terminal property `DockedConstruct`,
   whose id never changes once released. Written; not yet game tested.
2. Setup data: offer and request lists, their modes, counts and "ever" entries; saved on the block, synced, edited
   on a basic setup screen.
3. Item push and pull, as terminal actions (buttons, toolbars, timer blocks): the mod works on its own, without
   Sprocket (Mal, 2026-11-20), and Sprocket is one more way to call them.
4. "Ever" entries counting down and deleting themselves.
5. Gases.
6. Sprocket integration: push and pull as Sprocket actions, and whatever the mod API lacks, asked of `sprocket-main`.
   Sprocket is not a concern until the connector mod works on its own (Mal, 2026-11-20). `sprocket-main` holds the
   agreed `docked ship` change (read `DockedConstruct`) until then: tell it when the mod is well along.

To check in the game before stage 2 counts as done, as no review or shot can: the setup window over the open terminal;
item icons drawn from their definition ids; the picker's plain, Ctrl, Shift and double presses, and a press on a row's
box counting once; one player at a time per screen, and the lock released on disconnect; Keep clear redrawn when the
server's value arrives; a connector's setup read on a pasted or streamed grid; a grid split or merge keeping the
connector the same block, so a screen open over it keeps its lock; the setup text staying within the game's network
message size; and a second world loaded in the same game run getting the terminal controls once.

Licensed MAL-SEMods 1.0. Repository: `malware-dev/SprocketConnector`, private.
