# Selection in reusable lists

`ListContainer.EnteredTree` restores the button group and selection on cached rows. Closing a window
makes Robust's `BaseButton.ExitedTree` drop each row's group. Reopening the construction catalogue with
G reuses those rows, so they used to toggle independently until scrolling or filtering replaced them.
Restore the selection from the list's data without firing a second press or changing the placement brush.
When `Select` targets an offscreen recipe through history or the wheel, clear the previous highlight.
The virtualized list restores the new highlight when it creates that row. Ungrouped lists keep their
independent buttons.
