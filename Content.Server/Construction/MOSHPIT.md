# Starting a construction

`ConstructionSystem.Initial.cs` owns the placement checks for both manual work and Quickbuild. Reject
structure requests outside `construction.placement_range` or relative to anything other than a live grid
or map before reserving supplies or queuing work. A queued ghost may be out of reach, but starting work
and spawning the first stage both require an unobstructed interaction, current recipe and graph, valid
recipe conditions and permission to build. Item recipes cannot accept structure coordinates.

Manual work reserves inputs during the delay. Recheck the builder and site after it, not whether the
builder still holds the reserved item. Release reserved inputs on failure and clear the session's pending
ghost ID so the same ghost can be retried. Quickbuild leaves supplies in place until its commit check.

In `ConstructionSystem.Initial.cs` and `AutoBuildSystem.Create`, only set a pathfinding target when the
initial edge leaves more work. Alternate terminal nodes can produce the same glass sheet, whose construction
component names just one canonical node. Consume the materials and run the chosen edge's completion actions
without trying to route the finished sheet to another terminal node.

`AutoBuildSystem` withdraws replaced or removed recipes before placement, like an erased ghost. Filter
pending jobs before advancing past an obsolete active job so unrelated work keeps its place. The physical
project owns progress after placement. The queue limit includes the first job, so a nonpositive limit
blocks new requests, resumes and automatic dismantling without cancelling previously accepted work.

`ConstructionSystem.Guided.cs` drops generated guides when either recipes or graphs reload: the graph
can change without replacing the recipe used as the cache key.
