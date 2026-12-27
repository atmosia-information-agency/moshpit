# Character names

`HumanoidProfileEditor.xaml` and `HumanoidProfileEditor.xaml.cs` omit the warning about roleplay naming
rules and its markup setup. Moshpit keeps editable character names. The server config disables the name
filter and automatic capitalization, so a name such as `Ilya246` survives saving and spawning. Keep the
editor's length check in sync with the server when merging upstream.
