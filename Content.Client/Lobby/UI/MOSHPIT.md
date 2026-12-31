# Character names

`HumanoidProfileEditor.xaml` and `HumanoidProfileEditor.xaml.cs` omit the warning about roleplay naming
rules and its markup setup. Moshpit keeps editable character names. The server config disables the name
filter and automatic capitalization, so a name such as `Ilya246` survives saving and spawning. Keep the
editor's length check in sync with the server when merging upstream.

# Game mode loadouts

`HumanoidProfileEditor.Roles.cs` raises `PopulateRoleLoadoutsEvent` above the job list. `CreateRoleRow`
shares the normal priority selector and Loadout button with SpaceBlock. Each team badge shows its saved
shade under a white letter. Only one team can have High priority at a time, independently of station jobs.
Everyone in Long March plays Explorer, so `CreateRoleRow` uses `RequirementsSelector.SetupAction` in
`Roles/RequirementsSelector.xaml.cs` to place Loadout in the priority column. Both row types use the
same title width, guide slot and icon placement. Keep those aligned when changing the selector.

The former preferred-team dropdown under the character name is gone. `HumanoidProfileEditor.xaml.cs`
labels the existing fallback option with both its SpaceBlock and station behavior.

`Loadouts/LoadoutWindow.xaml` accepts a shade selector above the normal groups. The editor dresses its
preview dummy with the active role's choices and honors Show clothes. Closing the window or changing
profiles clears the preview override. Selections go through the normal character Save and Reset flow.

`Loadouts/LoadoutContainer.xaml.cs` creates each preview entity on tree entry and deletes it on exit.
Changing a choice detaches the old rows without disposing them. Tying the entity to the row's time in
the tree keeps repeated changes and reopening large catalogues from accumulating client entities.
`HumanoidProfileEditor.Roles.cs` lets the group constructors populate the initial rows once and drops
the window reference and preview override together when the editor closes it.
