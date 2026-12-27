# Moshpit integration tests

`Content.IntegrationTests.csproj` references the Moshpit client and server projects to build the complete project
graph. `PoolManager.Startup` adds the corresponding assemblies to each host and Moshpit Shared to both. This
keeps the integration hosts and YAML linter aware of downstream components when loading prototypes.

`Tests/Utility/SandboxTest.cs` loads and checks every client and shared assembly in its list so restrictions
apply to the same Moshpit code the stock client receives. Keep `Content.Tests/MoshpitAssemblies.cs` in sync.
