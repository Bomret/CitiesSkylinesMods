# Verification

```sh
dotnet test --solution CitiesSkylinesMods.slnx
```

```sh
dotnet test --project apps/WorkshopUpload.Tests
```

**The full command builds every project and runs the WorkshopUpload tests.** The build compiles every mod
and runs the `Microsoft.Extensions.StaticAnalysis` analyzers. It needs the game's managed assemblies
(`mods/Directory.Build.props`). The only tests are the MSTest tests in `apps/WorkshopUpload.Tests`, which
cover the Workshop upload tool. The focused command builds and runs them alone, and needs no game, no
SteamCMD, no Steam login, and no network access. The mods and `libs/Common` have no tests: they run only
inside Cities: Skylines, and Unity's engine semantics have no test seam outside the game. Their behavior is
verified by hand in game.

## Prepare command

`dotnet restore CitiesSkylinesMods.slnx`

## CI

`none`

## Verify skill

`none`
