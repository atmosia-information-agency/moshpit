# Character names

`HumanoidProfileEditor.xaml` and `HumanoidProfileEditor.xaml.cs` omit the warning about roleplay naming
rules and its markup setup. Moshpit keeps editable character names. The server config disables the name
filter and automatic capitalization, so a name such as `Ilya246` survives saving and spawning. Keep the
editor's length check in sync with the server when merging upstream.

# Preferred team

`HumanoidProfileEditor.xaml` places `TeamPreferenceButton` under the character name so players can
choose a SpaceBlock team without opening job preferences. `HumanoidProfileEditor.xaml.cs` updates the
edited profile and marks changes for the usual Save and Reset buttons. `SetProfile` restores the selection
when changing characters. Keep the three localized options aligned with `TeamPreference` in Content.Shared.
