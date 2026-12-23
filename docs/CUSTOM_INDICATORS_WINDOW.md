# The Custom indicators window

Cody, 2026-12-22: "the custom scripts should be a cohesive unified easy to use interface. someone
should be able to save their scripts", and of the proposed one-list-one-editor layout: "2 tabs and the
list filtered to the indicator type, pine or C#. that's the only difference". The window was "Custom
Scripts"; Cody chose the name **Custom indicators**, since everything in it makes an indicator.

Status: built 2026-12-22. Replaces the two different layouts of 2026-12-22 (the Pine tab of phase 7
and the older C# tab).

## What the user meets

Alt+Comma (unchanged) opens the dialog "Custom indicators". It has two tabs, **Pine Script** and **C#**,
and both tabs are the same panel. The only differences are which saved indicators the list shows, the
language the source is checked as, and a few words (below).

Each tab, top to bottom:

1. **The list.** Heading "Saved Pine indicators (N)" / "Saved C# indicators (N)", always there. Under
   it the listbox "Saved Pine indicators" / "Saved C# indicators" (one Tab stop, Up/Down/Home/End
   select), or, when there are none, the paragraph "None saved yet. Paste a script below, or choose
   Import." Each option says its name, then "not running" first when it cannot load, then where it
   is: "RSI Bands, not running, on 2 charts" / "RSI Bands, not on a chart". Enter, or the **Open** button
   beside the list, puts the selected indicator in the source field. **New** empties the field for a new
   indicator. **Import** and **Export** are the pair for files (below). These four are a group, "Saved
   indicators actions".
2. **The source field.** One multi-line field, labelled "Source of {Name}" when an indicator is open and
   "Source of a new Pine indicator" / "Source of a new C# indicator" when not. No spell check, no
   autocapitalise, no wrap (so line and column match what F8 says); Tab leaves the field.
3. **The buttons**, all acting on what is in the field: **Check**, **Save**, **Add to chart**,
   **Delete**, **View log**, as the group "Indicator actions". The row is the same on both
   tabs. Buttons that cannot act yet stay focusable and give their reason (the existing GatedButton):
   Export with nothing selected in the list: "Choose an indicator from the list first." ("Nothing is saved yet." when the list is empty); Delete on a new
   indicator: "Save this indicator first."; Add to chart without a chart:
   GatedButton's existing wording; View log on the C# tab: "C# indicators have no log." Check and Save
   are never disabled: on an empty field they say "Nothing to check." / "Nothing to save."
4. **The status line and the Check result**: what it draws, problems with line and column, F8 /
   Shift+F8 in the field (unchanged from phase 7), on both tabs.

## What each button does, both tabs

- **Check** checks without saving. Pine: parse and bind (as now). C#: compile. The result lists
  problems by message, line and column; activating one, or F8 in the field, moves the caret there.
- **Save** checks first. A script with problems is not saved: "Not saved. 3 problems. The first is on
  line 4, column 9. Press F8 in the source field to go to it." A new indicator is added to the list and selected; an open one is replaced, keeps its
  identity and recalculates every chart it is on. The name comes from the script itself (Pine:
  `indicator("title")`; C#: `DisplayName`). Says "Saved {Name}. Now {N} saved." plus, when on charts,
  "Updated on {N} charts.". C# Check and Save results are spoken, as Pine's are (C# Compile was silent).
- **Add to chart** saves, then adds to the focused chart; the dialog closes and says "Added {Name}: ...".
  Pine scripts with `confirm=true` inputs open the Set inputs dialog first (unchanged).
- **Import** (beside the list) picks a file (Pine: `.pine` or `.txt`; C#: `.atpkg`), checks it and
  saves it at once: it joins the list, is selected, and is in the Add indicator dialog (Alt+A) from then
  on, like any saved indicator. Says "Imported {Name}. Now {N} saved. It is selected in the list." A
  file with problems is not saved: its source goes into the field as a new indicator with the problems
  shown, "Not imported. {N} problems. The first is on line L, column C. Its source is in the field as a
  new indicator. Press F8 to go to the first problem." A file whose source is already saved is not saved
  twice: "{Name} is already saved, so it was not imported again. It is selected in the list." (A Pine
  export whose id is already taken by a different source is a new indicator: the library gives it a new
  id, as it does today.) Import asks the unsaved question first only when the
  field is unsaved and the import will put a source into it (a file with problems).
- **Export** (beside Import) downloads the indicator selected in the list (Pine: `.pine` text with the
  id line; C#: `.atpkg`) and says "Exported {Name}."
- **Delete** asks inline (phase 7's question, on both tabs): "Delete {Name}? This cannot be undone."
  plus, when on charts, "It is on {N} charts: {list}. They keep it, marked not running.", plus, with
  unsaved edits, "Your unsaved changes will also be lost.". Escape cancels. Then "Deleted {Name}. {N}
  saved."
- **View log** opens the script's log (Pine, unchanged). On the C# tab it gives its reason instead.

## Opening another indicator with unsaved changes

Moving through the list never changes the field. The field is unsaved only when its text differs from
what was last opened or saved. Open, New, Import (when it fills the field), or closing the dialog (Escape or Close) while it
is unsaved asks inline first, a group named by its question, the way Delete does:

- "{Name} has unsaved changes. Save them before opening {Target}?" ("This new Pine Script indicator" or "This new C# indicator has unsaved
  changes. ..."; "... before starting a new indicator?"; "... before importing {file}?"; "... before
  closing?")
- Buttons **Save and continue**, **Discard changes**, **Cancel**. Focus goes to Save and continue.
- Save and continue with problems does not continue: the question closes, the status says "Not saved.
  N problems. ...", focus returns to the field.
- Escape is Cancel and returns focus to the control that asked (Open, New, Import, Close; the
  field for Escape).

## Keys and focus

- Alt+Comma opens on the tab used last (Pine the first time) with focus on the list, or in the source
  field when the list is empty (pasting costs no Tab). The Go bar's PINE opens the Pine tab with an empty new
  indicator and focus in the source field (unchanged).
- Escape backs out of the innermost layer (an inline question, the log), then closes the dialog, through
  the dispatcher as phase 7 does.
- After Import the focus goes to the imported indicator in the list (to the field when it had problems).
- After Save the focus stays on Save; after Delete it goes to the list (or the field if the list is now
  empty); after Open it goes to the field with the caret at the start and says "Opened {Name}. {N}
  lines."
- Tabs: the tablist "Indicator languages", tabs "Pine Script" and "C#", roving tabindex (today both tabs
  are Tab stops). The hidden tab's panel is not rendered, so the two panels never share ids.
- Spoken results go through the app's speech (the Interface channel) and are also shown in the status
  paragraph, which is not a live region, so nothing is said twice.

## What stays as it is

The two stores (Pine: `PineScriptStore`; C#: the `scripts.custom` setting), the Pine library and
engine, the C# compiler and its sandbox, the iOS refusal of C# (its existing message), the Set inputs dialog, the log view, the `.atpkg` format.

## What goes

- The C# tab's Name field: the name comes from `DisplayName`, as a Pine name comes from its title.
- The C# "Active" / "Saved" words: replaced by "on N charts" / "not on a chart", counted like Pine's.
- Phase 7's Edit source / Stop editing mode and the per-row action buttons: opening an indicator is now
  the only way to edit it, and the buttons under the field act on it.
- The C# tab's legacy JSON paste box: `.atpkg` files only (Cody, 2026-12-22: "you can remove it").
- The Market Cipher sentence (already gone, fc05b5a4).

## Found while designing: C# indicators do not survive a restart

Only the dialog's Add to chart compiles a C# indicator and puts it in `CustomIndicatorRegistry`, which
lives in memory. Nothing compiles the saved C# indicators at startup (Pine has
`PineScriptLibrary.LoadAtStartup`). So after a restart a chart that had a C# indicator asks the registry,
misses, and falls through to the built-in indicator service, which does not know the code. Shown
2026-12-22 with a temporary test: through `IndicatorEngine.CalculateWithBandsAsync`, a registered C#
indicator gave its 5 values, the same code with a fresh registry (as after a restart) gave 0 components.
Not seen in the app (that needs a restart with a C# indicator on a chart).

Fix: at startup compile each saved C# indicator that is on a chart and register it; one that fails
is "not running" with its reason, as a Pine script is. Then "on N charts" means the same on both tabs.

## Saved means in Alt+A (Cody, 2026-12-22)

"importing adds it to the indicator registry so it appears in the alt a add indicators dialog...should
work that way be it c# or pine". So every saved indicator, Pine or C#, saved by Save, Import or Add to
chart, is in the Add indicator dialog from then on, and after a restart; Delete takes it out. Found in
the code (to be shown by a test before the fix):

- C# indicators are never in Alt+A: the dialog lists the built-in providers plus
  `IRuntimeIndicatorRegistry` (where Pine scripts go); C# indicators go only into
  `ICustomIndicatorRegistry`, which the list never reads. Fix: a saved C# indicator is also registered in
  the runtime registry through a small provider that describes it (name, components, display types,
  parameters, category "Custom").
- Alt+A builds its list once, when the app starts (`AddIndicatorModal.OnInitialized`), so an indicator
  saved during the session is missing until a restart. Fix: rebuild the list each time the dialog opens.

## The name

"Custom Scripts" becomes "Custom indicators" everywhere a user meets it: the dialog title, the modal
name in "Not while ... is open" (`data-modal-name`), the Close button (just "Close"), the IndicatorBar button, help and shortcut tables, the Go bar help,
USER_MANUAL, WHATSNEW. Internal type and command names (`CustomScriptsModal`, `OpenCustomScripts`) may
stay.


## Result

Built as designed:

- One `IndicatorScriptsPanel` with a `Language` parameter ("pine" or "cs") and two backends, `PineIndicatorBackend` and `CSharpIndicatorBackend`, behind `IIndicatorBackend`. The Pine tab keeps its `pine-*` ids; the C# tab uses the same suffixes with `cs-*`. Only the active tab's panel is rendered.
- The dialog title and modal name are "Custom indicators"; the tablist is "Indicator languages"; the tabs are "Pine Script" and "C#" with roving tabindex; the Close button is just "Close"; the legacy JSON paste box and its code are removed.
- The list heading and listbox, the empty paragraph, option text with "not running" before the chart count and no version number, the "Saved indicators actions" group (Open, New, Import, Export), the source field with no spell check, autocapitalise or wrap, the "Indicator actions" group (Check, Save, Add to chart, Delete, View log), the status paragraph and Check result, F8 and Shift+F8, and the C# View log reason.
- Import checks and saves at once, does not save a file with problems, does not save a duplicate source twice, and asks the unsaved question only when it will put a problem source in the field. Export downloads the selected indicator and says "Exported {Name}.".
- Save checks first, refuses a script with problems with the exact sentence, adds a new indicator without putting it on a chart, updates an open one and calls `RebuildSeriesOf`, and speaks on both tabs. Add to chart saves then adds, keeps the Pine confirm dialog for `confirm=true` inputs, closes and says "Added {Name}: ...".
- The unsaved question for Open, New, Import and Close, the unchanged field is never dirty rule, Save and continue does not continue after problems, and Escape returns focus to the asking control.
- Delete asks inline with the chart and unsaved clauses, says "Deleted {Name}. {N} saved." and leaves chart series not running. View log on C# says "C# indicators have no log.".
- `CSharpIndicatorLibrary` owns the `scripts.custom` setting, compiles and registers saved C# indicators at startup, keeps a failing one marked not running with its reason and says it once, and is registered in both heads next to `PineScriptLibrary`. `AppStartupService` loads it next to Pine's step 9c when `Demo.AllowCustomScripts` and not iOS.
- Saved C# indicators register a small `IIndicatorProvider` in `IRuntimeIndicatorRegistry` and are removed on Delete, so they appear in the Add indicator dialog. `AddIndicatorModal` rebuilds its list, categories, filter and selection each time it opens.
- The name "Custom indicators" replaces "Custom Scripts" and "Custom scripts" in the dialog, IndicatorBar tooltip and accessible name, Help, the Go bar name and help, the Not while sentence, `USER_MANUAL.md` and `SHORTCUTS.md`.

Not built and not checked:

- Nothing was heard with a screen reader, and the window was not tried by Cody.
- The C# restart fix was tested through `IndicatorEngine.CalculateWithBandsAsync` with a new library, registry and engine, not by restarting the app with a C# indicator on a chart.
- The native Mac app was not tested.
- The old `.atpkg` import trust confirmation prompt was removed; Import now checks and saves at once as this spec describes.
