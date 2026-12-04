# Custom fans

The Fans button opens the fan editor. Eco, Quiet, Balanced, Performance and Turbo each save Auto, Max or Custom independently. Auto selects firmware policy; Max selects Acer's hardware Max mode. Custom evaluates a software temperature curve and sends percentage cooling requests through Acer WMI. New profiles default to Auto. Switching to Auto or Max preserves saved Custom points.

Percentages are requests, not raw PWM, a percentage of measured maximum RPM, or an absolute RPM target. Firmware determines the result. On the verified PHN16S-71 ZBJ-KQ EC 1.08 image, Custom adds a percentage of the remaining RPM headroom above the current factory stage target. A 0% request therefore does not promise stopped fans. This decoded behavior is specific to that image; other models and firmware require verification. Firmware can retain its own thermal policy in Custom.

The profile dropdown only selects a profile to edit and never changes the hardware mode. Reset saves zero boost defaults while preserving Auto/Max/Custom selection; Save persists drafts. Both refresh fan commands only for an already active profile. Inactive profiles only update configuration. The editor has no Apply button. Custom waits three seconds for a mode change to settle, then uses the shared one-second temperature producer. The editor displays the last successfully sent request separately from measured RPM, with no software-stage/status label. These are not EC ownership or enforcement readbacks. Opening the editor requests shared temperature/RPM telemetry while visible; it does not start a second hardware polling loop.

## Software curve behavior

The CPU and GPU fans each have their own curve: 1 to 12 points (°C → requested %) plus a lead-in request that applies below the first point. Point temperatures are unique whole degrees between 40 and 100 °C, and the request never decreases as the temperature rises. Each fan follows its own sensor; an unavailable GPU sensor falls back to the CPU temperature.

Stepped holds each point's request until the next point; Linear ramps between consecutive points. Below the first point the lead-in holds, and past the last point the request plateaus. Increases apply on the next temperature sample. A decrease waits until the temperature has fallen by the configured hysteresis (0-10 °C, default 3; Linear uses an effective temperature that only drops by the hysteresis), and then, if a decrease delay is set (0-30 s), until the lower request has persisted that long. Each fan write is a firmware SMI that pauses every core for about 15 ms, so writes are batched: a rise of 10 points or more, or a request of 100 %, is sent at once; anything else waits until 60 s have passed since the last write and is then sent if it is 10 points or more, reaches 0 %, or has been pending for 60 s. Both fans go out in the same call. On the PHN16-73 with BIOS V1.28, once both fans run in Custom, request changes are written to the EC without a firmware call (docs/ec-phn16-73.md), so every change is sent at once and this batching is skipped. These software transitions do not reproduce factory fall thresholds or firmware filtering. No EC table is uploaded.

`FanCurveMath` is the one definition of a curve's request: the runtime follower and the editor graph both use it, so the graph draws exactly what the fan is asked for (a test checks every degree).

## Editor

Drag a point to change its temperature and request; it stays between its neighbours and never moves them. The square on the left edge is the lead-in: drag it up or down. Double-click empty space to add a point (a taken temperature moves to the nearest free one), select a point and press Delete or Remove Point to remove it (one point always remains). Arrow keys move the selection, Up/Down change the request, Shift+Left/Right change the temperature. The selected point's values are also editable in the rows below the graph. Copy to GPU/CPU Fan copies the visible curve to the other fan. A dashed marker shows the fan's current temperature and the request the curve gives there; a bubble shows °C and % while dragging or hovering. The temperature axis is a fixed 10 °C grid.

New and reset Custom curves use the mode's factory temperature ladder with 0% at every point, so Custom starts where the firmware's own curve is and every raise is an opt-in boost. RPM is read-only. The request is a boost over the speed the firmware already wants for the current temperature and operating mode (0 % keeps it, 100 % is the maximum; measured in docs/ec-phn16-73.md), and that speed is not exposed. The editor therefore shows a **Minimum RPM**: the request's share of the fan's maximum, which the fan always reaches and can exceed. The maximum is the measured one on a Predator PHN16-73 (`FanRpmCalibration`, matched by product or board name) and the configured one elsewhere. The graph's value bubble shows the same minimum. Measure Fan RPM selects hardware Max immediately, observes RPM after the spin-up period, restores the previous fan policy and retains the existing scaling metadata; it does not calibrate a percentage-to-RPM curve or prove the fans' physical maximum.

Missing CPU temperature preserves the previous request and skips an update. Mode-change events and saving the active profile reload the policy; evaluation does not query the firmware operating mode each second. A rejected fan write pauses automatic writes until the active profile is saved again or the mode changes. Exiting returns software-controlled fans to firmware Auto. There is no separate emergency software override.

Unchanged requests are suppressed indefinitely. Fan behavior is sent on entry to a different cached mode, and only changed fan requests are written. There is no periodic keepalive or automatic ownership recovery. A successful WMI response is not proof the firmware retained the request. Another controller or firmware transition can change behavior without changing the app's cached last request.

## Factory reference

Factory reference data stays internal for estimates; it is not displayed in the editor. Firmware Auto runs the real coupled policy.

## Telemetry and latency

Custom requests temperatures while running, independently of window visibility. RPM is requested only by visible consumers or explicit measurement. Sleeping/unknown-power-state NVIDIA adapters are skipped before GPU-client construction. The one-second producer prevents overlapping polls and runs hardware work away from the UI thread.

Version 1.4.0 resent identical Custom requests after its five-second suppression window, re-entering Custom and writing both fans. Current suppression reduces calls. It does not establish an audio-latency fix: WMI can invoke firmware SMI handlers even from a background worker. A comparable Auto/Custom workload and interrupt/scheduling trace are needed to diagnose an affected machine.

## Storage

Per-mode settings remain under Fans.{Quiet|Eco|Balanced|Performance|Turbo} in preysense.json. ControlMode is Auto (0), Max (1), or Custom (2). Curves are stored as CpuPoints / GpuPoints (arrays of {TempC, DutyPercent}) plus CpuLeadInPercent / GpuLeadInPercent, next to Interpolation, HysteresisCelsius and DecreaseDelaySeconds.

Configurations saved before per-fan points stored shared Stages (CpuTempC, GpuTempC, CpuDutyPercent, GpuDutyPercent; 127 °C = disabled transition). When a mode has no points yet, its Stages are converted on load: stage i's request starts at stage i-1's temperature, the chain ends at the first 127 °C, and stage 0's request becomes the lead-in, which gives the same steady requests as before. The next save writes points and drops Stages; older builds cannot read the new format.

Successful Max-mode RPM measurement saves per-fan maxima and marks them measured. Subsequent estimates use those measured maxima as their interpolation endpoints; before a successful measurement, estimates use bundled CPU6800/GPU6400. The baseline remains the bundled curve, so this is still approximate. Earlier measurements without the explicit measured marker require measuring again.

Fan synchronization persistence, tuning saves and metrics settings run on serialized background workers or awaited worker tasks; UI values are captured before scheduling. Shutdown drains pending fan edits.
