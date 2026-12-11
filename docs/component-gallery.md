---
title: "Component gallery: every control in every state"
status: active
updated: 2026-12-10
summary: "The developer gallery window: how to open it, what the state matrix and hit-target overlay show, the tests behind them, and how to add a component."
---
# Component gallery: every control in every state

The component gallery is a developer window that shows every shared component class from `Toucan.Avalonia/Styles/Components` at rest, hovered, pressed, focused and disabled, in light or dark, in any palette and with any accent preset. An overlay outlines every clickable control and marks the ones smaller than the minimum hit target. Use it to review a style change in one place before you check the screens it affects.

The same content is rendered headlessly by the tests, so what you see in the window is also what the tests check. To review whole screens instead, use [visual review](visual-review.md).

## Open it

- **On its own:** run `Toucan --gallery`. Only the gallery opens, in your saved theme and color scheme, and closing it quits.
- **Next to the app:** turn on **Settings › Integration › Developer tools**, then run **Component Gallery** from the command palette (`Ctrl/Cmd+Shift+P`). The command is hidden from the palette and menus while Developer tools is off.
- **From Settings:** **Settings › Integration › Developer › Component gallery › Open** works whether or not Developer tools is on.

From a build of the repository, the binary is at `build/Toucan.Avalonia/Debug/net10.0/Toucan`. Only one gallery is open at a time; opening it again brings the open one to the front.

## What it shows

The toolbar at the top switches what the samples are drawn with:

| Control | Effect |
| --- | --- |
| **Light / Dark / System** | The theme variant. It applies to the whole app while the gallery is open and goes back to your setting when it closes. |
| **Palette** | Toucan, One or Solarized, with its own accent. Your own palette comes back when the gallery closes. |
| **Accent** | One of the color scheme presets. Selection tints follow the accent, so this checks them too. Your own scheme comes back when the gallery closes. |
| **Hit targets** | The overlay described in [Hit targets](#hit-targets). |

Two tabs hold the samples:

- **States** is a matrix: one row per component class, one column per state (Rest, Hover, Pressed, Focus, Disabled). Every cell is its own copy of the control with that state forced on it, and the cells take no input, so moving the pointer over them changes nothing. Forced states are set the way input would set them: `:pointerover` and `:pressed` pseudo-classes, the control's own keyboard focus ring (from the adorner layer, as with Tab), and `IsEnabled = false`.
- **Live samples** shows the same components as real, interactive controls, so you can hover, click and Tab through them. It also has the static pieces: text roles, cards and surfaces, badges and status dots, a progress meter, a toolbar, a settings group and a dialog footer.

Rules scoped to one view, such as the start screen tiles in `Screens.axaml`, need that view around them and are not in the gallery; check them with the screenshot run. Menus, tooltips and other popups are not in the gallery either.

## Hit targets

Anything clickable should be at least 24×24 device-independent pixels, the minimum in [WCAG 2.2 success criterion 2.5.8](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html). The size is the `HitTargetMinSize` token, and `Views/Dev/HitTargets.cs` holds the check that the overlay and the tests share.

With **Hit targets** on, every button, toggle, text box, combo box, switch, list item and tab is outlined:

| Outline | Meaning |
| --- | --- |
| Green | Meets the minimum in both directions. |
| Red, with its size below | Smaller than the minimum. |
| Dashed grey | Exempt: an inline text link, or a number box's stacked spin buttons, whose job the full-size text field also does (typing or the arrow keys). |

Scroll bars and a switch's knob are part of their control and are not outlined separately. A small glyph is fine; make the control around it reach the minimum, as `Button.small` and the tree expander chevrons do.

## The tests behind it

| Test | Fails when |
| --- | --- |
| `ComponentStateTests` | A component looks the same hovered as at rest, pressed as hovered, focused as at rest, or disabled as at rest, in light or dark; or a component is smaller than the minimum target. With `TOUCAN_TEST_SCREENSHOTS` set it writes the matrix as `91-component-states.png`. |
| `HitTargetTests` | A clickable control on the real editor (with each side panel open) or on any Settings page is smaller than the minimum. The failure lists each control, its size and the view it is in. |
| `ThemeGalleryTests` | The live samples fail to render in any palette, light or dark. Writes `90-theme-gallery.png` (Toucan) and `90-theme-gallery-one.png` and `90-theme-gallery-solarized.png`. |
| `PaletteTests` | A palette doesn't recolor the app or FluentAvalonia's controls, a switch doesn't repaint open windows, color edits leak between palettes, or text falls below 4.5:1 contrast. |
| `DeveloperToolsTests` | The palette command shows while Developer tools is off, or the gallery stops switching themes, outlining targets or restoring the theme when it closes. |
| `ThemeTokenTests` | A style uses a raw theme value or a key missing from either palette, or a module is missing from `AppStyles.axaml` (including `States.axaml`). |

`ComponentStateTests` counts a state as visible when at least 12 pixels of its cell change by more than 4 in a color channel. Text inputs are not checked for a pressed state, since they take focus instead. Deliberate exceptions are listed in the test's `Intended` table, each with its reason:

| Component | State | Why |
| --- | --- | --- |
| `Button.saveState` | Disabled | Saved: there is nothing to click, so it keeps looking normal rather than disabled. |
| `Button.segment.active` | Hover | The selected segment already reads as raised; pressing it still shows. |

Run them on their own with the test binary, for example:

```bash
dotnet build/Toucan.Avalonia.Tests/Debug/net10.0/Toucan.Avalonia.Tests.dll -class Toucan.Avalonia.Tests.ComponentStateTests -class Toucan.Avalonia.Tests.HitTargetTests
```

## Add a component

1. Style it in the module that owns it (see `Toucan.Avalonia/Styles/README.md`), with tokens rather than raw values.
2. Give it its interaction states in `Styles/Components/States.axaml`: hover, pressed, and hover while selected or active. Use the interaction fills (`HoverBackgroundBrush`, `PressedBackgroundBrush`, `SelectedHoverBackgroundBrush`) or the Fluent accent steps for accent-filled controls. Don't rely on Fluent's own hover: in light mode it is a near-white wash that barely shows, and it replaces accent and swatch fills. If custom colors would hide that it is disabled, add it to the `DisabledOpacity` rule.
3. Keep it at least `HitTargetMinSize` in both directions.
4. Add a specimen to `Specimens` in `Toucan.Avalonia/Views/Dev/ComponentGallery.cs`: its group, its selector as the name, and a factory that builds it. For a control that only styles inside a container, such as a list item, build the container and pass a `Target` that picks the item.
5. Run the tests above and look at it in the gallery in both themes.

A component that is meant not to change in some state goes in the `Intended` table with its reason, not in a looser threshold.

## Code

| File | What it is |
| --- | --- |
| `Toucan.Avalonia/Views/Dev/ComponentGallery.cs` | The specimens, how each state is forced, the state matrix and the live samples. |
| `Toucan.Avalonia/Views/Dev/ComponentGalleryWindow.cs` | The window, its toolbar and restoring the theme on close. |
| `Toucan.Avalonia/Views/Dev/HitTargets.cs` | Which controls are targets, the minimum and the exemptions. |
| `Toucan.Avalonia/Views/Dev/HitTargetOverlay.cs` | Draws the outlines. |
| `Toucan.Avalonia/Services/DeveloperTools.cs` | Opens one gallery at a time and restores the color scheme. |
| `Toucan.Avalonia/Styles/Components/States.axaml` | The interaction states for every custom-styled component. |
