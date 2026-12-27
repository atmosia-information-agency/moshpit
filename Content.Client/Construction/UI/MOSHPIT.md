# Construction catalogue and recent builds

`ConstructionMenu.xaml`, its code-behind and `ConstructionMenuPresenter` keep the catalogue usable alongside
movement and placement in every mode. Search takes focus only when clicked. Enter releases it. The existing
`OpenCraftingMenu` binding forwards both key states from `ConstructionSystem.cs` to the presenter. Tap to
toggle the last view or hold for 300 ms to bring the wheel to the cursor until release. Switching views
preserves the current placement brush and the wheel's saved position.

`ConstructionMenuPresenter.QuickBuild.cs` connects the two `QuickBuildButton`s to `ConstructionSystem.QuickBuild`
(default on). `RecentBuildsWindow` uses a draggable window, `RadialContainer` and recipe sprites. A click
crafts an item once or selects a structure for the existing placement system. Right-click fixes a slot in place.
The catalogue keeps its recipe guide, favorites and browsing history. Start placement once per selection.
`ConstructionSystem.QuickBuild.cs` tracks up to eight distinct recipes from server acknowledgements, with
pinned positions preserved. Keep this separate from recipes the player has merely browsed.
