# Moshpit packaging

`ClientPackaging.cs` builds `Content.Moshpit.Client` and adds it and `Content.Moshpit.Shared` to the explicit
assembly list. This covers the downloadable client archive and the server's client resource pipeline. The stock
engine needs both assemblies to discover Moshpit's client systems and replicated components.

`ServerPackaging.cs` builds `Content.Moshpit.Server`. Both the `.deps.json` filename and the dependency walk
start at that project so the archive includes Moshpit and its upstream dependencies. Keep reading the existing
`bin/Content.Server` and `bin/Content.Client` directories. Verify that only Shared and the correct side's
Moshpit DLLs are present in each archive after changing the project graph.

The server archive keeps the upstream default configuration. Select the `Moshpit` config preset for SpaceBlock.
[Private launcher playtests](../docs/playtesting.md) use the development server instead. Its Magic ACZ provider
calls `ClientPackaging.WriteResources` on the existing client build. Verify `/manifest.txt` includes the
Moshpit Client and Shared assemblies when changing this list.

`PublishClientServer` imports `MSBuild/StockClient.targets` only when publishing the server engine.
Monolith's new grid fixture delta type changes serializer IDs. The stock 299.3.2 client also expects the
original UI actor fields, empty game states and fixed-width visibility removals. The target runs `git apply`
on copies under each project's intermediate directory and compiles those copies in place of the originals.
`MSBuild/stock-client.patch` is relative to the engine root and includes changes to the engine tests.
The server publish selects only the two runtime projects.
The stock comparison engine lacks Monolith's `Lidgren.Network/NetUtility.Window.cs` and skips this step.
Remove this workaround once Monolith restores the stock protocol. Verify a stock client enters gameplay
and remains connected through a round restart before changing the engine pin.
