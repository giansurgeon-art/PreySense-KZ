# Porting upstream v3.3.0 to the fork

Working plan for bringing the useful parts of upstream `hammadzaigham/PreySense` v3.3.0 (local tag
`upstream-v3.3.0`) into this fork, adapted to the PHN16-73. Branch: `feature/upstream-3.3-port`.
Fork version **3.2.0** ships once phases 1–4 are done (3.1.9 was released before starting).

Legend: `[x]` done · `[~]` in progress · `[ ]` pending · `[-]` dropped

## Decisions

- Keep the Material Symbols Rounded icon font; map any upstream Lucide icon to a Material name.
- Keep the fork's themes and neutral grays; per-theme colors stay as they are. No Graphite.
- Adopt upstream's type scale (title / section / body / control / caption). A new, more modern UI font
  (Google Sans or similar) comes later.
- Fan curves: no backward compatibility needed for the old stage format (old configs are migrated on load,
  but nothing old is written back).
- Upstream's "one feature window at a time + taskbar button" lifecycle is not ported for now; try it later on
  an experiment branch.
- Upstream's absolute-RPM / Native EC / Firmware fan control is verified only on PHN16S-71 and is not
  ported. Real RPM control on the PHN16-73 is a separate research item (see Backlog).

## Phase 1 — Dashboard battery card

- [x] VM: percent text/value, icon glyph by charge (6 bars / full), bolt on AC, question mark when unknown
- [x] States: Charging / On battery / Discharging on AC / Plugged in (idle on AC, includes charge-limit pause)
- [x] Material icons `battery_android_frame_{1..6,full,bolt,question}` added to the font
- [x] XAML: header (icon, Battery, %, signed watts) + 4 px level bar + state caption, colored by state
- [x] `FontSizeCaption` and `TelemetryValueTextStyle` (tabular digits) tokens
- [x] Tests (glyph mapping, plugged-in state, cleared when hidden)
- [x] Checked on the laptop by the user

## Phase 2 — Window fluidity

- [x] No white first frame: `WM_ERASEBKGND` paints the theme color and the window background is never cleared to
      white (`WindowSystemShadow`); WindowChrome attaches after Loaded
- [x] `WindowTransition`: scale/translate enter with opacity held at 1, honors the Windows animation setting and
      minimized state, restore-from-minimized plays the entrance
- [x] `PrepareModal` on the modal dialogs (CustomModalDialog, Tuning/Lighting/Fan settings)
- [x] Clamp SizeToContent windows to the monitor work area (height cap + position)
- [x] Startup update check deferred by 5 s, cancelled on exit
- [x] `Motion.cs` added (durations/easing used by the transitions; the control animations come in phase 3)
- [-] Upstream's Motion segment-indicator test: depends on the render clock and flaked locally, dropped
- [x] Checked on the laptop by the user

## Phase 3 — Fluent controls and type scale

Approach: three-way merge of the shared styles/controls (fork HEAD, upstream 3.1.6 content base `b67a0eb`,
upstream v3.3.0), keeping the fork side on conflicts, then removing what depends on rejected features.

- [x] `Motion.cs` in use by the merged control templates (brush tweens, sliding selection, chevron rotation,
      press scale; skipped when animations are off/minimized)
- [x] Theme switch suspends brush transitions (`ThemeManager.Apply`)
- [x] `Controls.xaml` merged: buttons (primary/subtle danger/icon), scrollbar, ComboBox, slider, switch,
      TextBox/PasswordBox, ContextMenu/MenuItem, ToolTip, CheckBox, Expander, focus visuals
- [x] Dropped upstream-only styles: `SearchTextBoxStyle` (Games search), `GameFavoriteButtonStyle`
- [x] Lucide → Material: close (`close`), stepper chevrons (`keyboard_arrow_up/down`); `SettingIconButtonStyle` takes a glyph
- [x] Keyboard-only focus rings (`DashboardNavigationFocus`)
- [x] Type scale tokens: Title 14, Section 13, Body 13, Control 12, Caption 11.5; tabular digits on values
- [x] Spacing tokens `StandardActionHeight` / `CompactSelectionHeight`; fork window content/footer margins kept
- [x] Colors: fork's neutral palette kept; added `AccentMutedBrush` (per theme)
- [x] Shared rows merged: `SettingSwitchRow`, `SettingSliderRow`, `SettingActionRow`, `SettingDropdownRow`,
      `SettingValueRow`, `WindowTitleBar` (fork tray icon kept), `RectangularSwitch`, `LabeledTabSwitcher`, `ColorSwatchPicker`
- [x] New test: every feature window loads and applies its templates with the shared styles
- [x] Fixed flaky `ExpiredSnapshot_IsMarkedInvalidAfterStaleThreshold` (raced the master timer)
- [x] Selection made consistent: lighter fill + accent underline everywhere; dashboard mode tiles underline in
      each mode's color (no more outlines); sliding pill for CPU/GPU, 100%/80% and Auto/Max/Custom
- [x] Visual review pass with rendered windows (see "UI review" below): footer margins restored, flat sections
      restored (upstream's card padding misaligned content), group dividers restored, section titles 14 SemiBold
      vs labels 13 Regular, switches show On with an accent track, per-instance switch sizes removed, value
      boxes/units aligned with a fixed unit column, Settings dropdowns one width
- [x] Lighting device tabs (Zone Keyboard / Turbo Key / Cover Logo) on the sliding segmented selector
- [x] Motion skips animating state that arrives as a control appears (per-device Sync switch re-animated on
      every switch to Turbo Key)
- [x] Checked on the laptop by the user
- [-] Theme swatch previews: moved to "Next"

## UI review

Every feature window can be rendered to PNG (dark theme, mock hardware, animations off) for review:

```powershell
$env:PREYSENSE_ALL_WINDOWS_SMOKE_CHILD='1'; $env:PREYSENSE_RENDER_DIR='<folder>'
dotnet test PreySense.Tests\PreySense.Tests.csproj -c Release --filter "FullyQualifiedName~AllWindowsLoadTests"
```

Review the renders after any UI change before handing a build over. The dashboard (MainWindow) is not
rendered because its constructor creates the tray icon.

## Phase 4 — Fan curves

- [x] Model: independent CPU/GPU point lists (1–12 points, 40–100 °C → %), editable lead-in, non-decreasing
      requests; legacy stages migrate on load (same steady requests), saves write points and drop `Stages`
- [x] `FanCurveMath`: one evaluator for the runtime follower and the graph outline (parity test on every °C)
- [x] Follower rewritten on points: Stepped with hysteresis, Linear with the effective-temperature latch,
      decrease delay; diagnostics stage = point index
- [x] Editor: drag points (bounded by neighbours, no more pushing them), lead-in handle, double-click adds,
      Delete / Remove Point removes, arrows/Shift+arrows nudge, numeric rows edit the selected point
- [x] Polish: live temperature marker with the request it gives, °C/% bubble on hover/drag, fixed 10 °C axis,
      area under the curve, Copy to GPU/CPU Fan
- [x] Reset preset: kept at the factory ladder with 0 % (safe until the PHN16-73 WMI % behaviour is measured)
- [x] Tests rewritten for points (follower, editor bounds/add, storage round-trip, migration, defaults)
- [x] `docs/fan_control.md` and `preysense.schema.json` updated
- [x] Checked on the laptop by the user
- [x] Check WMI % behavior on the PHN16-73: a boost over the firmware's own speed for the current temperature (0 % keeps it, 100 % = max ~6320/6070 RPM in every mode); docs/ec-phn16-73.md

## Release

- [x] 3.2.0: version bump, notes, tag (phases 1-4)
- [x] 3.2.1: minimum RPM in the fan editor, PHN16-73 EC research and docs

## Next (after 3.2.1)

Remaining optional work, in the planned order:

1. [x] **Theme swatches** — the theme dropdown shows each theme's colors (`ThemeChoiceTemplate` exists; wire it to
   the fork's theme palettes).
2. [x] **Modern UI font** — PreySense Sans (Google Sans) for text, PreySense Mono (OpenMono Nerd) for numbers and
   metrics; embedded, subset and renamed (tools/fonts/build_fonts.py, Fonts/FONT-LICENSES.md).
3. [x] **Dashboard redesign** (ex phase 5) — navigation buttons and telemetry pills like upstream, rebuilt by hand
   with Material glyphs and `UiText`.
4. [-] **Experiment: single feature window** — tried (one window at a time, taskbar buttons, Esc closes); rejected,
   the owned/topmost feature windows stay.  — upstream's one-window-at-a-time + taskbar button lifecycle, on an
   experiment branch to try before deciding.

## Done research

- Real RPM control on the PHN16-73: researched (docs/ec-phn16-73.md). Cleyton Alves' predator-sense uses the same
  WMI % path; the EC has no RPM target table and WMI fan calls go through SMM. Closed-loop RPM targets were judged
  not worth it; the % is a boost over the firmware's own temperature-based speed, so the editor shows a guaranteed
  Minimum RPM.
