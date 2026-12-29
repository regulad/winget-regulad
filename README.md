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
| `Regulad.beamdump` | [beamdump](https://github.com/regulad/beamdump): a playback device for Windows that plays nowhere (a pre-release) |
| `NDI.NDIRuntime` | [NDI Runtime](https://ndi.video/): shared libraries for applications such as DistroAV |
| `FiniteSingularity.CompositeBlur` | [Composite Blur](https://github.com/FiniteSingularity/obs-composite-blur): blur and pixelation filters for OBS Studio |
| `exeldro.OBSShaderfilter` | [OBS Shaderfilter](https://github.com/exeldro/obs-shaderfilter): a filter for OBS Studio that applies user-written shaders to sources |

Installing one installs what it depends on first, from this source: the others here, and copies of community packages such as OBS Studio and the Visual C++ runtime. winget takes a package's dependencies only from the source it found the package in.

## How it's built

The `overrides` list in `packages.jsonc` names the packages whose manifests
are kept in `manifests/`: community packages with a corrected copy, and
third-party packages the community repository doesn't carry. The NDI 6 Runtime
installer changed at the same URL. Its 6.4.0.2 manifest here updates the
version and SHA-256 from
[the community's 6.3.2.0 manifest](https://github.com/microsoft/winget-pkgs/tree/87a75bbd0101d13899cd4c7198703c17da16694f/manifests/n/NDI/NDIRuntime/6.3.2.0).
Composite Blur's manifest installs the MSI from its project's own release,
and OBS Shaderfilter's the installer from its own.
This source serves the manifests. Each publisher serves its installer.

Each listed project's latest release carries its winget manifests (for beamdump, its newest pre-release). The workflow, `.github/workflows/build.yml`, takes those manifests, the local overrides and the newest community manifests of the remaining dependencies, builds the source from them as winget's own community source is built, signs it with Azure Artifact Signing, and publishes it to GitHub Pages. It runs on each push, once a day, on each release of one of the packages, and when started by hand, and publishes only when something changed. `AGENTS.md` says how each step works.

To build it locally, on Windows with the .NET 8 SDK and the Windows SDK:

```powershell
./tools/fetch.ps1
$env:GITHUB_TOKEN = gh auth token
dotnet run --project src/WingetRegulad -c Release -- build
```

That writes the source, unsigned, to `site/`.

## Testing a manifest

Before submitting a package's manifests to microsoft/winget-pkgs, install and uninstall it from them in a fresh Windows Sandbox, on an x86-64 Windows 11 host with PowerShell 7:

```powershell
pwsh test/sandbox/run.ps1 -Manifests <folder>
```

The sandbox runs out of sight. The script lists what installing added to Windows' installed programs, and what uninstalling left.

## LLM usage

<!--AI_USAGE_DISCLOSED-->
Anthropic's Claude Code using the models Claude Opus 5.5 and Claude Sonnet 5.6 and OpenAI's Codex using the model GPT-6.3-Astra were used to accelerate the iteration of this project.

## License

MIT (`LICENSE`). The community packages' manifests are under winget's community repository's license, MIT too, which `THIRD-PARTY-NOTICES.txt` in the published source names.
