---
title: "Pre-translation: preview and progress"
status: active
updated: 2026-12-12
summary: "How Pre-translate runs a preview first, shows progress, can be cancelled, and changes nothing until Apply translations; includes a provider privacy note."
---
# Pre-translation: preview and progress

Pre-translate fills translations from a machine-translation or AI provider. It always runs as a preview first: nothing in the project changes until you apply the results.

## In the app

1. Open **Pre-translate…** from the editor's bulk menu. **Fill empty values in view** is the shortcut for the rows the current filter shows.
2. Choose the provider (the gear opens provider settings and API keys) and the target languages (**Toggle all** selects or clears them), then **Run preview**.
3. A progress bar shows completed / total while the provider works. **Cancel** stops the run.
4. The results list shows key, language, source and proposed translation. Failed rows show the provider's error instead.
5. **Apply translations** writes the successful results into the open project. Rows you cannot edit are skipped, and existing values stay unless **Overwrite existing values** is on. Applied values are marked as suggestions and lose their approval, so they show up for review. Saving the project is a separate step, and undo works as for any other edit.

Pre-translation also uses the project glossary: preferred terms and forbidden terms go to the provider as options (see [terminology and validation](specs/v0.25-terminology-validation.md)).

## For provider authors

- A provider receives `PretranslationOptions` with `PreviewOnly = true` during the preview run. It returns proposed translations and must not write project files.
- Progress goes through `IProgress<PretranslationProgress>`, so the dialog can show completed / total.
- Every call gets a `CancellationToken`; stop work promptly when it is cancelled.

See [plugins](plugins.md) for how a provider is registered.

## Privacy

The preview sends your source strings to the selected provider to get translations. Check the provider's privacy policy before you pre-translate sensitive text. Provider settings and credentials are described in [provider settings](provider-settings.md).
