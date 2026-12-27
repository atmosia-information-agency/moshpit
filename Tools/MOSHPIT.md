# Moshpit client version

`publish_github_artifact.py` and `publish_multi_request.py` use `engine_version.py` to read `Version` from
`RobustToolbox/MSBuild/Robust.Engine.Version.props`. A Monolith commit can have a different nearest Git tag or
no local tags. Publishing that tag could select the wrong WizDen engine for players. Check the version and test
a stock client whenever the engine changes.

The scripts still default to WizDen infrastructure. Moshpit publishing is unconfigured. To check the version
and local package list without sending anything, run this from the repository root after packaging.

```sh
GITHUB_SHA=$(git rev-parse HEAD) DRY_RUN=true python3 Tools/publish_multi_request.py --fork-id moshpit
```
