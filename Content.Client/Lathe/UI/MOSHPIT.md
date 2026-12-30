# Live recipe changes

`LatheBoundUserInterface.UpdateState` refreshes categories before listing recipes. A recipe rule can remove
an entire category while the machine is open. `LatheMenu.UpdateCategories` compares the category sets,
keeps a still-valid selection by ID and falls back to All when it disappears. Otherwise an obsolete filter
can hide the remaining recipes until the window reopens. Recheck both the dropdown and the visible rows
when merging changes to lathe state handling.
