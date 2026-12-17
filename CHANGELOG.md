# Changelog

## [Unreleased]

Work toward 1.0.0-rc.2. See the rc2 list in the [roadmap](docs/todos/future-roadmap.md#rc2-checklist-branch-releasev100-rc2).

### Fixed
- **Duplicate placeholder warning (APP-10)** — A missing `{{count}}` now appears once on the translation card. The message follows the placeholder rule’s severity and disappears when you disable the rule or turn off *Show placeholder warnings*.
- **Desktop icons and file associations** — macOS now includes a 1024 px app icon. Linux packages include a scalable icon, and registering project files in Settings uses the packaged desktop and MIME definitions and refreshes the icon cache.
- **Release workflow starts again** — Pushing a version tag failed to start the release run for 1.0.0-rc.1 ([REL-01](docs/known-bugs.md#rel-01)): the CI workflow it calls asked for write access the release run does not grant. That manual packaging path is gone from CI, so releases are built only from the tag, with the full package set. See [packaging](packaging/README.md#when-a-release-run-fails) for what to do when a run fails.
- **Release candidates hear about the next candidate** — A release candidate on the default channel was told only about the final release (APP-07). It now checks the Preview channel until you choose a channel in Settings → About, which shows the channel in use. Choosing Stable there is kept. 1.0.0-rc.1 cannot learn about rc.2 this way; update it by hand.
- **Report… while Send Feedback is open** — With Send Feedback already open, *Report…* on an error brought that form forward and dropped the error (APP-08). It now opens a second form with the error filled in. Asking for Settings on another page while it is open switches to that page.
- **Compare with Folder leaves the project file alone** — Starting, changing or stopping a comparison wrote the whole `toucan.tproj`, with any other unsaved project settings, and created one in a folder that had none (APP-09). Now only the comparison's own entry is written to an existing project file, and a write error is shown in the status bar instead of breaking the command. Taking compared text that needs a language Toucan cannot add now says so instead of stopping silently.
- **About shows the release candidate label** — Settings → About and *Copy version* showed `Toucan 1.0.0` on a release candidate. They now show the full version, such as `1.0.0-rc.2`, as the log and Send Feedback do.
- **MSIX version for a release candidate** — `packaging/Build-Msix.ps1` wrote `1.0.0-rc.1.0`, which MSIX refuses; it now drops the pre-release label (`1.0.0.0`) and checks the version has four numbers.

### Added
- **Verified updates** — Settings → About can download a release package and its signed checksum list, verify its checksum and install it on quit. Choose *Restart and install* to reopen the current project. Automatic downloads are opt-in. See [updates and recovery](docs/install.md#updates).

### Changed
- **Plugin notice after a version change** — Toucan lists previously trusted plugins and desktop components that failed to load. Choose *Review plugins* to see their status in Settings.
- **Plugin API 1.0** — The plugin API that the previews numbered 1.1 to 1.3 ships as 1.0 (`Toucan.Plugins.Abstractions` and `Toucan.Plugins.Testing` 1.0.0). Nothing was removed. Plugins that declare `apiVersion` 1.1, 1.2 or 1.3 are refused with a message to rebuild against 1.0; changing only the manifest is not enough, because their binaries reference the preview package. Plugins that declare 1.0 now also see Needs review. See [plugin versioning](docs/plugins.md#versioning).
- **Final releases may ship unsigned** — Code signing waits for funding ([REL-02](docs/known-bugs.md#rel-02)), so the release workflow no longer stops a final release without the macOS signing secrets, and the release evidence check no longer asks for a Gatekeeper record. When the secrets exist, the app is still signed and notarized.
- **Refreshed app and website icons** — The app icon (Windows, macOS, Linux), the Start screen logo and the website's favicon and touch icons are redrawn from one set of SVG sources in `assets/`. `tools/make-icons.py` and `tools/make-macos-icon.py` regenerate them.

## [1.0.0-rc.1] - 2026-12-11

The first release candidate for Toucan 1.0: frozen contracts, supported project size, update notices, logging and feedback, Compare with Folder, and file layouts that survive a save. Test records for the tagged commit and the packaged-build hand checks are still open. See the [1.0 release notes](docs/release-notes/v1.0.0.md) and [known limitations](docs/known-limitations.md).

### Added
- **Supported project size** — Toucan 1.0 is measured and supported up to 20,000 translations (for example 2,000 keys in 10 languages). Larger projects open with a notice; they work, more slowly. See [performance](docs/performance.md).
- **Update notice on startup** — Toucan looks for a newer release on your channel when it starts (at most once a day) and says so, with a button that opens the release page. Nothing is downloaded or installed. Turn it off in Settings → About. A release candidate is now told when its final release is out.
- **Release packages** — Releases are meant to be built from their tag: a Windows installer next to the portable ZIP, `.deb` and `.rpm` packages and a tarball for Linux on x64 and arm64, and DMGs for Apple silicon and Intel Macs, each with SHA-256 checksums. 1.0.0-rc.1 ships the portable ZIP, the Linux x64 tarball and both DMGs only, because the tag workflow did not start ([REL-01](docs/known-bugs.md#rel-01)). See [installing Toucan](docs/install.md).
- **`Toucan --self-check`** — Checks without opening a window that an installed Toucan starts and reads a project; used on every package before a release.
- **One and Solarized palettes** — Settings → Appearance → Palette offers One (One Light and One Dark, from the Atom editor) and Solarized next to Toucan's own colors. The theme setting still picks light, dark or the system's choice, and buttons, inputs, menus and dialogs take the palette's colors too. Choosing a palette also picks its accent (another accent can be chosen after), and colors you customize are kept per palette.
- **Component gallery for developers** — `Toucan --gallery`, or turning on Settings › Integration › Developer tools and running Component Gallery from the command palette, opens a window with every shared control at rest, hovered, pressed, focused and disabled, in light, dark, any palette and any accent. An overlay marks click targets smaller than 24×24. Tests check the same states and target sizes on the gallery and on the real screens. See [component gallery](docs/component-gallery.md).
- **Send Feedback** — Help → Send Feedback (and *Send feedback* on the Start screen) opens a form for a bug or an idea. It previews the diagnostics it would include (version, system, plugins and the recent log, with secrets and your home folder masked) and opens a pre-filled GitHub issue; nothing is sent until you submit it there. After a crash, the next start offers to report it, and the unexpected-error message has a *Report…* button. The issue templates are now forms with the same fields. Crash reports carry a signature such as `crash-3f9a2b`: if GitHub already has an issue for it, the form offers to add to that issue instead of opening a duplicate (only the signature is sent to GitHub's search), and a crash you already reported or dismissed is not asked about again until the next version.
- **Log files** — The app keeps a log in `Documents/Toucan/logs` (one file a day, rolled at 5 MB, a week kept, and the folder held to 20 MB by default: Settings → Integration → *Log folder limit*). Entries over 64 KB are cut and an entry repeated within a minute is written once with a count, masked like the diagnostics. Settings → Integration lists the folder and adds *Detailed logging* for debug entries; `TOUCAN_LOG_LEVEL` overrides the level. Crashes on any thread are recorded, including during startup. Failures the app handles itself (a file that cannot be read, a provider that refuses a request, a plugin that does not load) are now logged too, with what failed and where, so a bug report's log shows them. The CLI writes its logs to standard error, and `-v`/`--verbose` adds debug entries.
- **Updates are traceable** — Toucan records which versions ran on this machine (`version-history.json` in the user's Toucan folder, the last 20), and the log, Send Feedback's diagnostics and the startup log line give the full version, such as `1.0.0-rc.1`. Each update check is logged with its channel and result, or why it failed. After an update, a notice says which version you came from, with *What's new* opening its release notes (Help → Release Notes does the same at any time).
- **A crash fixed in a newer release says so** — Before offering to report a crash or an error, Toucan looks for its signature (`crash-3f9a2b`) or issue number in the notes of newer releases on your channel. When one fixes it, Toucan names the release and the line from its notes and offers to download it instead; *Report…* still opens the form.
- **Files Toucan could not use are listed once** — When settings, accounts, the translation memory, sync state, the version history or a plugin's settings could not be read and Toucan went on without them, it now logs a warning (`Toucan.Fallback`, event 1001) and shows one notice after start naming each file and the copy it set aside, with *Send feedback*. After an update, the notice says which version left them.
- **Compare with another folder** — Project → Compare with Folder… opens another copy of the project (a release, a branch, a vendor's language pack) read-only beside this one. Every card gets a compared side with that folder's text per language and whether it is the same, different or missing here; *Take* uses one translation and *Take all* the whole card, as one undoable edit. Keys only the compared folder has are listed on their own. Sync… reviews everything to take in one list, by language and by kind (missing keys, untranslated, different text, which is left out unless you include it), and can add a language only the compared folder has. Languages with the same code are paired (`en` with `en-US` when that is the only match), and the pairing can be changed under Languages. The compared folder and pairing are kept in `toucan.tproj` (`compare`) and reopen with the project; nothing is ever written to the compared folder. This replaces copying both packs into one folder with `-review` languages.

### Changed
- **Crowdin is marked as a preview in the app** — The service lists, the Sources panel, accounts and `toucan sources adapters` now show *Crowdin (preview)*.
- **Flutter ARB files keep their layout** — Saving a Flutter project now changes only the messages, descriptions and placeholders you edited; key order, indentation, `@@` headers and unknown `@key` fields stay as they were. Descriptions stay in `@key.description`, so `gen-l10n` keeps them as doc comments, and an `.arb` edited outside Toucan wins over what Toucan remembered. Renaming a message moves its `@key` block with it. Folders with `.arb` files open this way on their own, and projects saved by earlier versions keep their approvals. New language files follow the project's naming (`intl_de.arb` beside `intl_en.arb`).
- **Java .properties files keep their layout** — Java resource bundles (`messages.properties`, `messages_fr.properties`, `messages_fr_CA.properties`) now open as a Java (ResourceBundle) project and save only the entries you edited: comments, blank lines, separators, line continuations and escapes stay. ISO-8859-1 files stay ISO-8859-1, with characters it cannot hold written as `\uXXXX`. Locales come from the file names (`fr-CA`), and the base bundle is the `default` language. Projects saved by earlier versions whose language names differ (the base bundle as `messages`, `fr_CA` as `CA`) keep the previous saving, so their approvals stay attached.
- **Project Properties says how saving treats your files** — Next to the file format, a badge reads *Edits in place* (only the entries you edited change), *Rewrites the file* (the file is written again from the project, keeping what the format lists), *Export only* or *Read only*, with an explanation on hover. It reflects how the open project saves, not just its format. The format matrix in the docs gains the same column.
- **i18next folders edit in place** — A folder laid out as `locales/<lang>/<namespace>.json` now opens through document saving like ARB and Java bundles, so saving changes only the edited keys. Projects saved by earlier versions move over only when their language names match.
- **Contracts frozen for 1.0** — The plugin API (`Toucan.Plugins.Abstractions` and `Toucan.Plugins.Testing` 1.3, `Toucan.Plugins.Avalonia` 1.0), `toucan.tproj`, the `.toucan/` sidecars, `accounts.json`, sync state and the source protocol `/v1` only grow from here. `toucan.tproj` now records `manifestVersion` (1), and a Toucan that finds a newer version refuses the project instead of overwriting it. Unknown settings in `settings.json` are kept. See [compatibility](docs/compatibility.md); the plugin surface is recorded in `docs/api/` and the manifest schema in `docs/toucan.tproj.schema.json`.
- **Plugin API 1.3: comments and metadata in documents** — `DocumentTranslation` gains `Comment` and `FormatData` for formats that keep comments and entry metadata in the file. Existing document formats are unaffected.
- **Strict validation covers whole-file connectors** — With Require valid for approval on, a sync with a service that stores whole files, such as Crowdin, no longer uploads a file whose saved values have validation errors. The plan lists each held file and the values to fix; other files and deletions still go out. The check follows the saved file, so fix and save before pushing again.
- **Settings search narrows the sidebar** — While you search Settings, the sidebar lists only the pages with a matching setting, and no page is highlighted, since the results can span several. Clicking a page, including the one already shown, leaves search.
- **The Search panel's query gets the full width** — Match case, whole word and regular expression moved to a row under the query, beside the filters toggle, so the query box stays readable at the panel's default width.
- **Hover, press and disabled are visible everywhere** — In light mode, icon, row, page, segment and provider buttons showed almost no hover. Every custom control now shows hover and press in both themes, selected and active items react to hover too, and mode tabs, activity buttons and option chips fade when disabled.
- **Larger click targets** — Small icon buttons, the match option chips (Aa, ab, .*), segmented buttons, the Languages panel's counts and the Explorer's expand arrows are now at least 24×24 pixels, the WCAG 2.2 minimum. The language cards are a little taller as a result. Number boxes keep their stacked arrows; the field itself is a full-size target.
- **One scale for sizes and colors** — The app's styles are split into a theme (light and dark palettes, and scales for corner radius, text, icons, spacing and control heights) and component modules that use it. Some corners, text and icons moved by a pixel or two to the nearest step of the scale.
- **Direct editing is the default** — A new install starts with direct editing: change a translation and save, with no Review or Audit stages. Installs that already used Editor › Review › Audit keep it. The Start screen's tips say which workflow is on, with a button to switch (View → Workflow does the same), and their Dismiss button now works and is remembered.

### Fixed
- **New keys and languages in projects split into namespace files** — In a folder of `en/common.json`, `id/common.json` files, a new key without a namespace was accepted and then saving failed with *Choose a resource destination before saving this key*; on an i18next `locales/` folder it was refused. Toucan now asks which namespace to put it in. A key in a namespace only some languages have (two language packs compared side by side, `en` and `id` beside `en-review` and `id-review`) is saved by adding that namespace file for the other languages beside their own files, and a key in a new namespace adds its file for every language. Before, a project with such a namespace could not be saved at all. Adding a language writes one file per namespace (`fr/common.json`) instead of a root `fr.json` without namespaces, and a project with several namespaces no longer refuses it.
- **Language files inside a project folder are read as languages** — `app-one/en.json` was read as the language `app-one`; it is now English.
- **New keys keep a flat JSON file flat** — With Key layout on *Inherit* (the default), a new key in a file of dotted keys (`"home.title": "Home"`) was written nested (`"home": { "subtitle": … }`), so the file ended up mixed. Toucan now reads each file's layout and writes new keys the same way, in i18next `locales/` folders too; a new file for another language or namespace starts in the shape of its neighbours. A Key layout chosen in Project Properties still decides.
- **Files added to a saved project open with it** — Once a project had a `toucan.tproj`, its file list was fixed: a language or namespace file copied in later (`fr.json`, `en/extra.json`, another pack's `en-review/common.json`) never showed up, and a deleted file stayed in the project. Toucan now reads the folder again on open: a new file joins when it matches a file the project has (the same file in another language, or a new namespace beside a language's files), and a deleted file is dropped with a warning. Other JSON in the folder stays out, and a file detached in Project Properties stays detached (`detachedResources` in `toucan.tproj`).
- **More folder structures open with the right languages and namespaces** — `common.en.json`, `common-en.json` and `common_en.json` were read as the languages `common.en` and `common-en`, so edits and new languages failed; they are now English in the namespace `common`, and a new language gets `common.fr.json`. Namespace folders (`common/en.json`, `auth/en.json`) and version folders (`v1/en/common.json`, `v2/en/common.json`) were refused as one key appearing twice; the folder is now part of the key (`common.…`, `v1.common.…`). A folder holding several projects (`app-one/locales/`, `app-two/locales/`) is still refused.
- **Dialogs no longer open twice or get lost** — Asking for a dialog that is already open (Settings from the menu and from Cmd+,, Project Properties, a plugin's dialog) brings that dialog forward instead of opening a second one. Prompts Toucan raises on its own, such as the crash-report offer and *Plugins found*, wait until no dialog is open instead of opening over the one you are using; errors and questions about unsaved or outside changes still come up at once. When the window is brought back (a click, the Dock, Cmd+Tab, Stage Manager) its open dialog comes with it, and a menu item, shortcut, close or quit used while a dialog is open brings the dialog forward instead of doing nothing behind it. See [dialog management](docs/specs/dialog-management/requirements.md).
- **A project opened from the command line opens once on macOS** — The path also arrived as a file-open event, so the project opened twice: messages such as the recovery offer came up twice.
- **Toucan can always be quit** — When closing the project failed, the window stayed open and every later attempt failed the same way, so only Force Quit worked. Now an error while closing, closing again while a close is stuck, or errors that keep coming (three within 30 seconds) offer *Quit now*. Unsaved edits are kept as a recovery draft that Toucan offers to restore on the next start, and if the app still has not exited a few seconds later, it ends itself. Error messages no longer stack up while one is open.
- **Opening a folder that holds several projects no longer leaves a broken project behind** — When the same key appeared twice for a language (a folder of repositories, for example), opening failed halfway: the editor showed no project while Toucan kept watching the folder, so later file changes and closing failed with *A projection contains the same entry/language more than once*. Toucan now refuses the folder and names the key and the two files, so you can open each project's own folder. Files that add a repeated key while a project is open are not loaded, and the open project stays as it was.
- **The Explorer tree is more compact** — The expander had 12px on each side, so labels sat far from their branch. Now the chevron, icon and label sit together and each level indents under its parent's icon; the expander keeps its 24×24 click target.
- **Diagnostics show the build's commit** — The Core version's commit hash (`1.0.0-rc.1+3f9a…`) was masked as if it were a token.
- **Diagnostics masked `key=value` credentials as `key=$2[redacted]`** — Copy Diagnostics and plugin logs now show `token=[redacted]`.
- **Crowdin pushes report what Crowdin actually took** — An import that Crowdin only partly applied (an approved translation, a cleared value, text equal to the source) was counted as pushed and the file treated as in sync. The push now fails and names the strings. Strings are compared in JSON files only.
- **A pull right after a Crowdin push no longer brings old text back** — Crowdin can serve an older export for half a minute or more after a write. For two minutes after a push, another version of that document is not taken for a remote change, so a real edit there shows up up to two minutes later.
- **A new key and its translation go to Crowdin in one push** — Updating a source file changes every language's export, which used to make the translation a conflict.
- **`toucan sources` gives an error instead of crashing when the service is unreachable.**
- **A damaged translation memory is no longer lost** — It was replaced by an empty one on the next save. It is now set aside as `translation-memory.json.corrupt-<time>`, saves are atomic, and a file that cannot be read is not saved over.
- **Translation memory count** — The count and export could report an empty memory until something else had read the file.
- **Line endings survive moving a project between Windows, macOS and Linux** — YAML, PO, XLIFF, RESX, Android, iOS, TOML, Laravel, INI, CSV and full-rewrite JSON files, and Toucan's own `toucan.tproj` and sidecars, were written with the newline of the machine that saved them, so saving on another OS changed every line. Each file now keeps its line endings; a new file, such as a new language, follows the files next to it, or the operating system's newline when there are none. Line breaks inside values and characters such as a lone carriage return are kept as they are. See [formats](docs/formats.md).
- **Projects no longer open with unsaved changes** — In projects that keep comments in a `*.comments.json` file beside the language files, every comment counted as an unsaved edit on open, so closing an untouched project asked to save. This hit projects from earlier versions in particular. Comments are now read as part of what is saved. A 0.23 project with merged file copies still opens with changes, since the merged values are not in the files until you save.
- **Large projects open in seconds** — Every editor row validated itself against the whole project as it was built, so opening grew with the square of the project size: about 4 minutes at 4,000 keys in 10 languages. Rows are now validated when their page is shown, from their own card; the same project opens in 6 seconds. See [performance](docs/performance.md).
- **Settings switches are announced with their label** — A switch or list in a settings row was announced by screen readers without the row's title ("switch, off"). The row now names its control and describes it with the row's description, everywhere in the app.
- **YAML and .properties projects from 0.23 open again** — 0.23 saved each language to a second file at the project root (`en.yaml` beside `config/locales/en.yml`, `en.properties` beside `messages_en.properties`), sometimes with your edits only there, and such projects have not opened since 0.25. They now open with the copies merged into the original files, keeping the copy's value where the two differ, and Toucan lists each difference. Opening changes nothing; the next save writes the merged files and moves the copies to `.toucan/backup/0.23-copies/`. Comments 0.23 kept for these keys are found again.
- **Approvals and comments from 0.24 i18next projects** — Projects saved by 0.24 kept approvals and comments keyed by an exact-resource identity, which the document saving used for i18next since 0.25 did not match, so they were lost on open. They are now matched by language and key.
- **ARB comments from 0.23** — Comments 0.23 kept in `app_<lang>.arb.comments.json` beside an ARB project are read again and written into `@key.description` on the next save.
- **A damaged project file is no longer replaced** — If `toucan.tproj` could not be read, Toucan opened the folder as a new project and the next save replaced the file, with its approvals and settings. It now reports the problem and leaves the file alone.
- **Accounts and settings survive a damaged or newer file** — An unreadable `accounts.json` or `settings.json` is set aside as `*.corrupt-<time>` before a new one is written, and an `accounts.json` from a newer Toucan is left untouched instead of being emptied.
- **Non-UTF-8 files in document projects** — A document read in document saving that is not valid UTF-8 is now read as ISO-8859-1 and written back in it, instead of having its accented bytes replaced.
- **Namespaced JSON keys no longer appear twice** — Saving a namespaced (i18next) project through Save As, the CLI or a new project wrote every key to both `<lang>.json` and `locales/<lang>/<ns>.json`, so reopening it showed each key twice. Namespaces are now written only under `locales/<lang>/`; `<lang>.json` keeps top-level keys that are not namespaces, and an older merged file is rewritten without the copies.
- **Finished commands no longer look busy** — A progress update that arrived after a command finished could be shown after its completion, leaving the command reported as running. Late updates are now dropped.
- **Settings and dialogs have rounded corners on macOS** — Window content drew square corners over the rounded frame.
- **The macOS app icon is the size of other apps in the Dock** — The icon filled its whole canvas instead of following Apple's icon grid, so it drew about a quarter larger than its neighbours. Development builds run outside an app bundle now show it in the Dock too.
- **Hovering no longer changes what a control looks like** — Links turned black, accent bulk-action buttons turned grey as if disabled, color swatches lost their color, and the current page and the selected Settings page lost their accent fill.
- **Translation fields keep their warning or error border on hover** — An empty or invalid value lost its border while the pointer was over it; an error border now also stays while you type.
- **Panel buttons are no longer cut off** — Buttons side by side in the Languages, Machine Translation and Translation Memory panels were truncated at the default panel width. They now stack.
- **Start screen tiles line up** — The first tile's icon column was wider than the others, and the arrows now sit at each tile's right edge.
- **Selected list items show one highlight** — Fluent's selection pill no longer appears next to the highlight, and the New Project framework picker marks the selected framework.
- **Option chips are readable when on** — The text of a checked chip (Aa, ab, .*) now uses the accent color instead of white on a light tint.
- **Project Properties → Resources and Spelling use setting cards** — Like the other pages: files, the selected file, saving, serialization defaults and preview on Resources; checking, the dictionary library and the language's dictionary and word lists on Spelling. The dictionary list shows once a dictionary is imported.
- **Issue bullets line up with the text, and the editing guide is one line** — Issue bullets on a card sit on the first line's baseline, the Add connection buttons centre their icon with the label, and the editing guide on the editor is one quiet line with a dismiss button; the full steps are in its tooltip.
- **Smaller layout fixes** — Language columns in the comparison layout have their gap back; the AI service fields in Settings line up; the Import dialog's detected languages and Files header align with the rest of the page; the selected Settings page tile has a ring; Onboarding opens with its welcome header; the Statistics dialog's Per language header lines up with the cards; chips in wrapping rows no longer touch; and the language progress bars use a quieter track.

## [0.26.0] - 2026-11-25

Review state that follows the text, and content sources: accounts, a sync engine with plans and conflicts, the Sources panel, `toucan sources` commands and a Crowdin connector (preview).

### Added
- **Direct and pipelined workflows** — View → Workflow chooses Direct Editing (edit and save, no Review or Audit stages, no approval markers) or the Pipelined Edit › Review › Audit workflow, shown as a ribbon-style stage bar in the title bar. A new Next Stage command (`Ctrl/Cmd+Alt+M`) cycles the three stages. The choice is remembered; existing installs stay pipelined.
- **Review state follows the text** — Approvals now record the source text they were given for. When the source or the translation changes, in the editor or in a file edited outside Toucan, the approval is withdrawn and the row shows a Needs review badge. Existing approvals are kept and tracked from the first open.

- **Needs review filter** — The Needs review quick filter now shows only approvals that were withdrawn because the text changed; the previous filter is kept as Not approved. The Issues panel shows how many translations need another review and opens the filter.
- **Reject and approve with comment** — Multi-select adds Reject… (withdraw approval and mark Needs review) and Approve with comment…, each one undo step. Approvals still follow the validation policy.
- **Strict validation holds back pushes** — With Require valid for approval on, pushing to a content source leaves out values with validation errors and the sync plan lists each one. Deletions still go out. Connectors that sync whole files, such as Crowdin, are not covered yet.
- **Review history** — Approve, unapprove and reject actions are saved with time, local user name and optional comment to `.toucan/review-history.jsonl` when the project saves, and shown in the inspector. Actions undone before saving are not recorded. The user name is the local account, not a verified identity.

### Changed
- **Secrets key in the system keychain** — On macOS and Linux the key that encrypts saved API keys and tokens now lives in the login Keychain or the Secret Service (GNOME Keyring, KWallet) instead of a file next to them. An existing key moves there on first use. Without a usable store it stays in the file as before; `TOUCAN_SECRET_KEY_STORE=file` keeps it there. If the store is locked, saved secrets read as missing and saving one reports it, instead of creating a new key. Windows keeps using DPAPI.
- **Plugin API 1.3** — Adds `ReviewState.NeedsReview`, the `sources` capability and a manifest `network` block listing the hosts a plugin connects to, shown when trusting it and in `toucan plugins list`. Plugins built for 1.0–1.2 load unchanged and see needs-review translations as Draft. Connections can now be opened for the one plugin that owns them. The `Toucan.Plugins.Abstractions` package is 1.3.0.
- **Content-source adapter contracts** — Plugin API 1.3 defines content-source adapters (`context.AddSourceAdapter`) for key/value services and file stores, with capability flags, sign-in methods, structured errors and registration checks on hosts and endpoints. `Toucan.Plugins.Testing` 1.3.0 adds a fake translation service with injectable faults, a reference adapter and a conformance suite for adapter authors. 
- **Content-source accounts and connections** — Projects list connections under `sources` in `toucan.tproj` (older `sourceConnections` IDs are kept as connections without an owner). Accounts live per user in `accounts.json`, with credentials in the secret store, renewed once across the app and CLI. Toucan signs in with tokens, user and password, OAuth device codes, browser OAuth with PKCE and adapter-defined forms; adapters get HTTP clients limited to their declared hosts, with retries, rate limits and redacted logging. New CLI commands: `toucan sources list`, `adapters`, `accounts`, `login` and `test`; CI can pass `TOUCAN_SOURCE_TOKEN_<CONNECTION ID>`. Each connection opens only its owning plugin. Pull and push are not available yet.
- **Local-folder content source** — A built-in `toucan.sources.local` adapter serves a project folder through the same document-source contract a remote service uses, and Toucan can load, cache and save projects over any document source with the existing format strategies. Opening the babeledit-parity JSON fixtures through the adapter gives the same documents, the same ids and byte-identical saves, and files a save does not target are never touched. A project pulled from a source opens from a local cache without the network until you refresh; a listing that stops early changes nothing and deletes nothing. Read-only sources refuse writes before anything is sent. There is no screen for this yet.
- **Sync with content sources (preview)** — Pull, push and sync against a connected service from a new Sources panel, the Sources menu, commands and `toucan sources status|pull|push|sync`. Every sync shows a plan first: changes coming in, changes going out and conflicts with the shared version, your text and theirs side by side. Differences on a first sync are never merged silently. Changes are written to a journal before they are sent, so a crash or a timeout cannot send one twice; unclear sends are read back first. Rows show whether a change reached the service, apart from whether the file is saved. Includes the Toucan source protocol, a built-in client for it, and a reference server in `samples/`.
- **Crowdin connector (preview)** — A plugin in `connectors/` reads and writes a Crowdin project's source files and translations with a personal access token, through the same Sources panel and `toucan sources` commands. Files that store whole documents are compared one by one, and a conflict means taking your file or theirs. Creating and deleting files stays in Crowdin. It has been tested against a stand-in for Crowdin's API, and its connection, listing and reads against a real project; writes have not been tried on the real service. Toucan now sends a sign-in token only to the service's own address, never to other hosts a plugin declares.
- **Open from a service** — Start screen and Sources menu: choose a service, an account and one of its projects, and Toucan makes a local folder (default under `Documents/Toucan/remote`, changeable), brings the files in and opens it. The recent list shows it as `crowdin:project-name`. Works for services that store files, such as the Crowdin connector.

### Fixed
- **Review state in document projects** — Projects that use document persistence now keep Needs review and the reviewed source across sessions, and a source changed between sessions withdraws the approval. Projects whose configured source language is a regional variant of their files (`en-US` with `en` files) no longer lose approvals on reopen.
- **Pulled review states** — One remote approval the workspace refuses no longer drops the other review states in the same pull.

## [0.25.0] - 2026-11-05

Glossary and message-aware validation, plus safer targeted saves for document projects.

See [v0.25.0 release notes](docs/release-notes/v0.25.0.md) for compatibility and known limits.

### Added
- Project glossary with preferred/forbidden terms, language translations, descriptions, CSV exchange, selected-string matches, and explicit insertion through the Dictionary panel.
- Structural ICU plural/select validation with nested messages, required branches, argument checks and documented syntax limits.
- AI analysis strictness per project and re-translation of findings through the existing explicit preview flow.
- **Destination choices in document projects**: Adding a key asks which source document should hold it only when more than one fits. Duplicating keeps keys with literal dots intact. Adding, removing, or managing languages now works in document projects: new language files are placed where the framework will discover them, and removed languages' files are deleted on the next save (undo cancels the deletion). Choices survive undo/redo and crash recovery.
- **Declared save scopes**: Formats state whether a save rewrites every owned file or only the documents it plans. Only verified formats (JSON and namespaced JSON) use targeted saving.

### Fixed
- Apply configured validation rule enable/severity settings consistently in desktop, CLI, save, native approval and plugin edits; preserve per-rule inheritance and Save As settings.
- Preserve explicit resource mappings during project loading, exclude JSON comment sidecars from resource discovery, and retain generated-resource permissions and identities in workspace projections.
- Validate pending document edits before strict saves and keep unrelated external file changes visible after targeted autosaves.
- Restore clean dirty baselines and stable entry identities after native structural undo; clear saved configuration changes and avoid false dirty state after filling a missing target.
- Reclaim comparison-column width when a language is hidden.
- **CLI saves of document projects**: `toucan set` and `toucan translate` no longer rewrite every file of a document project with the legacy writer. They save only the affected documents, keep identities and metadata, and add a missing language to an existing key in its own document.

## [0.24.0] - 2026-10-25

Editor comfort, resource compatibility and a contextual desktop shell.

See [v0.24.0 release notes](docs/release-notes/v0.24.0.md) for downloads, compatibility and known limits.

### Added
- **Document-level reload conflict presentation**: External file changes reload clean documents immediately while preserving dirty entries and their editing history. Conflicting documents are presented to the user via notification and dialog, retaining their original source versions for targeted resolution.
- **Restart recovery retains custom entry identities**: When a document project has no durable identity catalog, loading uses its matching structured recovery draft checkpoint. Existing catalogs take precedence, external content changes remain conflicts, and a later save persists the recovered IDs with the documents.
- **Versioned document watching and navigation projections**: Watch notifications carry changed paths and content fingerprints. Targeted saves acknowledge only committed file versions, so unrelated external edits remain visible. Old-workspace events are rejected. Core supports clean-document reload with dirty-conflict retention and namespace-first/file-first navigation projections; the desktop Explorer exposes both layouts with entry-ID selection and source origins. Node identifiers stay bounded for deeply nested paths. Editor cards keep duplicate display keys separate and retain literal key names, including dots. Layout/selection changes flush pending edits; Explorer context menus and rename/delete act on the selected structured entry.
- **Recoverable targeted document saves**: The opt-in Core coordinator checks source versions, writes only declared documents, retains encoding/BOMs, and acknowledges the captured revision while preserving newer edits. Undo/redo bindings follow saved renames and deletions. Journal schema 2 restores only writes owned by the save and preserves unrelated files or later external changes; legacy journals remain supported. Affected comment/review sidecars, identity catalogs, and changed manifests participate in the same transaction. Explicit document-capable framework projects use this path in the desktop, with create-only Save As/export and structured recovery drafts.
- **Targeted JSON document planning**: Core separates source reads, framework routing, and optional document serialization. Immutable plans declare only changed document creates, updates, and deletes with source versions and captured workspace revisions. JSON scalar edits preserve surrounding source text; structural edits retain unedited nulls, empty containers, and raw scalars. New files require framework-valid destinations. Explicit document-capable framework projects activate planning and execution; legacy formats retain their existing bulk-save behavior.
- **Async workspace commands and subscriptions**: Core queues plugin commands with bounded waiting, immutable inputs, and cancellation before commit. API 1.2 adds atomic snapshot subscriptions with revisioned deltas, session/origin metadata, isolated subscriber buffers, and explicit resnapshot requests on overflow. Close, reopen, Save As, and disposal end old-session streams; the desktop adapter flushes pending edits before subscribing.
- **Core workspace state and history**: Native and plugin edits now share a UI-independent workspace service with immutable snapshots, revisions, approval policy, dirty baselines, and undo/redo for values, comments, review, and key structure. Plugin API 1.2 adds entry-ID edits with session/revision checks and ambiguity rejection for legacy keys. Workspace state is available during plugin activation and remains readable through teardown; cancelled close preserves history, and Save As changes plugin scope and session identity.
- **Workspace source foundations**: Core now offers opt-in document-aware JSON loading with stable identities, structured key paths, source fingerprints, identity checkpoints, and framework-based destination routing. i18next language variants can share entry identity without merging identical keys from unrelated files. Plugin API 1.2 adds optional document-loading and framework-layout capabilities through existing registration; older plugins remain compatible.
- **Placeholder highlights and live validation**: Placeholders are highlighted inside the native source and target fields across Cards, Line by line, and Focused layouts. Validation appears under the field after a 300 ms typing pause, with severity colors and readable messages. Checks use current source and target text, respect rule enable/severity settings, and never block draft saves. Placeholder checks now identify missing, unexpected, and repeated tokens even when the total count matches.
- **Selectable editor layouts**: Choose Cards, Line by line (keys and visible languages in columns), or Focused (one key at a time) from the editor toolbar. The choice is remembered between sessions; switching preserves edits and selection. Line by line stacks when the window cannot fit readable columns and supports plurals, language filters, review, and audit.
- **Easier access to translation editing**: Cards highlight on hover and selection, with a clearer outline and language badge for the focused field. Use the card’s pencil button, click a language badge, or press Enter/F2 on a selected card to start editing. Keyboard entry keeps the previous editing language when available, otherwise starts with a visible target. Fields have larger click targets and top-aligned multiline text; counters and placeholder warnings stay below the field in narrow layouts. Audit mode remains read-only.
- **Placeholder help in the editor**: A translation value that drops a `{{ }}` placeholder its source has now shows an inline warning naming the missing placeholder (toggle it under Settings → Editor). Right-click a key → Placeholders → "Rename … in all languages" renames a `{{token}}` across every language of that key as a single undo step; the same is available as a command, and a "Sync Placeholder to All Languages" command applies a rename you typed in one field to the rest. No modifier keys, so it works the same on macOS, Windows and Linux.
- **Accessibility pass**: Right-to-left target languages lay out right-to-left in the editor, interactive icon-only controls carry accessible names for screen readers (guarded by a test), and the window and panels lay out at a narrow width with large text without clipping.
- **First-run setup and a feature tour**: The first-run dialog now also sets the default source language and theme, and a one-time, dismissible tour points out editing, keyboard review and the command palette. The empty start screen and the "no keys match" state already offer the actions to open, create or import a project and to add a key.
- **Placeholders in the inspector**: Selecting a key lists the placeholders parsed from its source value (`{name}`, `{{count}}`, `%s`, `:param`, `${expr}`, ICU), so a translator can see at a glance what every translation must keep. The inspector already shows the per-language values with their state (empty, machine, translated, approved), translation-memory matches, source-code references and history.

### Changed
- **Repository and packaging cleanup**: One maintained solution and one MSIX implementation/manifest; Windows packages go to `dist/` with staging under `build/publish/`. MSIX assets are generated at their declared sizes, and local build probes and retired WPF agent configuration are removed.
- **Plugin toolbar contributions**: Commands with toolbar placement now render in the editor and follow registry availability and registration changes.
- **Preview version**: Toucan identifies itself as 0.24.0, with plugin API 1.2. The named release draft collects this version’s changes; remaining acceptance checks are recorded in the editor-comfort spec.
- **Welcome screen and project setup**: Theme-aware artwork, responsive welcome sections, shared framework cards with consistent sizing, and template shortcuts that preselect their framework. The project wizard places aligned project details above its framework selector and scrolls the body above a fixed footer. Redundant welcome navigation was removed.
- The `Toucan.Plugins.Abstractions` package is version 1.2.0 to match plugin API 1.2, including additive resource compatibility contracts.

### Fixed
- **Settings drafts survive delayed saves**: Finishing an earlier plugin settings save no longer replaces text typed while that save was pending.
- **Linux startup without GNOME helpers**: Theme selection uses Avalonia platform settings on Linux, avoiding a startup exception when the optional `gsettings` command is absent. Light, Dark and System preferences remain available.
- **macOS packaging**: Hunspell source and license materials now ship under the app's Resources directory, avoiding a nested-bundle signing failure. Packaging verifies the component materials and app signature, and CI builds the macOS app and DMG.
- **Linked resource paths**: Internal resource links whose targets contain linked ancestors (including macOS's `/var` alias) resolve to the same physical project path. Links outside the project remain rejected.
- **Live placeholder context**: Source edits, linked placeholder renames and undo/redo update target warnings immediately, including independent plural variants. A successful rename no longer warns that the old source token is missing.
- **Unread notification badge**: Reading notification history clears its badge across project/validation refreshes. Retained history and validation counts remain available, while only new notifications increase the badge.
- **Start-screen sidebar**: The project activity rail and its reserved column disappear on the start screen, return after opening a project and hide again when it closes. Preferences remains available from Settings.
- **Menus without a project**: Project editing, save/export, validation, statistics and project properties are hidden until a project opens. Native menus, overflow menus and the command palette use the same rule, including workspace-only plugin commands; global tools remain available.
- **Dialog title bars**: App-owned settings, provider, message and plugin dialogs share themed custom chrome with the main window's caption-button styling. Translation Providers uses its scope switch without a duplicate "Editing:" label.
- **Bulk history (APP-04)**: Copy, namespace move, Replace All, accepted pre-translation and approval batches each undo as one step, restoring review metadata as well as values. Stale translation previews and namespace collisions leave the workspace unchanged. Existing grouped delete history remains supported.
- **Notification access (APP-03)**: The notification badge opens retained history even with no untranslated strings. Validation distinguishes an unchecked project from a clean result.
- **Shortcut customization (APP-02)**: The existing settings editor supports persisted reassignment, conflicts and reset; this issue no longer describes current code.
- **Responsive editor and dialogs**: Editor toolbars grow when controls wrap; resource explanations occupy a separate row. Dialog footers retain their spacing and onboarding content scrolls above its actions.
- **Windows dialog surfaces**: Dialog windows and their backplates use the active theme's opaque background, including dialogs with a Border content root, and follow theme changes while open. Shared color swatches use immutable brushes to avoid UI-thread ownership errors.
- **Empty translations**: Format writers retain intentional empty values by default and honor the project's save-empty setting through GUI, CLI and package saves. Excluding empty values also rewrites a file when its final translation becomes empty, instead of leaving old text on disk.
- **Java properties encoding**: UTF-8 and Latin-1 text load correctly, imported encoding declarations take precedence over detection, and saves retain original filenames. Explicit newline conversion preserves existing UTF-8 text.
- **Rails YAML and sequences**: Locale wrappers no longer become translation key prefixes. Scalar and mapping sequences load and save, existing `.yml`/`.yaml` paths are retained, and new keys join the existing language file.
- **BabelEdit metadata conversion**: Both converters retain concepts directly inside package folders and preserve typed settings and copy templates. Native project saves retain comments and approvals across reopening, language aliases and Save As.
- **Excel interchange**: Import recognizes BabelEdit package, translation ID and per-language approval columns as well as older Toucan workbooks. Export preserves approval per language. Comment and approval changes apply even when translation text is unchanged, and invalid headers are rejected before merging.
- **Document language changes preserve source layout**: Document-aware projects refuse legacy language file creation/deletion until explicit destination planning is available; source language files can be changed in the folder and reloaded.
- **Metadata no longer appears as translations**: JSON and namespaced projects skip `.toucan-metadata.json` and `*.comments.json` during language discovery, keeping sidecar `schemaVersion` and comment/audit entries out of the editor. Comments and audit metadata still load through their dedicated services and remain included in save recovery.

- **Editing keeps focus**: Refreshing a row after an unrelated edit (undo, redo or a bulk operation elsewhere) no longer resets the field you are typing in; the caret stays put.

## [0.23.0] - 2026-10-13

Extension platform: a connector can be built, installed, configured and used without changing Toucan.

### Added
- **Compatibility checks**: A plugin manifest can declare `minHostVersion` and `platforms`. A plugin that needs a newer Toucan, or is not built for this operating system, is not loaded, and the Plugins page and `toucan plugins list` say what to do about it. API and desktop-contract mismatches now say whether to update Toucan or ask the author for a new build. Settings saved by a newer version of a plugin are kept and reported instead of being overwritten, and a settings migration that could never run is refused when the schema is registered.
- **SDK test harness**: `Toucan.Plugins.Testing` runs a plugin's registration and activation without Toucan, with in-memory settings, secrets, notifications and workspace, command states, cancellation on close, and a check that the plugin references no UI assembly.
- **Sample connector**: `samples/Toucan.Sample.Connector` (in-memory service) and, in the separate `toucan-plugins` repository, a REST connector built only from the published SDK packages: a settings form, a Server panel, Pull and Push commands that edit the project through the workspace API and never overwrite what you typed or what the server changed.

### Changed
- **Toolbar buttons use the command registry**: Save, the command palette, the Editor/Review/Audit tabs, the panel toggles and Settings now run the same registered commands as the menus and shortcuts, so they follow reassigned shortcuts and command availability.
- The `Toucan.Plugins.Abstractions` package is version 1.1.0 to match plugin API 1.1.

### Fixed
- **Keyboard shortcuts can be reassigned**: Settings → Shortcuts now edits shortcuts with conflict detection and a reset to default, and the overrides are stored per user. Previously the page only listed the fixed shortcuts.

## [0.22.0] - 2026-10-09

Safer saves: files are replaced atomically, a failed or interrupted multi-file save is rolled back, drafts with validation findings can be saved, and unsaved edits survive a crash.

### Added
- **Recovery after a crash**: Toucan writes your unsaved edits to a recovery draft every few seconds (in `Documents/Toucan/recovery`, outside the project). When you reopen the project it offers to recover them. Edits to a value that was changed on disk in the meantime are skipped and listed, never overwritten. Discarding changes on close deletes the draft. Drafts include deleted and renamed keys and approval changes, not only edited values; a deleted key is only removed again if its value on disk is unchanged.
- **Interrupted saves are detected**: Before a save, Toucan copies every file it may touch (language files, comment and audit sidecars, the manifest) to `.toucan/recovery`. If Toucan stops mid-save, the next open offers to restore those files or keep what is on disk. After a successful save the copies stay as the previous version.
- **Files changed outside Toucan**: Saving no longer overwrites a language file that was edited outside Toucan since it was opened or last saved. You are asked first, and nothing is written until you confirm.
- **Strict approval policy**: Project Properties → Saving has a new "Require valid translations to approve" switch. When on, a translation with validation errors cannot be approved, and bulk approval skips those items and says how many. It is stored as `requireValidForApproval` in `toucan.tproj`.

### Changed
- **Atomic saves**: Files are written to a temporary file in the same folder, flushed to disk and then swapped in, so a crash or write error no longer leaves a half-written file. This covers translation files, the project manifest, comment and audit sidecars, and encoding or line-ending rewrites.
- **Drafts can be saved with validation errors**: Saving no longer asks "Save anyway?". The file is saved and the findings appear in the Issues panel, with the count in the status bar. Automatic saves also go through.
- **Failed saves roll back**: If one file of a save fails (permissions, a full disk, a locked file), the files already written are restored, the edits stay unsaved, and the message says what happened. Permission errors are reported instead of ending the save with an unhandled error.

- **"Check for issues when saving"**: The old "Validate before saving" setting did nothing; it now controls whether the check runs on save. Findings are listed in the Issues panel and never stop a save. The Options text no longer claims errors block the save.

### Fixed
- **Files left behind by a failed save**: If a save created a file the project did not have before (for example a new namespace file) and then failed, the new file is removed again when the other files are restored.
- **Language codes after a failed save**: With language aliases configured, a save that failed halfway left items under their file code instead of their display code.

## [0.21.0] - 2026-10-08

Format fidelity and CI: a support matrix for every built-in format, protection against saves that would drop content (Android XML, RESX), fixes for YAML, Laravel PHP, TOML, Java properties, JSON and XML round-trips, and a build-and-test workflow on Windows, macOS and Linux. Also a unified title bar on Windows and Linux, a reusable editable table, and a tidier Project Properties page.

### Added
- **Continuous integration**: Pull requests and pushes to `main` and `release/**` build `Toucan.CrossPlatform.slnx` and run the Core and Avalonia tests on Windows, macOS and Linux, and upload coverage reports.
- **Format support matrix**: [docs/formats.md](docs/formats.md) lists, for every built-in format, the versions that work, what survives a save and what does not. It is generated from the code and checked by a test.
- **Unsafe saves are blocked**: Android XML projects that contain `<plurals>`, other resource types or `translatable="false"`, and RESX projects with non-string resources, `<metadata>` or files not named `Resources*.resx`, open with a warning, and saving them in place is refused, because Toucan would rewrite the files without that content. Save As still writes a copy.
- **Stability checks**: For every loadable format, saving the same data twice gives identical files, save → load → save changes nothing and creates no new files, and locale variants (`pt-BR`, `zh-Hans`) keep their identity.
- **Regression tests for 0.17.1 fixes**: Merged items stay clean after an external merge, `DirtyStateChanged` fires once per transition under concurrent checks, auto-save survives disposal mid-save, and iOS `.strings` escapes and Java `.properties` line continuations round-trip.
- **Round-trip fixtures**: Every loadable format is checked for multiline text, CRLF, quotes, backslashes, unicode, placeholders, markup, separators, leading spaces, tabs, percent signs, `$`, and YAML-looking words and numbers.

### Changed
- **Unified title bar on Windows and Linux**: The top bar now extends into the title bar like on macOS: the menu, command palette and mode tabs share one row with Toucan's own minimize, maximize and close buttons, the empty area drags the window, and the Toucan name shows on every platform. When the window is too narrow for the whole menu, the items that do not fit fold into a “…” menu instead of overlapping the search box.
- **Editable tables**: Provider options and secrets, and the copy templates in Settings and Project Properties, now use one table control: column titles, borderless cells that show an outline on hover and focus, a divider between key and value, and a remove button on each row. Provider schema keys stay read-only and cannot be removed.
- **Machine translation provider list**: "Needs API key" shows only on the selected provider. Providers without a key are shown in gray instead of each carrying a badge.
- **Project Properties**: The General page has a Files group with the project folder, the file format and its support level (Full or Limited), and what the format does not keep when saving (see [docs/formats.md](docs/formats.md)). Languages are split into Source language and Project languages (with a Manage button), so the labels no longer wrap. The description box has a placeholder, and the sidebar shows the format's name instead of its ID.

### Fixed
- **Borderless text boxes everywhere**: The borderless look of table cells leaked to every text box in the app. It now applies only inside editable tables.
- **Multi-line inputs**: Comment, description and context boxes start the text at the top instead of the vertical center.
- **Compact toolbar and panel headers**: Icon buttons in the panel headers and the editor toolbar are smaller (26 px) with rounded corners and a hover state, and the headers and toolbar are 36 px tall instead of 44 px. The Explorer and Inspector headers match the editor's filter toolbar height, so the divider lines up across the three columns.
- **Mode tab hover**: Hovering Editor, Review or Audit no longer draws a second, lighter box inside the tab.
- **Laravel PHP**: Multiline values were lost on load, and `\\` was read as two backslashes. The loader now reads single- and double-quoted strings, `array()` syntax, comments and nested arrays properly, and skips computed values.
- **TOML**: Backslashes, carriage returns, `\uXXXX` escapes and trailing comments are read correctly; literal `'strings'` are no longer unescaped.
- **Java properties**: A value with leading spaces keeps them, and `\r` and `\f` are escaped.
- **XML formats**: Carriage returns in Android XML, RESX and XLIFF values survive a save.
- **JSON numbers and booleans**: `10` and `true` are written back as a number and a boolean unless you edit them, instead of becoming `"10"` and `"True"`.
- **YAML flat keys**: A file that uses flat dotted keys (`"a.b.c": x`) is saved flat instead of being rewritten as nested maps, and quoted keys load without their quotes. A key that is also a parent (`app` and `app.title`) is written as flat keys instead of an invented `__self` entry.
- **YAML scalars**: `on`, `off`, `y`, `n`, `~`, numbers such as `1.0` and `007`, and hex-like text are quoted so YAML 1.1 readers keep them as text. Backslashes and carriage returns in quoted values load correctly.

## [0.20.2] - 2026-10-07

Format fixes (XLIFF no longer loses source text, notes and state on save; RESX and ARB language and metadata bugs), a new app icon, and documentation pages and a web manifest on the website.

### Added
- **Website documentation**: The plugin guide, AI Integration, provider settings, architecture, roadmap, known issues and the other guides are now pages on the website, behind a new Docs index, instead of links to GitHub. `python3 tools/build-docs.py` builds them from `docs/*.md`.
- **Web manifest**: The website has a `site.webmanifest` and the full icon set, including maskable icons.

### Changed
- **App and website icon**: A new toucan icon on a rounded black square replaces the old logo in the app (window, title bar, macOS and MSIX packages) and on the website.
- **Website styles**: `site.css` is split into `base.css` (shared by every page), `home.css`, `changelog.css` and `doc.css`, and the theme toggle moves to a shared `site.js`.

### Fixed
- **XLIFF save no longer loses data**: Saving wrote the key as `<source>` and the first language as `source-language`, and dropped notes, state, `datatype`, `original` and other elements. The source text is now loaded and written back with the unit's notes, attributes and extra elements (such as Angular's `context-group`). Units go back to the file they came from instead of a new `<language>.xlf`, untranslated units keep their source, a unit gets `state="translated"` once it has a translation, and XLIFF 2.0 files stay 2.0. An untranslated unit now shows an empty value instead of its source text.
- **RESX language detection**: Only a real culture name counts as a language. `Views.Home.Index.resx` and `Resources.Designer.resx` are no longer read as languages `Index` and `Designer`.
- **ARB metadata**: `@key` objects (description, placeholders) and other `@@` header entries such as `@@last_modified` survive a save, so Flutter's `gen-l10n` keeps building.
- **ARB region locales**: `app_en_US.arb` loads as `en_US` (and `intl_zh_Hans_CN.arb` as `zh_Hans_CN`) instead of `US`, and saves back to the same file. `@@locale` still wins over the file name.

## [0.20.1] - 2026-10-07

Documentation and website update: a browsable changelog, a smaller release plan through v0.30, and refreshed architecture and branding guidance.

### Added
- **Website changelog**: A searchable release history with expandable notes, version permalinks, and the website’s shared light/dark theme, linked from the homepage and roadmap.

### Changed
- **Roadmap**: Split the path to v1.0 into ten focused releases, v0.21–v0.30, with completion gates and separate milestones for snapshot sources, CRUD synchronization, and the first online connector.
- **Documentation**: Refresh application and Core architecture, branding guidance, and the docs index; align the README and website roadmap.
- **Website theme**: Share the homepage and changelog styles and adjust responsive navigation for the new page.

## [0.20.0] - 2026-10-07

AI Integration: one app-wide switch, off by default, for Claude, OpenAI-compatible servers and Gemini, with prompts you can read and edit and a new Clarity check for source strings. API keys move to one encrypted secret store. Also: color schemes, an update check, search options, per-project encoding and line endings, pinned recent projects, ghost-text suggestions and a keyboard shortcut sheet.

### Added
- **AI Integration**: AI is now its own integration under Settings → AI, separate from machine translation. One switch turns every AI feature on or off for the whole app. It is **off** by default, and a first-run onboarding step asks whether to use it. Pick the service (Claude, OpenAI or a compatible server such as Ollama, or Gemini), the model, endpoint and key, and test the connection before saving. See [docs/ai-integration.md](docs/ai-integration.md).
- **Open, editable prompts**: Every AI feature's system prompt is a plain file. The defaults ship in [`Toucan.Core/Ai/Prompts`](Toucan.Core/Ai/Prompts). Edit them under Settings → AI → Edit prompt… for all projects (`Documents/Toucan/prompts`) or for one project (`.toucan/prompts`, safe to commit). Prompts take `{{variables}}` and `{{#sections}}`, and a variables panel lists what each prompt can use.
- **Clarity AI**: Translate → AI → Check Source Clarity… reviews source strings for ambiguous words, strings too short to translate without context, concatenation, idioms and unclear placeholders. It suggests a clearer source string and a note for translators. Findings go to the Issues panel.
- **Secret store**: Every API key and token, for providers and AI services, is kept in one encrypted store in your user profile (`secrets.json` next to `secret.key`), never in `providers.json` or a project folder. Settings → Data & privacy lists stored secret names and removes them.
- **Pin recent projects**: Pin a project from the Start screen or from Settings → General → Recent projects. Pinned projects stay at the top of the list (Start screen and Open Recent), and they do not count toward the list limit. The old WPF pin button never saved anything; this one does.
- **Recent projects settings**: Choose how many projects to remember (1–50), whether Clear keeps pinned projects, and manage the list (pin, unpin, remove) from Settings → General.
- **Preferred language from recent projects**: With "Detect preferred language from recent projects" on, the source language for new projects, and for projects that name none, comes from the most recently opened project instead of the Default language setting. Off by default.
- **Ghost-text suggestions**: When you focus an empty translation field, the best translation-memory match for its source text appears inside the field in faint italics. Press Tab to accept it; type to ignore it. Follows Settings → Translation memory → auto-suggest and the similarity threshold.
- **Keyboard shortcut sheet**: Cmd/Ctrl+/ (or Help → Keyboard Shortcuts) shows every shortcut grouped by menu. Esc or a click outside closes it.
- **Color schemes**: Settings → Appearance offers accent presets (Toucan, Ocean, Forest, Sunset, Rose, Violet, Graphite) or a custom accent and per-color edits, separately for light and dark. Colors preview live; Save keeps them, Cancel undoes them.
- **Update check**: Settings → About → Check for updates looks at GitHub Releases and says whether a newer version exists. The release channel (Stable or Preview) decides whether pre-releases count. It never downloads or installs anything.
- **Search options**: The Search panel has match case, whole word and regex toggles, highlights matches in the results, and Replace uses the same options.
- **Encoding and line endings per project**: Click the encoding or line-ending item in the status bar to choose UTF-8 or UTF-8 with BOM, and LF or CRLF, for the project's translation files. Applied on the next save. Java `.properties` keeps ISO-8859-1.

### Changed
- **Claude, OpenAI and Gemini are AI services, not translation providers**: Machine translation lists one **AI** provider instead. It uses the AI service and the editable Translate prompt from Settings → AI, and is only offered while AI is on. On first run, the old providers' endpoint, model, key and custom prompt move to AI Integration, and a project or preference that names one of them gets the AI provider. The CLI still accepts `-p claude`, `-p openai` and `-p gemini` as `-p ai`, and `TOUCAN_AI_BACKEND` turns AI on for one CI run.
- **Analyze with AI**: Uses AI Integration and its editable Analyze prompt instead of the OpenAI provider's settings, so it works with Claude and Gemini too. It replaces only earlier AI findings in the Issues panel, not validation results.
- **Provider keys**: `providers.json` (app-wide and per project) no longer stores keys; values move to the secret store the next time provider settings are saved. Keys written by older versions are still read.
- **CLI**: `toucan translate` prints why items failed, and passes the project's context and prompts to the provider.
- **Built-in modules**: The built-in formats, providers, validation rules and framework profiles now load as compiled-in modules, the same way plugins do. Settings → Plugins lists them (read-only, with versions) after your plugins, and `toucan plugins list` shows them too. Settings → Validation lists every registered rule, plugin rules included. Plugin API stays 1.0.
- **Settings lists**: Lists in Settings, Project Properties and Provider Settings (recent projects, colors, copy templates, AI features, rules, secrets, built-in modules) share one style, with search on longer lists and a message when a list is empty.

### Removed
- **WPF app source**: The WPF app is no longer in `main`; its source is on the [`legacy/wpf`](https://github.com/rasyidf/Toucan/tree/legacy/wpf) branch. Its last release was 0.17.3.

## [0.19.0] - 2026-10-06

Command palette, a new title bar, Claude and Gemini translation providers, and a UI polish pass across the Avalonia app. The Avalonia app is now the Toucan app on Windows too; the WPF app is deprecated and 0.17.3 was its last release.

### Added
- **Claude and Gemini translation providers**: Pre-translate with Anthropic Claude (Messages API) or Google Gemini (a free AI Studio key works). Both appear in the Machine Translation panel, the Pre-translate dialog and Provider Settings, send up to 20 texts per request, add the app context and formality to the prompt, and report the provider's error message. See [docs/provider-settings.md](docs/provider-settings.md).

- **Command palette (Avalonia app)**: Cmd/Ctrl+Shift+P (or the pill in the title bar) opens a searchable list of every menu command with its shortcut. Type words in any order, Up/Down and Enter to run, Esc to close; commands that cannot run right now sink to the bottom. It reads the menu definitions, so new menu items appear in it automatically.
- **Title bar**: Logo and name, a save-state chip (`Unsaved` / `Saved`, click to save) and the palette pill centered in the bar. On macOS the Zen-mode header now clears the window controls.
- **Settings search**: A search box above the Settings sidebar filters individual settings across all pages.
- **Screenshot harness**: `TOUCAN_TEST_SCREENSHOTS` renders every window, panel and dialog headlessly; see [docs/visual-review.md](docs/visual-review.md).

### Changed
- **Windows**: The Avalonia app (tested on Windows) is the supported app on Windows, macOS and Linux. The WPF app is deprecated; its last release is 0.17.3. Windows builds ship as a portable x64 zip for now.
- **UI polish (Avalonia app)**: Settings and Project Properties use a left page list with grouped rows; Settings has a search box that filters individual settings; plugin cards show status, details and actions; New Project, Provider Settings, Statistics, Import and Pre-translate use the same grouped style; the side panels, pager and hidden-namespaces footer are tidied.

### Fixed

- **PO round trip (FMT-01 save, FMT-02, FMT-03)**: plural entries (`msgid_plural`, `msgstr[N]`) are kept, `msgctxt` is kept apart from `msgid` (key is `msgctxt` + U+0004 + `msgid`, as gettext does), and `#,` flags, `#:` references, translator comments and the header survive a save. `#, fuzzy` maps to "not approved". Entries are written back to the file they came from (for example `fr/LC_MESSAGES/messages.po`) instead of a new `<language>.po` at the root.

- **PO language detection (FMT-01)**: `<lang>/LC_MESSAGES/<domain>.po` projects now load one language per folder; the language comes from the `Language:` header, then the folder, then the file name.
- **CSV multi-line values (FMT-04)**: the loader parses RFC 4180 records, so quoted values with line breaks are no longer cut off; the saver now quotes values containing a lone `\r`.
- **Right-click menus**: The editor cards' menu is now a flyout like the Explorer's, with icons and Indonesian labels (the old menu type never appeared on macOS).
- **Pre-translate**: The source language is no longer offered as a target language; the preview text is selectable; empty language lists show a message.
- **DeepL requests**: Free-plan keys (ending in `:fx`) now use `api-free.deepl.com` automatically; the key is sent in the `Authorization` header instead of the request body; `en-US` sources and `fr-FR` targets are sent as DeepL expects (`EN`, `FR`); More/Less formality is now applied (as `prefer_more`/`prefer_less`); errors include DeepL's message.
- **Explorer right-click menu on macOS**: The key menu (Add Key, Rename, Delete, …) did not appear; it is now a flyout like the app's other menus.

## [0.18.1] - 2026-10-06

Indonesian localization, a Machine Translation panel, `.tproj` file association and a proper macOS installer. Windows stays on 0.17.3.

### Added
- **Localization (Avalonia app)**: Menus, panels, dialogs, settings, tooltips, pagination and the status bar are translated to Indonesian (id-ID); choose it under Settings → General → Interface language and restart. Translations are embedded JSON maps keyed by the English text (`Locales/Strings.{culture}.json`), so a missing entry falls back to English, and a test fails when a UI string has no translation. Messages built at run time are still English.
- **Edit menu**: Cut Key Values and Trim Line by Line; copy-template shortcuts now cover all five templates.
- **WPF parity record**: [docs/archive/wpf-parity.md](docs/archive/wpf-parity.md) lists what the Windows app had, what moved, and what was deliberately left behind, so the WPF app can be retired.
- **Machine Translation panel (Avalonia app)**: Right-hand panel with a provider picker built from the registered providers (plugin providers included, with a "Needs API key" badge), quick actions (translate selected key, fill empty values in view, Pre-translate, provider settings), and the last run's results. The Pre-translate dialog now lists the same registered providers, and the provider chosen there carries over to the panel.
- **`.tproj` file association (Avalonia app)**: Settings → Integration registers Toucan for `.tproj` files: per-user registry keys on Windows, a `.desktop` file and MIME type on Linux. On Windows it also manages the "Open with Toucan" folder menu entry. `Toucan.app` now declares the type in its Info.plist, and the app opens files that Finder passes to it.
- **macOS DMG installer**: Releases ship `Toucan-<version>-osx-<arch>.dmg` with the usual drag-to-Applications window, next to the zip. `packaging/build-macos-app.sh` writes it (styled when `create-dmg` is installed, plain `hdiutil` otherwise).
- **macOS signing and notarization (optional)**: `packaging/build-macos-app.sh` signs with a Developer ID and the hardened runtime when `SIGN_IDENTITY` is set, and notarizes when `NOTARY_PROFILE` is also set. Without them the build is ad-hoc signed as before.

### Fixed
- **macOS app icon**: `Toucan.app` had no icon and showed as a blank gray item in Finder and the Dock; the build now generates `AppIcon.icns` from the logo.

### Docs
- First-launch steps for macOS Gatekeeper now match macOS 15: Privacy & Security > Open Anyway, since right-click > Open no longer bypasses it.

## [0.18.0] - 2026-10-01

First macOS and Linux release. The Avalonia app now targets `net10.0` (it targeted `net10.0-windows` before, so no earlier version ran on macOS or Linux). The Windows build of 0.18.0 is not out yet; Windows stays on 0.17.3 until it is.

### Added
- **Plugin system (preview, Avalonia app and CLI)**: Plugins are .NET assemblies in `Documents/Toucan/plugins/<id>/` with a `plugin.json` manifest. They can add file formats, translation providers, validation rules and framework profiles. See [docs/plugins.md](docs/plugins.md) and `samples/Toucan.Sample.Plugin`.
- **`Toucan.Plugins.Abstractions`**: Small contract assembly and NuGet package (plugin API 1.0) that plugin authors reference; Toucan supplies it at run time so types match.
- **Trust model**: Plugins load only when enabled and when you have trusted their exact files (SHA-256 of the plugin folder); changed plugins ask again. Settings → Plugins page, a startup prompt for untrusted plugins, and a signature seam (plugins show "Not signed"; signing becomes mandatory later).
- **CLI**: `toucan plugins list|trust|revoke|enable|disable`, `--allow-plugin <id>` for a single run, `TOUCAN_PLUGINS_DIR` and `TOUCAN_PLUGIN_POLICY`.
- **Plugin guide and sample**: [docs/plugins.md](docs/plugins.md) and `samples/Toucan.Sample.Plugin` (tab-separated-values format plus a TODO/FIXME rule). The sample is built and exercised by the test suite, and verified to build against the packed NuGet package alone.
- **Plugins page and menu entry**: Settings → Plugins lists every installed plugin with status, what it provides, signature, hash and folder, with enable, Trust… and Revoke actions; Settings menu → Plugins… opens it.
- **Manifest `entryType`**: Optional, for assemblies that contain more than one plugin class.
- **Cross-platform solution**: `Toucan.CrossPlatform.slnx` builds and tests everything except the Windows-only WPF projects.
- **macOS and Linux builds**: `Toucan.app` for Apple silicon and Intel, and self-contained tarballs for Linux x64 and arm64.
- **Avalonia app (macOS and Linux)**: Zen mode, Editor/Review/Audit modes, and side panels (Explorer, Search, Issues, Source Code, Translation Memory, Languages, Inspector).
- **macOS app bundle**: `packaging/build-macos-app.sh` builds a self-contained, ad-hoc-signed `Toucan.app`.
- **Tests**: 275 Core tests (format round trips and conventions, composition root, plugin host, trust policy, sample plugin) and 48 Avalonia tests (plugin prompt and page, headless render).

### Changed
- **Formats are identified by string IDs** (`json`, `android-xml`, `po`, …) instead of the `SaveStyles` enum. Project files now store `"saveFormat"`; old `"saveStyle"` values are migrated on load and not written back. A project whose format is not installed now fails to open with a "format unavailable" message instead of being read as JSON.
- **Format conventions live on the format**: default file path, language files, comment storage and detection rules come from each save strategy, replacing four duplicated tables. The export and import pickers list whatever formats are registered.
- **Shared composition root**: `AddToucanCore()` is used by the app and the CLI. The CLI now supports every format, including Java `.properties` and Laravel PHP, and takes providers from the same container.
- **Translation provider settings** are built from the registered providers, so plugin providers appear alongside the built-ins.
- `ValidationContext.Settings` became `ValidationContext.PrimaryLanguage` (rules only ever read the primary language).
- **CLI**: `export -f` accepts a format ID (`android-xml`) or the old enum name (`AndroidXml`); `list-formats` prints IDs with display names. The export picker in the app lists formats in registration order rather than a hand-written order.
- **One version number**: The app version is set once, in `Directory.Build.props`. `publish.ps1`, the Inno Setup script, `packaging/Build-Msix.ps1` and `packaging/build-macos-app.sh` read it. The v0.17.3 builds reported assembly version 0.17.2, and the CLI reported 1.0.0.
- **Docs and website**: The website (`docs/index.html`), README, roadmap, and shipped-feature list now agree on versions (0.18.0 for macOS and Linux, 0.17.3 for Windows), platform status, and the road to 1.0 from `docs/todos/future-roadmap.md`.
- **Core test project** targets plain `net10.0` and references the test SDK, so `dotnet test` works on macOS and Linux.

### Breaking changes (for code built on `Toucan.Core`; the WPF projects still need updating)
- `ISaveStrategy` / `ILoadStrategy` expose `string FormatId` instead of `SaveStyles Style`; `ISaveStrategy` also requires `DefaultFilePath(language)`.
- `ITranslationStrategyFactory` looks formats up by ID and exposes `SaveStrategies`; `IProjectService.CreateProject/CreateLanguage/Save` and `ICommentPersistenceService` take a format ID (`SaveStyles` overloads remain for the comment service and the factory). `IProjectService` gains `GetDefaultFilePath` and `GetLanguageFiles`; `IProjectLifecycleService.CreateAndOpenProjectAsync` takes a format ID.
- `IFrameworkProfile.DefaultFormat` is now `DefaultFormatId` (string).
- `ProjectSettings.SaveFormat` replaces `SaveStyle` as the stored value (`SaveStyle` remains as a compatibility property that returns JSON for plugin formats).
- `ProjectOpenStatus.FormatUnavailable` and `FormatUnavailableException` are new; projects with an unavailable format no longer fall back to JSON.
- The plugin-facing types moved to `Toucan.Plugins.Abstractions` with their namespaces unchanged, so source compiles but the assembly reference is new.

### Fixed
- **API keys on macOS and Linux**: Provider API keys are encrypted with AES-GCM and a per-user key file (owner-only permissions), because DPAPI only exists on Windows. Before this change the Avalonia app fell back to base64 when DPAPI was unavailable.
- New projects in Gettext PO, INI, Java `.properties` and Laravel PHP formats no longer default to `en.json`.
- Save As on a project no longer resets its format to JSON when the format came from a plugin.

## [0.17.3] - 2026-07-06

### Added
- **Two-tier settings architecture**: New `ProjectDefaults` template (`project-defaults.json`) provides default values for new projects and acts as fallback when a project doesn't override a field.
- **"Manage Project Defaults" window**: 5-page master-detail editor (Editor, Translation, Validation, Source Code, Features) accessible from Settings → Editor.
- **Validation settings page**: Per-rule enable/disable toggles with severity selection (Error/Warning/Info) for all 6 built-in rules.
- **Translation Memory settings page**: Similarity threshold slider, scope selector (Global/Project), auto-suggest toggle, max suggestions, clear/import/export buttons.
- **Source Code settings page**: Framework presets dropdown (i18next, Android, Flutter, .NET, iOS, Rails, Gettext, Generic JSON) that auto-populates scan extensions, excluded dirs, locale folder pattern, and key matcher regex.
- **Data & Privacy settings page**: Clear filter history, recent projects, TM data; export/import settings backup; reset to factory defaults.
- **Update panel in About**: "Check for updates" and "Update channel" (Stable/Preview) UI shell for future auto-updater.
- **Copy templates CRUD**: Dynamic 1–5 template list with add/remove (replaces fixed 3 textboxes) across app settings, project defaults, and project properties.
- **Reusable `LanguageListEditor` component**: Shared WinUI-style card list for language management, used by both Manage Languages dialog and Suggested Languages settings.
- **`EffectiveSettingsResolver`**: Static helper that merges nullable project fields with defaults for consumption by the engine.
- **Framework-connected source code config**: Locale folder pattern and key matcher regex fields, auto-populated from framework presets.

### Changed
- **Settings dialog expanded to 12 pages**: General, Appearance, Editor, Translation, Validation, Translation Memory, Source Code, Keyboard Shortcuts, Languages, Integration, Data & Privacy, About.
- **Settings sidebar**: VS Code-style left accent border indicator on selected item with proper card background; no rounded corners, flush left edge.
- **Activity bar**: 3px left accent border on active panel with card background; properties moved into Style triggers for proper WPF precedence.
- **"Add ID" → "Add Translation Key"**: Renamed in menu, toolbar, keybinding list, and dialog title.
- **PromptDialog redesigned**: Mica backdrop, `ui:TextBox` with icon and placeholder, validation (won't dismiss on empty), "Add" button instead of "OK".
- **Mode selector bar**: Increased height (26→30px), font size (11→12px), adjusted padding to prevent text cropping.
- **About menu**: Now opens unified Settings dialog at the About tab instead of a standalone window.
- **Plain text keys**: Changed from CheckBox to ToggleSwitch control.
- **Validation severity ComboBox**: Widened from 100→120px to prevent "Warning" truncation.
- **TM Scope ComboBox**: Widened from 140→200px.
- **Copy templates**: Upgraded from raw Border+TextBox to proper `ui:CardControl` list items.
- **Project Languages list**: Upgraded from plain text list to `ui:CardControl` card items.
- **Suggested Languages**: Now uses shared `LanguageListEditor` component with proper WinUI card styling.
- **Settings dialog alignment**: Sidebar and content top padding aligned (4px) across all 3 settings dialogs.
- **Startup toggle**: Moved from Integration page to General page.
- **App language list**: Expanded from 2 to 8 languages.

### Added (AppOptions model)
- `BackdropType`, `FontSize`, `TmAutoSuggest`, `TmMaxSuggestions`, `DefaultProjectLanguages`, `CopyTemplates` (list replacing Template1/2/3).

### Added (ProjectSettings model)
- `ValidateOnSave`, `ValidationRules`, `ScanExtensions`, `ExcludedDirectories`, `AutoScanOnOpen`, `PreservePlaceholders`, `PreviewBeforeApply`. Made editor/feature fields nullable for override semantics.

### Removed
- **Standalone `AboutDialog`**: Replaced by About page in Settings. `AboutViewModel` and DI registration removed.

## [0.17.2] - 2026-07-06

### Fixed
- **Issues panel grouping**: Validation issues now grouped by rule type with headers showing counts. Right-click context menu to dismiss one, dismiss all of a type, or dismiss all.
- **Search panel sizing**: Regex/chevron buttons and Search button now align properly with TextBox and ComboBox heights.
- **Source Code panel**: Removed excess top padding on filter. "Open Settings" now opens project settings (not app preferences). Post-scan empty state shows "No key usages found" instead of the configure buttons.
- **Explorer list view foreground**: Removed hardcoded gray text; items now use theme-aware text brush matching the tree view.
- **Status bar click actions**: Mode badge cycles Editor→Review→Audit. Translation stats runs validation and opens Issues panel. Git status focuses the Source Control panel.

## [0.17.1] - 2026-07-06

### Fixed
- **DiffMergeEngine dirty tracking**: Merged items (added/modified from disk) now update their baselines via `MarkSaved`, preventing perpetually-dirty state after non-conflicting merges.
- **AutoSaveService dispose crash**: Guarded semaphore release against `ObjectDisposedException` when `Dispose()` is called during an in-flight save; marked `_disposed` volatile for cross-thread visibility.
- **TranslationManagementService double-fire**: Eliminated TOCTOU race in `RaiseDirtyStateChangedIfNeeded` by computing dirty state inside the lock, preventing duplicate `DirtyStateChanged` events.
- **External reload threading**: Auto-reload and merge paths now dispatch through a UI-thread marshaler (`SetUiDispatcher`), preventing cross-thread updates to UI-bound collections.
- **iOS .strings escape corruption**: Replaced chained `string.Replace` with single-pass character scanner; `\\n` in .strings files now correctly produces literal backslash+n instead of a newline.
- **Java .properties line continuations**: Added `JoinContinuationLines` that handles trailing-backslash multi-line values per the spec; multi-line values are no longer truncated to the first line.

## [0.17.0] - 2026-07-03

### Added
- **Search & Replace (FG-07)**: global search across all keys/values/languages with regex support, scope filtering, replace preview, and search history.
- **Bulk Operations (FG-08)**: multi-select mode with bulk delete, move to namespace, pre-translate, approve, and copy source→target language.
- **Custom Validation Rules (FG-09)**: configurable per-project rules (max length, forbidden words, regex patterns) with severity levels and auto-fix suggestions.
- **TM Enhancements (FG-03)**: TMX import/export, TM entry management (view/delete/clear), ghost text suggestion property, configurable similarity threshold and scope.

## [0.16.1] - 2026-07-03

### Improved
- **Toolbar removed**: ModeSelectorBar and panel toggles moved into TitleBar.TrailingContent for a cleaner layout.
- **Inspector split**: Languages panel separated from Inspector; each is now its own right-side panel in the activity bar.
- **Inspector redesign**: Details and Suggestions tabs use Fluent bordered cards with contextual icons instead of plain text.
- **PanelHost actions slot**: panel-specific action buttons (add, refresh, settings) now render beside the ellipsis menu in the panel header.
- **ActivityBar context menu**: right-click to show/hide individual panels with checkmarks.
- **Duplicate headers removed**: ResourcesView, LanguagesView, IssuesPanel, and TranslationMemoryPanel no longer have redundant internal headers; PanelHost provides the unified header.

### Fixed
- **ManifestLoadStrategy fallback**: projects with empty `translationPackages` now fall through to format-based file scanning instead of returning nothing.
- **ProjectSettings.Save() backfill**: saving the manifest auto-populates `translationPackages` from `Languages` when empty, preventing the "no translations" bug after adding a language via Manage Languages.

## [0.15.0] - 2026-07-02

### UI Revamp
- Three-pane VS Code-style layout (sidebar, editor, inspector)
- Editor modes: Editor, Review, Audit with mode selector and auto-filter
- Zen mode overlay with J/K navigation
- Snipping Tool-style minimal toolbar with pill-grouped buttons
- Photos-style footer action bar (borderless buttons, contextual actions)
- Segmented menu bar (File, Edit, Tools, Find, View, Help)
- Toolbar hidden on start screen, Mica backdrop visible
- Default sidebar widths 200px (1:3:1 ratio)

### Component Extraction
- Split OptionsDialog into 8 page UserControls (Views/Settings/)
- Split NewProjectPrompt into FrameworkStep + LanguagesStep
- Extracted LanguageGroupCard + TranslationRow from LanguagesView (400→92 lines)
- New reusable components: DialogFooter, SettingsCard, PanelHeader, LanguageChip
- Design tokens standardized (DesignTokens.xaml)
- Accessibility pass on all dialogs (AutomationProperties, FocusManager, Mica)

### System Integration
- Project manifest renamed: `toucan.project` → `toucan.tproj` (.tproj extension)
- FileAssociationService: Install/Clear/IsInstalled API, OpenWithProgids
- File open dialog supports .tproj filter
- Startup args now handle file paths (resolves to parent directory)

### CLI
- Added `toucan translate` command (batch pre-translate with provider selection, dry-run, language targeting)
- Updated help with translate options and examples

### Bug Fixes (U1–U5)
- U1: OptionsViewModel BrowseSourceRoot/BrowseSourceEditor/ConfigureLanguageCodes now functional
- U2: IUnsavedChangesHandler wired: prompts save/discard/cancel on close
- U3: FilterUsedKeys/FilterUnusedKeys now actually filters based on source scan
- U4: ShowMachineTranslations toggle filters to unapproved+filled items
- U5: Shortcuts page shows info banner about read-only status

### Branding
- Logo color: purple → blue (#2196F3)
- Copyright: 2023–2026
- AssemblyInfo/csproj: description updated to "Professional translation resource editor"
- Homepage/docs URLs → https://toucan.rasyid.dev
- Splash screen: fixed 78-byte placeholder, replaced with real image
- Version bumped to 0.15.0
- LICENSE.txt: filled in placeholder with real name/years
- Branding doc (docs/branding.md) rewritten with current design decisions

### Documentation
- Full docs reorganization: deleted 12 stale files, merged content, renamed to lowercase-dash
- README rewritten with accurate feature list and roadmap
- UI revamp plan finalized (all phases complete except Phase 5 performance)
- UI polish plan completed
- Panel extension system plan documented (docs/archive/panel-extension-plan.md)

### Additional Fixes
- TitleBar icon: fixed crash by using `ui:ImageIcon` (correct `IconElement` type for WPF UI 4.x)
- Window Title property set: taskbar now shows "Toucan"
- Menu toggle states: checkable items show current state (tree/list, zen, panels, etc.)
- Menu disabled states: Edit/Tools/Find/Save/Close/Reveal/Properties disabled when no project loaded
- Start screen: recent projects now clickable with hover state and delete button
- Start screen: added Quick Tips section with keyboard shortcuts hints
- Start screen: "Open last project on startup" checkbox (persists to settings.json)
- Replaced all emoji with Fluent icons (🕒→History20, ⚡→Flash20, ✕→Dismiss16)
- ResourcesView: removed ui:Card wrapper for proper edge-to-edge content
- StatusBar: fixed vertical centering (32px height, VerticalAlignment=Center on grid)
- Footer buttons: custom PanelButton template with subtle CornerRadius=4 hover/pressed states

## [0.14.3] - 2026-07-01

### Added
- **Modular StatusBar architecture**: Status bar is now composed of independent panels (`IStatusBarPanel`) managed by a `StatusBarPanelRegistry`. Each panel can be shown/hidden, reordered, and clicked.
- **10 built-in panels**: VCS (branch + changes + sync), Translation Stats (progress + per-language breakdown), Mode (EDITOR/REVIEW/AUDIT badge), Project (name + dirty count), Status (ephemeral text), Language (primary + switcher), Encoding (UTF-8), Line Endings (LF/CRLF toggle), Notifications (badge), Loading (spinner).
- **Dynamic panel rendering**: StatusBarView uses `ItemsControl` with implicit `DataTemplate` per panel type. Left/Center/Right alignment groups rendered independently.
- **Panel click actions**: Each panel has a `ClickCommand`: VCS opens summary, Stats opens statistics dialog, Language opens switcher, Line Endings toggles LF↔CRLF, etc.
- **Panel registry API**: External services can add custom panels at runtime using `StatusBarPanelRegistry.Register()`, `.Unregister()`, `.SetVisibility()`, and `.Reorder()`.
- **Rich tooltips**: VCS shows branch + change summary, Stats shows per-language progress bars, all panels have contextual tooltips.

### Changed
- **StatusBarViewModel**: Collapsed from 4 partial files into a single file backed by panel instances. Backward-compatible: existing callers (`StatusBarService.UpdateStatus()`, `.UpdateDefaultLanguage()`, etc.) still work unchanged.
- **StatusBarView.xaml**: Replaced hardcoded 8-column Grid with 3-column layout (Left/Center/Right) using `ItemsControl` bound to registry collections.

## [0.14.2] - 2026-07-01

### Improved
- **Centralized FileEnumerator**: Extracted `Toucan.Core\Services\FileEnumerator.cs` with flags-based `EnumerateOptions`. All load strategies (JSON, CSV, YAML, PHP) now use a single file crawler with shared directory exclusion list. `SkipNestedLocaleDirs` flag auto-detects when root has language-code subdirs and skips nested `locales/`, `i18n/`, `translations/`, `lang/` directories to prevent duplicates.
- **UpdateSummaryInfo per-keystroke**: `TranslationDetailsView` now debounces the update event (300ms idle) instead of firing on every KeyUp.
- **JSON key order instability**: `JsonSaveStrategy` now sorts items by namespace before writing, producing stable key order across saves (reduces VCS noise).
- **Placeholder count validation**: `PlaceholderService.Validate` now uses count-aware comparison instead of set-based `Except`. Detects when a placeholder appears more times in source than target.

## [0.14.1] - 2026-07-01

### Fixed
- **Tree corruption on rename**: `RenameItem` used `string.Replace` which corrupted unrelated keys sharing a substring (e.g., renaming "app" mangled "application"). Now uses exact prefix + dot delimiter matching.
- **Tree corruption on delete**: `DeleteItem` used bare `StartsWith` which deleted sibling keys (e.g., deleting "app" also deleted "appSettings"). Now requires exact match or dot-separated child.
- **NsTreeItem lazy-load flattening**: The `Items` getter was flattening grandchildren into the current node via `AddRange(child.Items)`. Children now retain their subtree structure.
- **YAML round-trip data loss**: Save strategy now properly escapes `\n`/`\r`/`\t` in double-quoted values, quotes YAML reserved words (`true`, `false`, `yes`, `no`, `null`), and preserves keys that are both parents and leaf values. Load strategy now supports multi-line block scalars (`|` and `>`).
- **Undo history corruption**: After 200 edits, the undo stack cap logic reversed item order (newest ended up at bottom). Now iterates in reverse when repopulating.
- **Dirty tracking bypass**: `TranslationItemViewModel.SaveTranslation()` now calls `ITranslationManagementService.NotifyValueChanged()` so the project correctly shows unsaved state.
- **Silent data loss on close**: `Window_Closing` now prompts Save/Discard/Cancel when unsaved changes exist, instead of silently discarding edits.
- **Source code scan thread-safety**: Replaced `List<KeyUsage>` with `ConcurrentBag<KeyUsage>` in parallel scan. Fixed case-sensitive directory exclusion on Windows (now uses `StringComparer.OrdinalIgnoreCase`).
- **Provider mock fallback**: All providers (OpenAI, Google, DeepL, Microsoft) now report `Succeeded = false` with "No API key configured" instead of silently injecting fake `[provider/lang]` translations.
- **Provider language code truncation**: Removed `Split('-')[0]` that stripped regional variants. Full BCP-47 codes (e.g., `zh-CN`, `pt-BR`, `EN-US`) are now passed to translation APIs.
- **Google Translate HTML entities**: Response text is now decoded via `WebUtility.HtmlDecode()` to fix garbled apostrophes and ampersands.
- **Statusbar language selector empty**: `AvailableLanguages` collection is now populated from project languages after load, so the inline language switcher works.
- **Duplicate FileWatcherService**: MainWindow now uses the DI-registered singleton `IFileWatcherService` instead of creating its own instance. External-change detection is consistent with the lifecycle service.
- **CreateNewItem false duplicate**: Replaced `Namespace.Contains(newNamespace)` with exact `==` match. Creating "app" is no longer blocked by "wrapper.app.title".
- **Delete/F2/Escape in TextBox**: `HandleZenKeys` now guards these keys when a TextBox has focus, preventing accidental item deletion or rename while typing.
- **FileWatcherService race condition**: Replaced `bool _pending` with `Interlocked.CompareExchange` to prevent missed/double-fired change events from concurrent threads.
- **PreTranslateViewModel CTS leak**: Previous `CancellationTokenSource` is now disposed before creating a new one on each Start().
- **Provider settings lost on switch**: `RebuildFieldItems` now flushes field edits to the *previous* selection before clearing, so switching providers no longer discards unsaved config.
- **NewProjectViewModel deadlock**: Converted `NextStep()` from sync (`GetAwaiter().GetResult()`) to `async Task`, eliminating potential UI thread deadlock on the existing-project dialog.

## [0.14.0] - 2026-06-30

### Added
- **Provider Settings integration**: Providers (Google, DeepL, Microsoft, OpenAI, Custom Webhook) now have proper schema definitions with default values. API keys are stored encrypted via DPAPI. Pre-translation works out of the box once an API key is saved.
- **Project Properties dialog**: Standalone dialog (File → Project Properties, or toolbar button) with 5 pages: Identity, Translation, Editor, Features, Source Code. Separated from the global Options dialog.
- **Namespace hiding**: Right-click any namespace in the tree to hide it from the editor and statistics. Manage hidden namespaces in Project Properties → Editor. Persisted in `toucan.project`.
- **Session dirty tracking**: Modified keys show a caution-colored left indicator bar. Statusbar displays a dirty count badge. Cleared on save.
- **BreadcrumbBar**: Added WPF-UI BreadcrumbBar to the Resources panel showing the selected namespace path.
- **Fluent MessageBox**: All user-facing message dialogs now use `Wpf.Ui.Controls.MessageBox` instead of native Win32 MessageBox.
- **Default project folder**: New Project dialog defaults to `Documents/Toucan/{project-name}`, auto-updating as you type.
- **Existing project detection**: New Project wizard detects existing `toucan.project` and offers to open or overwrite.
- **Statusbar language selector**: Click the language code in the statusbar to switch the active language via popup menu.
- **Provider management tests**: 11 new tests covering provider settings (defaults, add/remove, save flush, schema fields).

### Changed
- **Pre-Translate dialog**: Redesigned with dual-panel layout (config left, preview right), dropdown provider selector, compact options, Fluent-styled table (no more Vista GridView).
- **Inspector panel**: Tabs now use custom Fluent-styled underline indicator (accent-colored bottom border on selected tab). Removed native TabControl chrome.
- **About page**: Redesigned to match Files App style: app card with Copy button, Help & support links, Open source section.
- **New Project dialog**: Framework tiles reduced (80×60), project name/folder moved to top, Step 2 made compact with inline add buttons.
- **Suggested Languages**: Redesigned with card-style items (Globe icon, Fluent Add button).
- **Mode selector**: Made more compact (26px height, 11px font, reduced padding).
- **Zen mode**: Card now has `MinWidth="500"`, `MaxWidth="900"`, proper card styling with rounded corners.
- **Focused Editor mode**: Now functional: shows single item with navigation bar (↑/↓/exit) when activated.
- **Pagination buttons**: Disabled state uses opacity instead of opaque background (dark mode fix).
- **Language Prompt dialog**: Width set to 400px (was stretching full screen).

### Fixed
- **Pretranslation mock output** (`[provider/lang]`): Root cause: `IProviderSettingsService` was not being passed to `PreTranslateViewModel`. Empty API keys were being encrypted/stored. Fixed both the DI wiring and the save/load logic to skip empty secrets.
- **Duplicate translations**: When root folder has both `en/` dirs and a nested `locales/en/` dir, the loader now skips the nested `locales/` to prevent duplicates.
- **"Showing N of M items"**: Removed redundant text from statusbar (pagination already shows this).
- **Provider settings button cropped**: Replaced narrow `Width="30"` button with proper `ui:Button` + SymbolIcon.
- **Project Languages showing only 1**: Now loads discovered languages from actual files, not just manifest.
