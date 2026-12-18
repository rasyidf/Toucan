<div align="center">
  <img width="80" height="80" src="docs/assets/logo.png" alt="Toucan icon" />
  <h1>Toucan</h1>
  <p><strong>Open-source localization toolkit for developers, translators, and AI coding agents.</strong></p>
  <p>Windows · macOS · Linux · MIT License</p>
  <p><a href="https://github.com/rasyidf/Toucan/releases">Download</a> · <a href="https://toucan.rasyid.dev">Website</a> · <a href="docs/INDEX.md">Documentation</a></p>
</div>

Toucan brings software localization into one workspace. Edit and review translations visually, work directly with your application's existing resource files, and automate localization from the command line. No mandatory cloud service or proprietary translation format.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/screenshots/editor-dark.png" />
  <img src="docs/assets/screenshots/editor-light.png" alt="Toucan desktop translation workspace" />
</picture>

## Get started

1. Choose a package for your operating system from [GitHub Releases](https://github.com/rasyidf/Toucan/releases).
2. Drop a translation folder into Toucan or choose **File → Open Folder**. Alternatively, create a project from a framework template or import a BabelEdit project.
3. Edit translations, inspect validation findings, and save changes to your resource files.

See the [installation guide](docs/install.md) for package verification and platform-specific installation instructions, including unsigned or non-notarized builds. Check the [known limitations](docs/known-limitations.md) before relying on preview features or large projects.

## A workspace for translators

- **Translate with context:** view source and target strings side by side, with comments, character counts, terminology matches, and placeholder warnings.
- **Work your way:** navigate by namespace or file, filter by language or translation status, and use standard, focused, or Zen editing modes.
- **Review and approve:** edit directly or use the Pipelined Edit, Review, and Audit workflow. Changes to approved source or target text can invalidate approvals and return items for review.
- **Reuse translations:** fuzzy translation memory, TMX exchange, project glossaries, and local spell checking with Hunspell.
- **Compare and merge:** compare a project against a read-only reference folder, selectively take translations, and review bulk changes before applying them.
- **Manage at scale:** regular-expression search and replace, bulk editing, grouped undo, and Excel interchange with comments and review state.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/screenshots/mode-review-dark.png" />
  <img src="docs/assets/screenshots/mode-review-light.png" alt="Toucan translation review workspace" />
</picture>

[Translator guide](docs/translator-guide.md) · [User guide](docs/user-guide.md)

## Built for software projects

Toucan understands the structure of localization resources, not just their text.

- Framework-aware discovery and language, namespace, and resource mapping.
- Source-code scanning for supported frameworks, with key usage navigation and unused-key classification where scanning is conclusive.
- Configurable validation for missing or empty strings, duplicate keys, placeholder mismatches, untranslated values, whitespace, ICU message syntax, and glossary terminology.
- Document-aware editing for supported formats, preserving unmodified content and file conventions where possible.
- External file change detection, recoverable multi-file saves, and recovery drafts for interrupted editing sessions.
- BabelEdit project import and spreadsheet-based translation exchange.

### Supported resource formats

| Resource formats | Examples |
|---|---|
| JSON | Flat JSON, nested JSON, i18next |
| Mobile and native | Flutter ARB, Android XML, iOS .strings, .NET RESX, Java .properties |
| Text and configuration | Gettext PO, YAML, TOML, Laravel PHP |
| Interchange | XLIFF, CSV, Excel, TMX |
| Specialized | INI export, read-only generated FormatJS catalogs |

Toucan includes framework profiles for i18next, Vue i18n, React/FormatJS, Transloco, Flutter, Rails, Android, iOS, .NET, Java ResourceBundle, and Gettext.

Format support is not identical across resources. Supported JSON, i18next, Flutter ARB, and Java properties projects can edit entries in place. Other formats can rewrite entire files, and some constructs are unsupported. See the [format support matrix](docs/formats.md) and [compatibility guide](docs/compatibility.md).

## CLI for developers, CI, and coding agents

The CLI shares the desktop application's localization engine, format registry, providers, and validation pipeline. Scripts and coding agents can inspect multilingual values, make targeted changes, scan for usages, and validate resources without launching the desktop app.

From a source checkout:

```bash
# Validate translations and report progress
dotnet run --project Toucan.CLI -- check ./locales
dotnet run --project Toucan.CLI -- stats ./locales

# Inspect and update a translation
dotnet run --project Toucan.CLI -- list-keys ./locales
dotnet run --project Toucan.CLI -- get ./locales common.save
dotnet run --project Toucan.CLI -- set ./locales common.save id Simpan

# Discover source-code usages and available formats
dotnet run --project Toucan.CLI -- scan ./locales
dotnet run --project Toucan.CLI -- list-formats
```

Use `check` as a CI quality gate: it returns exit code 1 on validation errors. The `get` command returns multilingual values in JSON, and `scan` reports source analysis in JSON, including incomplete scans. The CLI also supports translation, export, plugin management, and content-source operations.

## Optional AI and machine translation

Bring your own provider and credentials. AI is off by default and can be enabled per feature.

| Capability | What it does |
|---|---|
| Translate | Suggest translations using context, language, and terminology |
| Analyze | Flag potential meaning, tone, and terminology issues |
| Clarity | Identify ambiguous source strings and suggest clearer wording |
| Pre-translate | Preview proposed translations before applying them |

Machine translation providers include Google, DeepL, Microsoft, and custom webhooks. AI backends include Anthropic Claude, OpenAI-compatible endpoints (including local servers such as Ollama and LM Studio), and Gemini.

Prompts are editable globally or per project. Credentials are stored separately from project files, and text is sent to the provider you select. These integrations are in preview; consult the [AI integration guide](docs/ai-integration.md) and [provider settings](docs/provider-settings.md).

## Connect and extend

Use local folders or a service implementing the [Toucan source protocol](docs/source-protocol.md). Review synchronization plans and conflicts before applying changes. A Crowdin connector is available in preview.

The plugin SDK supports custom resource formats, framework profiles, translation providers, validation rules, source adapters, commands, and desktop contributions such as panels, dialogs, settings, and editor actions.

Plugins use explicit trust controls and run in process with your permissions. The SDK includes a host-free testing harness.

[Plugin SDK](docs/plugins.md) · [Source adapter guide](docs/source-adapter-guide.md) · [Samples](samples)

## Architecture

Built with .NET 10 and Avalonia. The desktop and CLI use a common localization engine and modular integrations.

| Project | Responsibility |
|---|---|
| `Toucan.Avalonia` | Cross-platform desktop workspace |
| `Toucan.CLI` | Headless localization and automation |
| `Toucan.Core` | Workspace, validation, project lifecycle, AI policy, and plugin hosting |
| `Toucan.Core.Common` | Shared resource and file utilities |
| `Toucan.Modules.*` | Formats, frameworks, providers, sources, validation, and compatibility |
| `Toucan.Plugins.Abstractions` | Plugin contracts and workspace APIs |
| `Toucan.Plugins.Avalonia` | Desktop extension contracts |
| `Toucan.Plugins.Testing` | Plugin testing harness |

[Architecture](docs/ARCHITECTURE.md) · [Implemented features](docs/completed-features.md)

## Build and contribute

Install the .NET SDK specified in [global.json](global.json).

```bash
git clone https://github.com/rasyidf/Toucan.git
cd Toucan
dotnet restore Toucan.slnx
dotnet build Toucan.slnx --no-restore
dotnet run --project Toucan.Avalonia
```

Run the regression suites with `dotnet test Toucan.slnx`. See [Contributing](CONTRIBUTING.md), the [component gallery](docs/component-gallery.md), and [packaging](packaging/README.md) for development guidance.

## Documentation and feedback

- [Documentation index](docs/INDEX.md)
- [Known limitations](docs/known-limitations.md) and [known issues](docs/known-bugs.md)
- [Changelog](CHANGELOG.md) and [roadmap](docs/todos/future-roadmap.md)

Use **Help → Send Feedback** to preview diagnostics and open a report, or [file an issue on GitHub](https://github.com/rasyidf/Toucan/issues/new/choose). Include your version, operating system, resource format, and reproduction steps. See [Security](SECURITY.md) for private vulnerability reports.

## Project history

Toucan began in 2018 as PO Edit, a closed-source translation editor. It was released as open source in 2023 under the name OPEditor and has since grown into a cross-platform localization toolkit.

## License

[MIT](LICENSE.txt), copyright 2023–2026 Muhammad Fahmi Rasyid ([rasyid.dev](https://rasyid.dev)).
