# Agent notes for winget-regulad

winget-regulad is a winget source, `Regulad.Winget.Source`, served from GitHub Pages at `https://regulad.github.io/winget-regulad`. It carries the Windows packages of Parker's projects that `packages.jsonc` lists, copies of the community packages they depend on, and the local manifests it lists. regulad/dotfiles adds it on Parker's machines and installs from it.

## Scope and Parker's decisions

- **A pre-indexed source** (`Microsoft.PreIndexed.Package`), as Parker chose over a REST source: static files, a signed `source.msix` and `source2.msix` with the index, beside the manifests. A REST source needs a server, since its search is a POST.
- **Added with `--explicit`,** as Parker decided: winget searches it only when a command names it (`--source regulad`), so its copies of community packages never compete with the community source.
- **Parker's packages come from their releases.** Each build takes the latest release of each repository in `packages.jsonc`, whose assets include the package's winget manifests. The builder commits nothing back to this repository.
- **A pre-release is served only for a repository listed under `prereleases`** in `packages.jsonc`, as Parker decided for beamdump, whose releases stay pre-releases until `pid.codes` grants its USB IDs. Such a package isn't submitted to microsoft/winget-pkgs. Jenkins starts a build only on a `released` delivery, so a new pre-release arrives with the daily build.
- **Local overrides** in `packages.jsonc` name directories under `manifests/`. Use one for a corrected community manifest such as NDI Runtime's, or for a third-party package that microsoft/winget-pkgs doesn't carry and whose installer registers with Windows, such as Composite Blur, as Parker decided. Record alongside the entry where the manifest came from and how its values were checked. Keep the package identifier and validate the installer hash.
- **Their dependencies are mirrored,** as Parker decided (Dependencies, below).
- **It rebuilds on each push to `master`, once a day, and on `workflow_dispatch`** (`.github/workflows/build.yml`), which Jenkins starts on each release of a listed package (Rebuilding on a release, below). Nothing on Jenkins runs on a timer, as Parker decided.
<!-- LTeX: rules-=EN_UNPAIRED_QUOTES -->
- **Its license is MIT,** as winget-pkgs' is, as Parker decided: the manifests are data, not software.
<!-- LTeX: rules#=EN_UNPAIRED_QUOTES --> `LICENSE` is GitHub's MIT text (`gh api licenses/mit`), with the year and Parker's name filled in.
- **Its name, `Regulad.Winget.Source`,** is Parker's, after Microsoft's own source package, `Microsoft.Winget.Source`.
- The projects still submit their packages to microsoft/winget-pkgs on their own. This source doesn't depend on that.

## Layout

- `packages.jsonc`: the repositories whose packages the source carries and any local overrides.
- `src/WingetRegulad`: the builder, a .NET 8 console program (The builder, below).
- `assets/AppxManifest.xml`: the source package's manifest (Identity, below).
- `tools/fetch.ps1`: fetches the builder's pinned inputs that aren't NuGet packages into `third_party/`, which git ignores.
- `test/sandbox/run.ps1`: installs a package from its manifests in a fresh Windows Sandbox and uninstalls it, before they're submitted to microsoft/winget-pkgs. It runs out of sight with ChronoTV's harness, at a commit it pins and fetches into `third_party/`; `quiet.ps1` and `guest.ps1` run in the sandbox.
- `.github/workflows/build.yml` builds, signs and publishes the source; `check.yml` runs the hooks and compiles the builder.
- `.pre-commit-config.yaml` and `git-conventional-commits.yaml` are srtrelay-sync-frontend's, with the license as the one file excluded.

## The builder

`winget-regulad build [--site DIR] [--work DIR] [--live URL]`, run from the repository's root after `tools/fetch.ps1`, with `GITHUB_TOKEN` in the environment (the README's commands):

1. It downloads each listed repository's latest release's `.yaml` assets, its winget manifests. For one under `prereleases`, it takes the newest published release instead, since GitHub's `releases/latest` leaves pre-releases out.
2. WinGetUtil's `CreateManifest` merges each package's manifests into one `merged` manifest, and validates it (`Merge`). Local overrides go through the same step before dependency resolution.
3. The packages they depend on are mirrored (Dependencies, below).
4. It hashes its inputs: this repository's commit and every merged manifest. When `--live`'s `inputs.sha256` matches, it stops there and says `changed=false` in GitHub Actions' step outputs.
5. Otherwise, it builds `--site` with winget-cli's `WinGetSourceCreator`: both indexes, `source2.msix` and `source.msix`, the manifests, and `packages/`, which index V2 reads. It deletes what winget doesn't read (`index.db`, `MappingFile.txt`, `AppxManifest.xml`), and writes `inputs.sha256` and `THIRD-PARTY-NOTICES.txt`, which names the mirrored packages and carries winget-pkgs' license as of the commit they came from.

- **Where its parts come from:**
  - `WinGetSourceCreator` is compiled from its sources, which `tools/fetch.ps1` fetches from winget-cli at the commit of tag v1.30.320, `e83fda9`.
  - WinGetUtil, native code with its managed interop, is NuGet's `Microsoft.WindowsPackageManager.Utils` of the same release. Bump the two together.
  - `Microsoft.Msix.Utils` and `YamlDotNet` are pinned as winget-cli's `src/Directory.Packages.props` pins them at that commit. `packages.lock.json` holds every package's hash, and CI restores in locked mode.
- **Its output is unsigned.** `build.yml`'s `sign` job signs the two packages.

## Dependencies

winget takes a package's dependencies only from the source it found the package in (`OpenDependencySource` in winget-cli's `src/AppInstallerCLICore/Workflows/DependenciesFlow.cpp`), and the index refuses a manifest whose dependency isn't in it. So every package that a listed package depends on, and what that one depends on, is copied in from microsoft/winget-pkgs:

- **Its newest version, by winget's own order,** comes from Komac (`komac list-versions <id> --json`), which `tools/fetch.ps1` pins to one release by its SHA-256. winget-pkgs puts sub-packages beside version folders (`WindowsAppRuntime/2/0/` is the package `Microsoft.WindowsAppRuntime.2.0`), and Komac lists only versions.
- **Its manifests** come from GitHub's contents API, at one winget-pkgs commit per build, read first, so that every copy is of the same snapshot.
- A dependency that's one of the listed packages comes from its release instead.

## Identity

- **The source's identity is permanent.** winget records it when a machine adds the source: the package family name, which `assets/AppxManifest.xml`'s Identity `Name` and `Publisher` make. Changing either means removing and adding the source again on every machine.
- **`Publisher` is the signing certificate's subject, byte for byte:** `CN=Parker Wahle, O=Parker Wahle, L=Livingston, S=nj, C=US`, lowercase `nj` included, as every signed release on Azure Artifact Signing's `regulad` profile shows it. It comes from Parker's identity validation, not the daily certificates. SignTool refuses to sign an MSIX whose Publisher differs (0x8007000B).
- **The package's version is the time of the build,** `YYYY.MMDD.HHmm.0` in UTC (`WriteAppxManifest`): winget takes only a newer package.

## Publishing

- `build.yml`'s `build` job builds the source and says whether it changed. `sign`, in the `release` environment, signs both packages through `azure/artifact-signing-action` with its defaults, SHA-256 and a timestamp, and requires each signature to be Valid and timestamped. `deploy`, in `github-pages`, publishes the site. Both environments are regulad/homelab's, admit `master` alone, and so are listed nowhere in `.github/settings.yml`: the Settings app would delete them.
- **The timestamp matters:** the certificates last about three days, and the timestamp keeps a package valid on clients after its certificate expires.
- **The `keepalive` job** keeps GitHub from disabling the daily schedule, which it does to a public repository after 60 days without activity (`liskin/gh-workflow-keepalive`).
- Runs queue rather than cancel each other (`concurrency`), so a burst of runs ends in one that builds from the latest state.

## Rebuilding on a release

- **Each listed repository has a `release` webhook** to Jenkins (`ci.regulad.xyz`), with Generic Webhook Trigger's token `winget-regulad`, signed with a secret. regulad/homelab manages the webhooks, the secret, and Jenkins, whose Generic Webhook Trigger whitelist refuses a delivery whose `X-Hub-Signature-256` doesn't verify. A repository added to `packages.jsonc` needs a webhook of its own, from homelab.
- **The `Jenkinsfile` is the job,** as Parker and homelab agreed, rather than a job in regulad/jobs: the `regulad` organization folder builds it as `regulad/winget-regulad/master`. On a `released` delivery it dispatches `build.yml` on `master` with `regulad-jenkins-winget-regulad`, an installation token of the `regulad-jenkins` App limited to this repository. Its comments say why each of its conditions is there.
- **The trigger is registered by master's builds** (`properties()`). It stays through the folder's rescans, which reset only a branch job's definition, and a branch job made again registers it in its first build.

## Pitfalls

- `WinGetSourceCreator` indexes every `.yaml` file as a whole manifest, so multi-file manifests fail (microsoft/winget-cli#6433). A singleton manifest holds one installer only, so merging into singletons fails for any package with two or more. WinGetUtil's `merged` manifests hold every installer and locale, and are what it indexes here.
- `WinGetSourceCreator` copies a directory of manifests into the source without creating its subdirectories, so the builder hands it one file per package, flat, named `<identifier>.yaml`.
- `WinGetUtilInterop.dll` 1.30.320 is built against YamlDotNet 16, but its package declares 8.1.2, which it can't load (`FileNotFoundException` on `YamlDotNet, Version=16.0.0.0`): `WingetRegulad.csproj` references 16.3.0 itself.
- `CreateManifest`'s `Diagnostics` throw unless `ReturnResponseAsJson` is in its options.
- GitHub's `windows-2025` image has no winget, which is why the builder asks Komac for versions.
- A source tested on Parker's machine with a self-signed certificate in `LocalMachine\Root` worked end to end on winget 1.30.320 (2026-12-20): search, `--explicit`, matching installed apps, dependency resolution and an upgrade. winget deploys the source's package as an AppX package, and `winget source remove` removes it.
