# Working on Moshpit

Read the [coding guidelines](docs/coding-guidelines.md) and [maintenance notes](MOSHPIT.md) before working
on Moshpit. Pass both paths to subagents. Before editing upstream files, read the `MOSHPIT.md` notes in the
affected directories and their parents.

Every downstream commit that changes an upstream file must add or update `MOSHPIT.md` in that file's directory
or an ancestor directory. Explain what changed, why, and how it works. Check coverage for every affected path in
**each commit**. When leaving work uncommitted, include the notes alongside the changes.
