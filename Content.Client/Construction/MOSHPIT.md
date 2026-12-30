# Construction recipe cache

`ConstructionSystem.cs` rebuilds preview metadata when recipes **or their graphs** reload. A target may
not choose its final entity until a part is installed. Visit each reachable preview node at most once to
handle graph cycles. Clear old names and descriptions, reject late guide replies by generation, reload
recent slots against the new cache and rebind or withdraw affected ghosts before notifying the menu.
See [the catalogue notes](UI/MOSHPIT.md) for the corresponding view refresh.
