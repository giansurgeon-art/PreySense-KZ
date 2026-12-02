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
- [ ] Checked on the laptop by the user (open/close windows in Dark, Light and Glass; dialogs; restore from tray)

## Phase 3 — Fluent controls and type scale

- [ ] `Motion.cs` (brush tweens, sliding selection, chevron rotation; skipped when animations are off/minimized)
- [ ] Theme switch suspends brush transitions
- [ ] Controls ported style by style: Button/Primary/Icon → ScrollBar → ComboBox → Slider → Switch →
      TextBox/PasswordBox/Search → ContextMenu/ToolTip/CheckBox/Expander
- [ ] Upstream's 3 Lucide icons in `Controls.xaml` → Material glyphs
- [ ] Type scale tokens (Title 14, Section 13, Body 13, Control 12, Caption 11.5) checked in all 6 languages
- [ ] Spacing tokens (`StandardActionHeight`, `CompactSelectionHeight`, …)
- [ ] Shared rows polish: `SettingSwitchRow`, `SettingSliderRow`, `SettingActionRow`, `SettingDropdownRow`, `WindowTitleBar`
- [ ] Smoke test captures of every window

## Phase 4 — Fan curves

- [ ] Model: independent CPU/GPU point lists (1–12 points, °C → %), editable lead-in; migrate old stages on load
- [ ] Shared static evaluator used by both the runtime and the graph (parity test)
- [ ] Editor: double-click adds a point, Del / button removes it, drag + numeric editing kept
- [ ] Polish: live temperature marker, °C/% tooltip while dragging, non-overlapping axis labels,
      copy CPU curve to GPU, sensible Reset preset instead of all 0 %
- [ ] Rewrite tests that depend on `FanStage[]`
- [ ] Check WMI % behavior on the PHN16-73 (what 0 % and low values really do) before choosing defaults

## Phase 5 — Dashboard redesign (optional)

- [ ] Navigation buttons and telemetry pills, rebuilt by hand with Material glyphs and `UiText`

## Release

- [ ] 3.2.0: version bump, notes, tag, workflow green

## Backlog

- Real RPM control on the PHN16-73: check whether the project by Cleyton Alves has working EC fan code for this
  model, and compare with upstream's verified PHN16S-71 EC tables.
- Modern UI font (Google Sans or similar).
- Experiment: upstream's single-feature-window lifecycle.
