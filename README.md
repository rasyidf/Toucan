<div align="center">
  <img width="64" height="64" src="docs/assets/logo.png" alt="Toucan icon"/>
  <h1>Toucan</h1>
  <p>A desktop translation editor for software localization on Windows, macOS, and Linux.</p>
  <p><a href="https://github.com/rasyidf/Toucan/releases/tag/v1.0.0-rc.1">Download 1.0 RC 1</a> · <a href="docs/translator-guide.md">Translator guide</a> · <a href="docs/user-guide.md">User guide</a> · <a href="https://toucan.rasyid.dev">Website</a></p>
</div>

Toucan brings source strings, translations, comments, and quality checks into one workspace. Translators can edit and review a project in the desktop app. Developers can work directly with their resource files, validate them from the command line, and extend Toucan with plugins.

![Toucan RC 1 showing translation cards and inline placeholder validation](https://github.com/rasyidf/Toucan/releases/download/v1.0.0-rc.1/rc1-editor.png)

## Get started

1. Download [Toucan 1.0 RC 1](https://github.com/rasyidf/Toucan/releases/tag/v1.0.0-rc.1) for Windows x64 (portable ZIP), Linux x64 (tarball), or macOS (Apple Silicon or Intel DMG).
2. Drop a folder of translations into Toucan or choose **File → Open Folder**. You can also start from a framework template or import a BabelEdit project.
3. Edit a translation, check its warnings, and save. When you need approvals, switch to **Pipelined** under **View → Workflow** to use the Edit, Review, and Audit stages.

RC 1 is a prerelease. The macOS DMGs are ad-hoc signed and have no Apple notarization. See the [installation guide](docs/install.md) and [known limitations](docs/known-limitations.md).

## For translators

- **Translate with context.** See source and target strings together with comments, character counts, placeholder checks, and an inspector. Use the project glossary and reuse earlier translations with fuzzy translation memory and TMX import and export.
- **Choose your workflow.** Direct Editing is the default for new users. The Pipelined workflow adds approvals, a Review queue, and a read-only Audit view. Edits to approved text can send it back for review.
- **Compare two folders.** Open a reference copy with **Project → Compare with Folder…**. Inspect changed and missing strings side by side, take a single translation, or review a batch before applying it. Toucan opens the reference folder read-only.
- **Review bulk changes before applying them.** Preview search and replace or pre-translation, and undo grouped edits in one step. Machine translation and AI are optional. AI features are in preview and use your configured service. [Provider settings](docs/provider-settings.md) · [AI integration](docs/ai-integration.md)

![Compare with Folder showing translation differences and the Take and Take all controls](https://github.com/rasyidf/Toucan/releases/download/v1.0.0-rc.1/rc1-compare-with-folder.png)

| Shortcut | Action |
|---|---|
| Ctrl/Cmd+S | Save |
| Ctrl/Cmd+Enter | Approve and move to the next target in the review workflow |
| Ctrl/Cmd+Alt+→ | Find the next pending target |
| Ctrl/Cmd+Shift+P | Open the command palette |

## For developers

**Work with your existing resource files.** Toucan supports JSON, YAML, Gettext PO, RESX, Android XML, iOS `.strings`, XLIFF, Flutter ARB, CSV, TOML, Java `.properties`, and Laravel PHP. It recognizes framework layouts such as i18next, Flutter, Rails, Android, iOS, and .NET. Supported JSON, i18next, Flutter ARB, and Java properties projects can save edits in place. Other formats may rewrite the file, with format-specific handling of comments and layout. **Project Properties** shows how the open project saves. [Format support matrix](docs/formats.md) · [Compatibility](docs/compatibility.md)

**Validate files from the command line.** Run checks in CI, inspect progress, or use the CLI for translation and export. From a source checkout:

```bash
dotnet run --project Toucan.CLI -- check ./locales
dotnet run --project Toucan.CLI -- stats ./locales
dotnet run --project Toucan.CLI -- list-formats
```

**Connect or extend Toucan.** Use local folders or a service implementing the Toucan source protocol, and review sync plans and conflicts before applying changes. Crowdin is available as a preview connector. Plugins can add resource formats, framework profiles, translation providers, validation rules, source adapters, and desktop contributions. [Source adapter guide](docs/source-adapter-guide.md) · [Source protocol](docs/source-protocol.md) · [Plugin SDK](docs/plugins.md) · [Samples](samples)

### Build and contribute

Install the **.NET 10 SDK** specified by [global.json](global.json), then run:

```bash
git clone https://github.com/rasyidf/Toucan.git
cd Toucan
dotnet restore Toucan.slnx
dotnet build Toucan.slnx --no-restore
dotnet run --project Toucan.Avalonia
```

Run the regression suites with `dotnet test Toucan.slnx`. For desktop UI work, the [component gallery](docs/component-gallery.md) shows shared controls across themes, palettes, and interaction states. [Architecture](docs/ARCHITECTURE.md) · [Contributing](CONTRIBUTING.md) · [Packaging](packaging/README.md)

## Documentation and feedback

- [User guide](docs/user-guide.md) and [translator guide](docs/translator-guide.md)
- [Known limitations](docs/known-limitations.md), [known issues](docs/known-bugs.md), and [changelog](CHANGELOG.md)
- [Documentation index](docs/INDEX.md) and [roadmap](docs/todos/future-roadmap.md)

Use **Help → Send Feedback** to preview diagnostics and open a pre-filled report, or [file an issue on GitHub](https://github.com/rasyidf/Toucan/issues/new/choose). Include your Toucan version, operating system, resource format, and reproduction steps. See [Security](SECURITY.md) for private vulnerability reports.

## Project history

Toucan began in 2018 as PO Edit, a closed-source translation editor. It was released as open source in 2023 under the name OPEditor.

## License

[MIT](LICENSE.txt), copyright 2023–2026 Muhammad Fahmi Rasyid ([rasyid.dev](https://rasyid.dev)).
