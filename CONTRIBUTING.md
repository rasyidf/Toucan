# Contributing to Toucan

Small, focused contributions are welcome. Follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## Issues

Search existing issues first. For bugs, include your Toucan version, operating system, reproduction steps and expected versus actual behavior. Use a small sample project and remove credentials and private data.

Discuss larger changes in an issue before implementing them. Report vulnerabilities privately using the [security policy](SECURITY.md).

## Development

Install the .NET SDK selected by `global.json`, then run:

```sh
dotnet build Toucan.slnx -c Release
dotnet test Toucan.slnx -c Release --no-build
```

CI also checks formatting and lint, so run these before a pull request:

```sh
dotnet format Toucan.slnx --verify-no-changes   # without --verify-no-changes it fixes the files
ruff check tools                                 # CI uses ruff 0.17.6
```

Commits that only reformat code are listed in `.git-blame-ignore-revs`; run `git config blame.ignoreRevsFile .git-blame-ignore-revs` once so `git blame` skips them.

The repository stores and checks out every text file with LF on every OS (`.gitattributes`, `.editorconfig`), so scripts and test fixtures have the same bytes on Windows, macOS, Linux and WSL. A Windows clone made before this rule may still have CRLF files; with no uncommitted changes, refresh it once:

```sh
git rm -r --cached -q . && git reset -q --hard
```

Follow nearby code. Keep UI code in `Toucan.Avalonia`, shared logic in Core and format/provider integrations in the relevant module. Add regression tests for behavior changes and update documentation when needed. For changes to shared styles, follow [Toucan.Avalonia/Styles/README.md](Toucan.Avalonia/Styles/README.md) and check the result in the [component gallery](docs/component-gallery.md) (`Toucan --gallery`). Packaging instructions are in [packaging/README.md](packaging/README.md).

## Pull Requests

Branch from `main` and target `main`. Keep each PR focused; describe the change, link related issues and report what you tested. Include screenshots for visible UI changes.

Do not commit build outputs, credentials or private project data. Run CI manually before merging; pushes and pull requests do not start checks.

## Manual workflows

Open [CI](https://github.com/rasyidf/Toucan/actions/workflows/ci.yml) or [Deploy docs](https://github.com/rasyidf/Toucan/actions/workflows/pages.yml), then click **Run workflow**.

CI defaults to Linux without coverage. Choose `all` for the full Windows/macOS/Linux release matrix; enable coverage only when needed. Test artifacts expire after three days, and a new CI run cancels an older run on the same branch.

Deploy docs runs only from `main`, regenerates the HTML and publishes `docs/` without building the app. Pages must use **GitHub Actions** as its publishing source so pushes do not trigger branch-based deployments. Both run only when started by hand. The [Release](https://github.com/rasyidf/Toucan/actions/workflows/release.yml) workflow is the exception: pushing a `v<version>` tag starts it, and it runs CI's full matrix as its first step. See the [release checklist](docs/release-checklist.md).

## Documentation

Link general download guidance to [GitHub Releases](https://github.com/rasyidf/Toucan/releases). Keep release-specific versions and package names in release notes and the changelog; avoid repeating current-version, public-download or draft-status blurbs across guides. Roadmap milestones and compatibility requirements can name versions.

Add release notes under `docs/release-notes/`; the website discovers them automatically. After editing docs, run:

```sh
python .agents/skills/doc-status/scripts/docs_status.py check
python .agents/skills/doc-status/scripts/docs_status.py index
python tools/build-docs.py
python tools/generate-changelog.py
```
