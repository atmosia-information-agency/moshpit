# Construction catalogue and recent builds

`ConstructionMenu.xaml`, its code-behind and `ConstructionMenuPresenter` keep the catalogue usable alongside
movement and placement in every mode. Search takes focus only when clicked. Enter releases it. The existing
`OpenCraftingMenu` binding forwards both key states from `ConstructionSystem.cs` to the presenter. Tap to
close either view or open the full catalogue. The presenter never remembers the wheel as the default view. Holding for 300 ms switches to the wheel at the cursor and consumes the pending tap.
Releasing the key leaves the wheel in place so players can use it without holding a key. Closing the wheel saves its
position for the catalogue’s wheel button. Switching views preserves the current placement brush. Keep the wheel button above the
recipe list. The presenter shows the current binding on the button and explains the hold gesture in the
hammer tooltip, so players can discover the wheel without opening a separate help screen.

`ConstructionMenuPresenter.QuickBuild.cs` connects the two `QuickBuildButton`s to `ConstructionSystem.QuickBuild`
(default on). `RecentBuildsWindow` uses the native `RadialContainer` and `RadialMenuButtonWithSector` in a
frameless `BaseWindow`. Keep the whole translucent wedge clickable. Its center grip moves the wheel, and
transparent corners pass input through. The standard `RadialMenu` outer button would capture outside clicks.
An open parts picker takes priority over the hold gesture. Left-click crafts an item once or selects a
structure for placement. Right-click fixes a slot in place.
The catalogue keeps its recipe guide, favorites and browsing history. Start placement once per selection.
`ConstructionSystem.QuickBuild.cs` tracks up to 12 distinct recipes from server acknowledgements, with
pinned positions preserved. Save changed slots in the client's `/moshpit-recent-builds.txt` for use across
characters and servers. Keep this separate from recipes the player has merely browsed.

After a recipe or graph reload, `ConstructionMenuPresenter` re-resolves favorites, selection and the
active construction brush by recipe ID. Keep a flipped brush on its hidden mirror when its structure preview
and player whitelist still allow placement. Use `CanShowRecipe` for the catalogue and wheel. Use
`CanUseRecipe` for a hidden brush so unrelated graph reloads preserve manual placement.
`ConstructionMenu.RefreshRecipes` reuses the current search and
category rather than resetting filters. Refresh an open wheel too. A guide reply only updates the details
of the recipe currently selected, never another recipe selected while the request was in flight.
