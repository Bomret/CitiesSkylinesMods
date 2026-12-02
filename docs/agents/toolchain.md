# Toolchain

## `.` — mise tasks + .NET solution

- Tool and task runner: [mise](https://mise.jdx.dev/), configured in `mise.toml`. Its `[tools]` pin
  Node.js (`lts`) and the .NET SDK (`10`); `global.json` pins the SDK feature band for `dotnet`. Its
  `[env]` puts `node_modules/.bin` on `PATH` for every task.
- npm (bundled with Node.js) installs the root `package.json` dev dependencies (semantic-release,
  commitlint, husky) from `package-lock.json`. The repository has no npm workspaces; the `mods/*/package.json`
  files carry only the name and version that semantic-release reads and bumps.
- Commands:
  - Tools — `mise install`. Installs Node.js and the .NET SDK. Enough for build and publish.
  - Setup — `mise run setup`: `npm ci` (its `prepare` script installs the husky hook), `dotnet restore`,
    `dotnet tool restore`. Needed for commits (commitlint hook) and releases.
  - Build — `dotnet build CitiesSkylinesMods.slnx`. Needs Cities: Skylines installed through Steam: the
    mods reference the game's managed assemblies from its install path (`mods/Directory.Build.props`).
  - Tests — `dotnet test --solution CitiesSkylinesMods.slnx` builds every project and runs the MSTest
    tests in `apps/WorkshopUpload.Tests`, so it needs the game installed as the build does.
    `dotnet test --project apps/WorkshopUpload.Tests` runs those tests alone and needs no game, SteamCMD,
    Steam login, or network access. `global.json` pins the MSTest.Sdk version and sets Microsoft.Testing.Platform as the test runner. That setting is what
    `dotnet test` needs for the `--solution` and `--project` options. The tests cover the Workshop upload
    tool only. The mods and `libs/Common` compile against the game's assemblies and have no tests, so their
    behavior is verified by hand in game. The verification commands are in `docs/agents/verification.md`.
- Lint: `Microsoft.Extensions.StaticAnalysis` analyzers run on every build (`Directory.Build.props`,
  version in `Directory.Packages.props`). Code style rules: `.editorconfig`.
- Commit messages: commitlint with `@commitlint/config-conventional`, run by the husky `commit-msg` hook.
- Style prose: `CONTRIBUTING.md` §Styleguides (commit messages).

## `mods/*` — C# mods (net35)

One folder per mod (`NaturalLighting`, `RemoveChirper`), package names `naturallighting` and
`removechirper`. Each mod has a `publish:<package>`, a `release:<package>`, and a `workshop:<package>` task in
`mise.toml`.

- Commands:
  - Publish — `mise run publish:<package>`: `dotnet publish` in Release to `./publish`, then the
    `DeployToLocalModDirectory` target copies the build into the game's local mods directory.
  - Release — `mise run release:<package>`: runs `setup`, then semantic-release with
    `semantic-release-monorepo` (`release.config.cjs`). It bumps the version in `package.json` and the
    `.csproj`, runs `mise run publish:<package>`,
    writes `CHANGELOG.md`, and commits. Its last plugin is `@semantic-release/github`, which publishes the
    GitHub release on `origin`.
  - Choose between them: run `publish` to test a build in the game, and run `release` only to ship a
    version. `release` creates a tagged commit and a GitHub release on `origin`, so it needs push access to
    the repository. Players receive the mod only after `mise run workshop:<package>` uploads it.
  - Workshop — `mise run workshop:<package>`: runs `apps/WorkshopUpload`, which uploads the build that
    `release:<package>` left in `./publish` to the mod's own Steam Workshop item through SteamCMD. It never
    rebuilds the mod, so run it after `release:<package>`. It runs on macOS only. It stops with a one-line
    reason when the build is missing, lacks `PreviewImage.png`, or is a prerelease. It also stops when the
    build's version differs from `package.json` or its ICities major.minor differs from the installed game.
    The change note is the newest `CHANGELOG.md` section, and the description is `SteamWorkshop.md`. The
    item's title, preview image, and visibility stay as they are. SteamCMD's item file has no escape
    sequences, so each straight double quote in the description and the change note goes up as a
    typographic quote. An opening quote (“) goes at the start of the text, after a whitespace character, or
    after `(`, `[`, or `{`. A closing quote (”) goes everywhere else. The tool also stops when the path of its
    content folder holds a straight double quote. After SteamCMD exits, the tool polls the public Steam Web
    API every 15 s for up to 5 min, or up to 1 min when SteamCMD exited non-zero. It waits for the item's
    update time or its description to change. Steam keeps the update time when an upload changes only the
    description, so a changed description also counts. When SteamCMD exited 0 and the item already held
    `SteamWorkshop.md` with its quotes converted before the upload, nothing changes, so the tool compares the
    first read at once. Its exit codes:
    - 0: the item changed, or SteamCMD exited 0 on an item that already held the description, and its
      description matches `SteamWorkshop.md` with its quotes converted.
    - 1: a check refused the upload, or the live description differs from `SteamWorkshop.md` with its quotes
      converted.
    - 2: neither the update time nor the description changed within the bound, so the upload result is
      unverified. The message names SteamCMD's exit code.
  - Workshop dry run — `mise run workshop:<package> -- --dry-run`: runs every check and prints the SteamCMD
    item file (change note and description) and the staged file list, without contacting Steam.
  - Workshop prerequisites: SteamCMD installed (`brew install --cask steamcmd`), `STEAM_USER` set to the
    Steam username (for example in the git-ignored `mise.local.toml`, `[env] STEAM_USER = "<name>"`), the
    Steam client quit, and one interactive first login: SteamCMD asks for the password and the Steam Guard
    code on the terminal and caches the login. The tool never asks for, reads, or stores either.

## `libs/Common` — shared C# library

Feature lifecycle, settings store, shader/LUT loading, translations. Built as part of the solution; no
commands of its own.

## `unity/NaturalLighting` — Unity 5.6.7f1 project

Holds the shader sources (`Assets/Shaders/*.shader`) for the NaturalLighting mod.

- Shader bundle build — Unity editor menu **NaturalLighting**, entry **Build Natural Lighting Shader Bundle (All Platforms)**, or the entry
  **Build Natural Lighting Shader Bundle (Current Platform Only)**
  (`Assets/Editor/SunShaftsBuilder.cs`). Output: `Assets/StreamingAssets/<Windows|macOS>/naturallighting`.
  Copy each bundle by hand to `mods/NaturalLighting/Assets/Shaders/<Windows|macOS>/`.
