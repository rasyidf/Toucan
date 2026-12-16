---
title: "Release checklist"
status: active
updated: 2026-12-16
summary: "What must be true and recorded before a Toucan release is tagged, the docs to update for each release candidate, and what moves a candidate to 1.0.0."
---
# Release checklist

A release is tagged only when `python3 tools/check-evidence.py` passes for the release commit. It reads the records in [docs/evidence](evidence/README.md); each one is written with `tools/record-evidence.sh` or `tools/record-evidence.ps1` on the machine that ran the check. A record counts for the release commit when it names that commit, or an earlier one that differs from it only in `docs/evidence/`, the evidence tools, Markdown files or the website pages generated from them (`docs/*.html`, `docs/sitemap.xml`). Any other change, code or not, needs new records. The latest record for a requirement decides, so re-running after a failure replaces it.

## Before recording

- [ ] The version in `Directory.Build.props` is the version being released, and `CHANGELOG.md` has its section. Fixed entries for a reported crash or issue name its signature and number, such as `(crash-3f9a2b, #123)`, so older versions can find the fix.
- [ ] `docs/known-bugs.md` has no open issue marked release-blocking, and the known-limitations page is current.
- [ ] The CI test matrix (`ci.yml`, platform `all`) is green for the release commit. Its job summaries and `test-results-*` artifacts are the CI copy of the results; the records below are the ones that count.

## Required records

| Requirement | Who runs it | Command | Covers |
|---|---|---|---|
| `tests@macOS`, `tests@Windows`, `tests@Linux` | anyone, on each OS | `tools/record-evidence.sh tests` (macOS, Linux), `pwsh tools/record-evidence.ps1 tests` (Windows) | The whole solution in Release. WSL counts for Linux. |
| `packaged-flow@<OS>` (packaged) | maintainer | `... check packaged-flow --result passed --packaged --notes "..."` | On the installed build: open, edit, validate, review, save and sync, close, reopen (V1-60). |
| `install-upgrade@<OS>` (packaged) | maintainer | `... check install-upgrade --result passed --packaged` | Clean install, upgrade from the previous release with settings, accounts and projects kept, uninstall (V1-45). |
| `keyring@<OS>` (native) | maintainer | `... check keyring --result passed` | A saved token survives restart: macOS Keychain, Windows DPAPI, Linux Secret Service. Not WSL. |
| `screen-reader@<OS>` (deferred in RC2, required from RC3) | maintainer | `... check screen-reader --result passed --notes "VoiceOver/NVDA/Orca: screens checked"` | VoiceOver, NVDA or Narrator, Orca on the main editor and the Sources screens (V1-52). |

`<OS>` is each of macOS, Windows and Linux. Use `--notes` for what was checked and anything that looked wrong; record a failure with `--result failed` instead of not recording it.

RC2 defers the three screen reader records to RC3. Keyboard and visual review remain in RC2. The full evidence check reads the version at the selected commit and applies this exception only to `1.0.0-rc.2`.

## Tagging

1. Record the evidence above; each run commits its record.
2. Run `python3 tools/check-evidence.py` on the commit to tag. Every line must read `ok`.
3. Tag that commit and push the tag. The release workflow (V1-40) builds the packages and attaches them with checksums to a draft release; publishing the draft is a separate, manual step.

For a test-only check, such as a release candidate's first CI round, `python3 tools/check-evidence.py --only-tests` requires just the three test records.

## Each release candidate, step by step

Lessons from rc.1: the tag was pushed on a commit without test records, the tag workflow failed to start, and the CHANGELOG was never cut. Do these in order on `release/v<version>`:

1. **Version.** Set `<Version>` in `Directory.Build.props` to the candidate (`1.0.0-rc.2`).
2. **Changelog.** Rename `## [Unreleased]` to `## [<version>] - <date>` with a one-paragraph summary, and start an empty `[Unreleased]` above it. `tools/release_assets.py` takes the draft release's notes from the version's section, and falls back to `[Unreleased]` if there is none.
3. **Release notes.** In [docs/release-notes/v1.0.0.md](release-notes/v1.0.0.md): add a section under *Release candidates*, update the version table and the *Downloads* table, and list the known problems of the candidate with their IDs.
4. **Known issues and limits.** Remove fixed issues from [known-bugs.md](known-bugs.md) (they go into the changelog), and check [known-limitations.md](known-limitations.md) still matches the build.
5. **Roadmap.** Tick finished items in the current candidate's checklist in the [roadmap](todos/future-roadmap.md#v10-release-gates) and recount its header. After tagging, move the closed items to the [roadmap history](archive/roadmap-v0.21-to-rc1.md) and carry the open ones to the next candidate's checklist with their IDs.
6. **README.** Update the download links and the screenshots. The screenshots are assets of the release (`rc1-editor.png`); attach new ones to the new draft, or keep pointing at the older release's assets.
7. **Generated pages.** Run the commands in [CONTRIBUTING](../CONTRIBUTING.md#documentation). Edit only the Markdown: `docs/*.html`, `docs/sitemap.xml` and `docs/INDEX.md` are generated.
8. **Evidence.** Record `tests@macOS`, `tests@Windows` and `tests@Linux` on the commit to tag. Run `python3 tools/check-evidence.py --only-tests` for RC2. Starting with RC3, also record all three screen reader checks and run `python3 tools/check-evidence.py --only-tests --require screen-reader@macOS --require screen-reader@Windows --require screen-reader@Linux` before tagging. The candidate workflow checks automated tests only.
9. **Tag and check.** Push `v<version>`. Then check that the Release run started and built the full package set. Read the draft release's notes and assets against the *Downloads* table before you publish.
10. **After publishing.** Mark the candidate *Published* in the release notes table, and merge the release branch into `main`. Make sure the local tag matches the remote one (`git fetch --tags --force`).

## From the last candidate to 1.0.0

Toucan 1.0.0 ships without code signing on Windows and macOS ([REL-02](known-bugs.md#rel-02)): the same packages as the candidates, ad-hoc signed on macOS. `tools/check-evidence.py` does not require `gatekeeper@macOS`; when signing is funded, pass `--require gatekeeper@macOS:packaged` or add it back to the list in that script.


1.0.0 is tagged from a commit that differs from the last published candidate only in version, changelog and docs, after:

- every gate G1 to G8 in the [roadmap](todos/future-roadmap.md#v10-release-gates) is ticked;
- `python3 tools/check-evidence.py` (all records, not `--only-tests`) passes for that commit;
- no open issue in [known-bugs.md](known-bugs.md) is High, or Medium in the Release area.

For 1.0.0 the release notes page loses its *Release candidates* status table, keeps the candidate sections as history, and gets status `active`.

