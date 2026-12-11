# Shared styles

`App.axaml` configures FluentAvalonia, registers converters, and loads the theme
(`Theme/`) and `AppStyles.axaml`. All shared visual definitions live in this folder,
in two layers, like a Mantine theme:

- **Theme/** holds values: scales, component tokens and palettes. Nothing else
  writes a raw radius, font size, icon size or color.
- **Components/** holds rules: one module per component family, written only in
  terms of theme keys (`{DynamicResource RadiusMd}`, `{DynamicResource FontSizeSm}`).

## Theme

| File | Owns |
| --- | --- |
| `Theme/Tokens.axaml` | Scales (radius, font, icon, spacing, control height, mono font), the minimum hit target, interaction opacities, theme-independent colors (scrims, shadow, brand, on-color text) and component tokens (`EditorFontSize`, `Settings*`) |
| `Theme/Palettes/Toucan.Light.axaml`, `Toucan.Dark.axaml` | Toucan's palette brushes, including the interaction fills (`HoverBackgroundBrush`, `PressedBackgroundBrush`, `SelectedBackgroundBrush`, `SelectedHoverBackgroundBrush`). `App.axaml` loads these at startup |
| `Theme/Palettes/One.*.axaml`, `Solarized.*.axaml` | The other palettes: the same brush keys, plus the `Fluent*` colors that retint FluentAvalonia |

### Palettes

A palette is a pair of files, `Palettes/<Name>.Light.axaml` and `<Name>.Dark.axaml`, listed in
`ColorSchemeService.Palettes`. The theme setting (Light, Dark, System) picks the variant; the
Palette setting picks the files. `ColorSchemeService` swaps them at run time, so the app recolors
without a restart.

Each file sets every brush in `Toucan.Light.axaml`. FluentAvalonia's controls (buttons, inputs,
menus, dialogs) take their colors from Fluent's own brushes, not from ours. So a palette also sets
up to seven `Color` resources that replace Fluent's neutral colors:

| Key | Replaces | Used for |
| --- | --- | --- |
| `FluentForeground` | `TextFillColorPrimary` (white or black) | Text, and the white or black overlays used for control fills |
| `FluentBackgroundBase` | `SolidBackgroundFillColorBase` | Window and dialog backgrounds |
| `FluentBackgroundSecondary` | `SolidBackgroundFillColorSecondary` | Recessed areas |
| `FluentBackgroundTertiary` | `SolidBackgroundFillColorTertiary` | Raised areas |
| `FluentBackgroundQuarternary` | `SolidBackgroundFillColorQuarternary` | Menus, flyouts, combo box drop-downs |
| `FluentControlSolid` | `ControlSolidFillColorDefault` | Slider thumbs and other solid controls |
| `FluentInputActive` | `ControlFillColorInputActive` | A focused text box |

Every Fluent brush with the same RGB as a replaced color gets the palette's color with its own
alpha, so a 6% white hover becomes a 6% tint of the palette's text color. Leave a key out to keep
Fluent's color. The Toucan palette sets none.

To add a palette:

1. Copy `One.Light.axaml` and `One.Dark.axaml` to `Palettes/<Name>.*.axaml` and change the colors.
2. Add it to `ColorSchemeService.Palettes`, with an accent preset of the same name in `Presets`.
   Fluent draws the dark-mode accent lighter than the color you give it, so use a mid-tone
   (around 50% lightness).
3. Run `PaletteTests` and `ThemeTokenTests`. They check the keys, that text has 4.5:1 contrast
   with the window and cards, and that secondary text has 3:1 contrast with cards. Then review
   `90-theme-gallery-<name>.png` from `ThemeGalleryTests` (see `docs/visual-review.md`).

Scales, smallest to largest:

| Scale | Keys |
| --- | --- |
| Radius | `RadiusXs` 4, `RadiusSm` 6, `RadiusMd` 8, `RadiusLg` 10, `RadiusXl` 12, `RadiusXxl` 16, `RadiusRound` (pills, circles) |
| Text | `FontSizeXxs` 10, `Xs` 11, `Sm` 12, `Md` 13, `Lg` 15, `Xl` 16, `H4` 18, `H3` 20, `H2` 22, `H1` 30 |
| Icons | `IconSizeXxs` 10, `Xs` 12, `Sm` 13, `Md` 14, `Lg` 16, `Xl` 18, `Xxl` 20, `DisplaySm` 28, `DisplayMd` 36, `DisplayLg` 48 |
| Spacing | `SpaceXxs` 2, `Xs` 4, `Sm` 6, `Md` 8, `Lg` 12, `Xl` 16, `Xxl` 24 |
| Control height | `ControlHeightXs` 24, `Sm` 28, `Md` 32, `Lg` 40 |
| Hit target | `HitTargetMinSize` 24 (alias of `ControlHeightXs`; WCAG 2.5.8) |
| Interaction | `DisabledOpacity` 0.4, `LinkHoverOpacity` 0.75, `LinkPressedOpacity` 0.55 |

Component tokens alias a scale step (`<StaticResource x:Key="SettingsCardRadius" ResourceKey="RadiusMd"/>`)
so a component can be retuned without touching the scale. Keep existing keys: services,
plugins and views use them. The application keeps its own Light and Dark theme
dictionaries because `ColorSchemeService` reads defaults from them and writes user
overrides there; `ThemeService` overrides `EditorFontSize` at application scope.
Overriding any token in `Application.Resources` restyles every component that uses it.

## Component modules

`AppStyles.axaml` is the ordered entry point. Avalonia lets the later of two matching
rules win, so moving a rule between modules can change precedence.

| Module | Owns |
| --- | --- |
| `Typography.axaml` | Text roles and monospace text |
| `Buttons.axaml` | Shared icon, link, option, and row buttons |
| `Shell.axaml` | Activity navigation, window chrome, surfaces, badges, status bar, plain lists |
| `Editor.axaml` | Translation cards, fields, selection, pagination, filter bar |
| `Dialogs.axaml` | Dialog footers and form labels |
| `Settings.axaml` | Settings groups, rows, lists, tables, navigation, color controls, row actions |
| `Inputs.axaml` | Tabs, input defaults, status dots, disclosure toggles |
| `ProjectTiles.axaml` | Framework and statistics tiles |
| `Panels.axaml` | Inspector rows, panel density, provider rows, compact settings groups |
| `Toolbars.axaml` | Toolbar controls and bulk actions |
| `Overlays.axaml` | Command palette, title-bar command entry, save state |
| `States.axaml` | Hover, pressed, hovered-while-selected and disabled for every custom-styled class above. After them, so it wins over their resting rules |
| `Screens.axaml` | Rules for one view, scoped to it (`views|StartScreen …`). Loaded last |

## Rules

1. Write theme values as tokens. Add a scale step to `Tokens.axaml` before using a new
   size; never write a raw radius, font size or color in a module or view. Layout
   values (margins, padding, widths) may stay local until they have a reusable role.
2. Put a rule in the module that owns the component. Put rules for a single view in
   `Screens.axaml`, scoped to that view, not in the view's own `<Styles>`.
3. Keep structural moves separate from changes to colors, density, or behavior.
4. Give every new interactive class its states in `States.axaml` (hover, pressed, and
   hover while selected or active), using the interaction fills; never rely on Fluent's
   own hover, which is a near-white wash in light mode and replaces accent fills. Keep
   anything clickable at least `HitTargetMinSize` in both directions, and add the class
   to `Views/Dev/ComponentGallery.Specimens` so the checks below cover it.
5. Run the tests. `ThemeTokenTests` fails on a raw theme value, on a key missing from
   either palette, and on a module missing from `AppStyles.axaml`. Each module also
   loads on its own. `ComponentStateTests` fails when a specimen looks the same hovered,
   pressed, focused or disabled as in the state before it, or is smaller than the
   minimum target; `HitTargetTests` checks the targets on the real editor, side panels
   and Settings pages.
6. Review visually. The [component gallery](../../docs/component-gallery.md) shows every
   specimen in each state, in light, dark and any accent, with hit-target outlines: run
   `Toucan --gallery`, or turn on Settings › Integration › Developer tools and run
   "Component Gallery" from the command palette. `ThemeGalleryTests`, `ComponentStateTests` and `UiScreenshotTests` write PNGs
   when `TOUCAN_TEST_SCREENSHOTS` is set (see `docs/visual-review.md`). Check menus and
   flyouts in the running app; headless captures omit popups.
