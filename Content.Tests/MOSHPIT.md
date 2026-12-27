# Moshpit test assemblies

`Content.Tests.csproj` references the Moshpit client and server projects. They pull in their upstream counterparts
and Moshpit Shared. `ContentUnitTest.GetContentAssemblies` registers Moshpit Shared and the assembly matching
the test side so unit tests can resolve downstream types. `MoshpitAssemblies.cs` centralizes assembly names for
both test hosts, keeping their registration independent of any particular mode.
