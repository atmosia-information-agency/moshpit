# Moshpit packaging

`ClientPackaging.cs` builds `Content.Moshpit.Client` and adds it and `Content.Moshpit.Shared` to the explicit
assembly list. This covers the downloadable client archive and the server's client resource pipeline. The stock
engine needs both assemblies to discover Moshpit's client systems and replicated components.

`ServerPackaging.cs` builds `Content.Moshpit.Server`. Both the `.deps.json` filename and the dependency walk
start at that project so the archive includes Moshpit and its upstream dependencies. Keep reading the existing
`bin/Content.Server` and `bin/Content.Client` directories. Verify that only Shared and the correct side's
Moshpit DLLs are present in each archive after changing the project graph.

The server archive keeps the upstream default configuration. Supply `moshpit.toml` separately for a local race.
