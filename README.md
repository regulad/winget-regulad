# winget-regulad

A winget source of regulad's Windows packages, built from their releases, with the community packages they depend on

## Using it

Add the source once, from an elevated prompt:

```powershell
winget source add --name regulad --arg https://regulad.github.io/winget-regulad --type Microsoft.PreIndexed.Package --explicit
```

Then name it in each command:

```powershell
winget install --id Regulad.Koala --source regulad
winget upgrade --id Regulad.Koala --source regulad
```

`--explicit` keeps winget from searching the source unless a command names it. The source carries copies of the community packages that its own depend on, and without `--explicit`, a plain `winget install --id OBSProject.OBSStudio` would find two packages and stop.

| Package | What it is |
| --- | --- |
| `Regulad.Koala` | [Koala](https://github.com/regulad/Koala): an iPhone as a microphone for Windows, with no app on the iPhone |
| `Regulad.Warlock` | [Warlock](https://github.com/regulad/Warlock): Apple Wireless Direct Link (AWDL) for Windows, on a USB Wi-Fi adapter |
| `Regulad.ChronoTV` | [ChronoTV](https://github.com/regulad/ChronoTV): an OBS Studio plugin that stamps each frame with the time OBS rendered it |
| `Regulad.srtrelay-sync-frontend` | [srtrelay-sync-frontend](https://github.com/regulad/srtrelay-sync-frontend): relays OBS machines' SRT streams to vMix, lined up by when their frames were rendered |
| `Regulad.30rock` | [30rock](https://github.com/regulad/30rock): annotates vMix Replay's clips with the events of the Deadlock match they show |

Installing one installs what it depends on first, from this source: the others here, and copies of community packages such as OBS Studio and the Visual C++ runtime. winget takes a package's dependencies only from the source it found the package in.

## How it's built

Each package's latest release carries its winget manifests. The workflow, `.github/workflows/build.yml`, takes those manifests and the newest community manifests of every package they depend on, builds the source from them as winget's own community source is built, signs it with Azure Artifact Signing, and publishes it to GitHub Pages. It runs on each push, once a day, on each release of one of the packages, and when started by hand, and publishes only when something changed. `AGENTS.md` says how each step works.

To build it locally, on Windows with the .NET 8 SDK and the Windows SDK:

```powershell
./tools/fetch.ps1
$env:GITHUB_TOKEN = gh auth token
dotnet run --project src/WingetRegulad -c Release -- build
```

That writes the source, unsigned, to `site/`.

## LLM usage

<!--AI_USAGE_DISCLOSED-->
Anthropic's Claude Code using the model Claude Opus 5.5 was used to accelerate the iteration of this project.

## License

MIT (`LICENSE`). The community packages' manifests are under winget's community repository's license, MIT too, which `THIRD-PARTY-NOTICES.txt` in the published source names.
