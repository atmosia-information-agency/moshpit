# Moshpit test assemblies

`Content.Tests.csproj` references the Moshpit client and server projects. They pull in their upstream counterparts
and Moshpit Shared. `ContentUnitTest.GetContentAssemblies` registers Moshpit Shared and the assembly matching
the test side so unit tests can resolve downstream types. `MoshpitAssemblies.cs` centralizes assembly names for
both test hosts, keeping their registration independent of any particular mode.

`ListContainerTest.GroupedSelectionSurvivesReopening` detaches and reattaches a grouped list to the UI
root, as closing and reopening the construction menu does. Check that selecting another row clears the
previous highlight even when the new row is offscreen. A layout-only test misses the group reset on exit.

`MarchAtlasTest` checks late joiners receive nearby terrain first, can resume after closing the map
and receive edits made during a transfer. Reconnects need a fresh copy, even on the same grid.
A chart can fill an unknown tile across a page boundary. Seeing it firsthand should send a correction
even for the same terrain type, and subsequent charts must preserve that observation.
