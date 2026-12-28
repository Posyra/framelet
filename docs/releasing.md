# Releasing Framelet

Everywhere loads a managed `net11.0` entry marked `universal` in `mod.json`. The host supplies the native libraries. All three desktop platforms use the same `posyra.framelet-X.Y.Z.zip`. Each release also has a small text file containing its SHA-256 checksum.

## Verify a download

Download both files from the [same release](https://github.com/Posyra/framelet/releases) to one folder. Replace the example version with the one you downloaded. Import only the ZIP in **Mods → … → Import package (.zip)**.

On macOS or Linux, run the following in that folder.

```sh
shasum -a 256 -c posyra.framelet-1.3.0.zip.sha256
```

On Windows, use PowerShell.

```powershell
$zip = 'posyra.framelet-1.3.0.zip'
$expected = (Get-Content -LiteralPath "$zip.sha256" -Raw).Split(' ')[0]
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected) { throw 'Checksum mismatch' }
```

To check the origin of the ZIP, use the [GitHub CLI](https://cli.github.com/) with the repository and workflow identity. Each release includes a ready-to-run command with `--source-digest` set to the tested commit. Use it to verify the exact revision as well.

```sh
gh attestation verify posyra.framelet-1.3.0.zip --repo Posyra/framelet --signer-workflow Posyra/framelet/.github/workflows/release.yml --source-ref refs/heads/main --deny-self-hosted-runners
```

## Prepare a version commit

Start on `main` with the changes to ship already committed. Use Python 3.10 or newer, Git and .NET 11. The scripts use the Python standard library. Fetch the tags and check that your branch includes `origin/main` before generating the changelog.

```sh
git fetch origin --tags
git status --short --branch
git merge-base --is-ancestor origin/main HEAD
python3 -m build.version bump patch
git diff -- Framelet.csproj CHANGELOG.md
```

`patch`, `minor`, `major` and a higher `X.Y.Z` are supported. The script reads the single `<Version>` in `Framelet.csproj` and groups commit subjects since the highest preceding stable tag merged into `HEAD`. Release commits are omitted. Review the generated entry, especially any upgrade steps or breaking changes. For a curated entry, pass `--notes PATH` to `bump` and use headings at level three or deeper. The script supplies the version heading and the date in UTC+8.

```sh
python3 -m unittest discover -s tests/automation -v
python3 -m build.ci
git diff --check
git add -- Framelet.csproj CHANGELOG.md
git diff --cached --check
git diff --cached
```

Check that only those two files are staged. Use the actual new version in the commit message. Push once per version. The workflow creates the tag at the pushed commit after all checks pass.

```sh
git commit -m '🚀 deploy(release): 发布帧贴 vX.Y.Z'
git push origin main
```

## What the workflow checks

- [Pull requests and pushes to main](../.github/workflows/release.yml) test the tools, compile the mod and run the isolated Everywhere test suite. The Linux x64 runner packages one ZIP, normalizes entry order and timestamps, and verifies its manifest, resources and source revision. Windows x64 and macOS arm64 load the same bytes and run their own host checks. No personal chat database or local mod settings are required.
- The official host archives and their SHA-256 values are pinned together in [build/ci.py](../build/ci.py). Update them together when changing the baseline. `python3 -m build.ci --host /path/to/Everywhere` uses a local installation. `--archive PATH` checks an already downloaded official archive against its pinned digest. A successful local build can preview the release with `python3 -m build.publish` at the same commit.
- A version increase on the upstream `main` branch enables the publishing job. The comparison covers the entire push. Pull requests, forks, forced pushes and ordinary edits cannot trigger automatic publication. Only the Linux build job can request OIDC and publish attestations. It uses the [official registry’s build provenance workflow](https://github.com/Sylinko/everywhere-mod-registry/blob/main/docs/autoupdate-and-provenance.md) with `actions/attest-build-provenance` v4 pinned to a commit. The action signs the normalized release ZIP before upload. This workflow does not create container storage records. The publishing job has read-only attestation access and verifies the remote record against the exact file, repository, workflow, branch and commit. No personal token is needed.
- Every platform runs the SDK's `build-index` on the actual package in a temporary directory. The format-2 check covers the external icon, localized guides, stable channel, host range, file length and SHA-256. This does not submit an entry to the [official registry](https://github.com/Sylinko/everywhere-mod-registry).
- The job verifies the artifact again and checks GitHub's build provenance against the workflow, source branch and commit. It prepares a draft with the matching changelog section, falling back to grouped commits when necessary. Both uploaded file sizes and digests must match before publication. The final step fetches both public links without authentication and compares the downloads byte for byte.

## Recover from a failed run

Inspect the [workflow run](https://github.com/Posyra/framelet/actions/workflows/release.yml) first. Retry transient failures on that run. If the candidate has expired, rerun all jobs. A matching draft can resume an interrupted upload. An already published tag with identical files is left untouched. Conflicting tags, changed drafts or unexpected assets require review.

If a fix has landed on `main` and the version is still unpublished, use **Run workflow** on `main` and enable **Publish the tested version on main after a failed release**. The default is test only. The manual run still requires all three host checks. Use a new version to correct a public release.

## Scrolling capture checks

`./proof.sh --scroll` exercises the compact and expanded toolbar, rapid reversals, delayed hints, dragging, noisy samples, correction and the final capture. `./proof.sh --overview` checks the complete editor at 4% zoom in both themes at 1×, 1.25×, 1.5× and 2×. It uses the public gallery to build a 3840 × 12374 page. `./proof.sh --long-editor` checks editing, cancellation, saving, re-opening, clipboard round trips, pinning, rotation and history in isolation.

For additional stress coverage use `./proof.sh --stitch-stress`, `./proof.sh --large-file` or `./proof.sh --gigapage`. The last two tests write temporary data. Reserve several gigabytes of free space. They compare a high-entropy 3840 × 15008 image and a 1536 × 353280 page assembled from 345 synthetic sections. The latter uses known offsets to isolate storage and encoding from matching.

On a Mac with screen capture already authorized, `./proof.sh --native-layers` opens an opaque test card and the actual floating controls. It reads only a small rectangle within the test card, using the compositor below the panel. The test compares the page to a separately measured reference in memory and counts visibility changes. It never saves screen pixels.

## Native window and upgrade checks

Run `./proof.sh --native-overlay` on macOS or on a disposable Windows desktop. On Linux run `xvfb-run -a env FRAMELET_TEST_XVFB=isolated ./proof.sh --native-overlay`. The test opens a non-activating, transparent editor with synthetic high-DPI pixels. It verifies display bounds, mapping at the far corner, a late resize and the F2 and Escape layer changes. It never reads the physical screen. Native geometry and composition checks complement a manual test with an installed input method and multiple physical monitors.

To exercise an upgrade, pack the current version and supply the verified previous ZIP in `FRAMELET_UPGRADE_PACKAGE`. Run `./proof.sh --upgrade-only`. The disposable dev host changes a shortcut, pin opacity and list density on the old installation. It upgrades in place, flushes the settings, checks both old choices and new defaults, and exercises disable, enable and uninstall.

## Clipboard picker timings

Run `./proof.sh --picker-bench` to time 24 picker cycles after four warm-ups in the isolated host. The synthetic fixture contains 250 items and never reads the desktop clipboard. `proof-out/picker-timings.csv` records opening through layout and one render tick, each of seven searches and the time from Enter to the picker returning its selection. External app processing and OS clipboard latency are outside this measurement. Set `PROOF_PACED=1` to insert 55 ms between search terms and 180 ms between cycles. The first cold open is logged separately. Compare runs with the same build configuration, host and runtime settings.

## Optional macOS shortcut check

Run `./proof.sh --native-mac` from an interactive Mac session with F1, F2 and F3 available. This short test registers and releases the three real Carbon shortcuts, routes synthetic hotkey events only inside its own process, checks that a foreign ID is ignored and reacquires each key. It does not send keyboard input to other apps, sample the desktop or read the user’s clipboard. This check runs separately from the isolated suite so CI and routine test runs leave desktop shortcuts alone.

The GitHub-hosted jobs also run `--native-desktop` in a fresh process. The Windows check uses an unshown Avalonia HWND and tests registration, conflicting grabs and cleanup. The Linux test runs in a separate Xvfb server and exercises XCB key grabs and XFixes change notifications, including repeat copies from one owner. Only on GitHub-hosted Linux runners, two Xvfb test windows also verify a single Ctrl+V gesture and cancellation after a focus switch. On macOS this is the same Carbon test described above. The Linux check changes the virtual display’s selection owner, so run it only in the isolated server below.

```sh
xvfb-run -a env FRAMELET_TEST_XVFB=isolated ./proof.sh --native-desktop
```
