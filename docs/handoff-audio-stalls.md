# Handoff: audio crackling / system stalls caused by PreySense

## Problem
While PreySense runs, the whole machine freezes for a fraction of a second: audio crackles ("scratched record"),
apps hitch. Worst at app start; also every ~15 s with Custom fans. User machine: Predator PHN16-73 (Macan_ARX,
BIOS V1.28), Balanced mode, fans Custom with **Linear** curve (points 50→19 %, 57→41 %, 64→60 %, 71→73 %,
77→83 %, 85→100 %), hysteresis 3 °C, delay 0.

## Evidence (measured 2026-12-02)
- Stall probe (`StallProbe.ps1`, see below): spin threads on 6 cores record clock gaps ≥ 1 ms.
  - PreySense **closed**, 60 s: **0** machine-wide freezes.
  - PreySense **open**, 30 s: **2** freezes of **~16.5 ms**, seen by all 6 threads, **14.3 s apart**.
- Cause model: every Acer gaming WMI call (`\_SB.PC00.WMID.WMBH`) copies args to `WMIB` and raises a software
  **SMI**; SMM firmware freezes all cores (docs/ec-phn16-73.md). ~16 ms is enough to underrun audio.
- Likely trigger: with a Linear curve on the 50-57 °C ramp, each 1 °C rise changes the request ~3 %, so
  `SetFanControlWmi` → `SetGamingFanSpeed` fires often. Telemetry also reads temps/RPM via WMI
  (`GetGamingSysInfo`) every second for the fan controller; those reads looked < 1 ms (not seen at 1 ms threshold).
- Not yet verified with per-call logging.

## Next steps (agreed plan; user has not yet approved implementation)
1. **Instrument first** (temporary, opt-in): log every WMI call (method, payload, duration, timestamp) in
   `PreySense.Core/Hardware/WmiController.cs` (`SendCommand`, `GetSensorReading`) to a file; run the stall probe
   at the same time and correlate freezes with calls. Also lower the probe threshold to 0.3 ms to see whether
   sensor reads cause short SMIs. Run app elevated (installed copy in `C:\Tools\PreySense`, started by the
   "PreySense" scheduled task: `schtasks /run /tn PreySense`).
2. **Fewer fan writes**: in the fan controller (`PreySense.Frontend/ViewModels/MainViewModel.Fans.cs`, follower in
   `PreySense.Core/Mode/FanCurveFollower.cs`), only send a new % when it differs by ≥ ~5 %, or reaches 0/100, or has
   been pending > ~30 s; large increases still immediate. Keep tests green (`FanCurveFollowerTests`, `FanModeRuntimeTests`).
3. **Read telemetry from EC memory instead of WMI** on the PHN16-73 only (gate with
   `PreySense.Mode.FanRpmCalibration.ForThisMachine` / product "Predator PHN16-73" / board "Macan_ARX"):
   ERAM base physical `0xFE800500` via the bundled driver (`PreySense.Core/Hardware/PreySenseDriverBackend.cs`,
   `IPhysicalMemoryByteAccess`). Offsets in ERAM: CPU temp `0x58` (CTMP), GPU temp `0x59` (GTMP),
   CPU RPM `0x5C-0x5D` **big-endian**, GPU RPM `0x6A-0x6B` big-endian. Verify against WMI before switching
   (EC vs WMI RPM agreed within 100 RPM in the research run). Telemetry entry point:
   `PreySense.Core/Services/TelemetryCollector.cs` / `ProductionHardwareService`.
4. **Startup burst**: review calls made on launch (`MainViewModel` init, `ApplySavedLightingAsync`, power mode,
   GPU state, battery) — drop duplicates, defer non-urgent ones.
5. Re-measure with the probe (same idle + streaming conditions) and report before/after.

## Tools
- Stall probe: `test_tools/StallProbe.ps1`, summary: `python test_tools/stall_summary.py <csv...>`. Usage: `.\StallProbe.ps1 -Seconds 60 -Out out.csv`; group rows whose
  timestamps are within 5 ms across ≥ 3 threads = machine-wide freeze.
- EC research command (read-only on EC): `PreySense.exe --ec-research <dir> [full|modes|verify]` (elevated, app closed).

## Project rules (from the session)
- Spanish with the user. Never add AI/co-author attribution to commits, PRs or issues.
- Confirm before outward actions (push, release, PR/issue text). Releases: bump `Directory.Build.props`, annotated
  tag `vX.Y.Z` with notes in the tag message, push tag → GitHub workflow publishes.
- Build without lingering servers: `-p:UseSharedCompilation=false -nodeReuse:false`, then `dotnet build-server shutdown`.
- UI changes: render windows to PNG and review before handing over (docs/upstream-3.3-port.md, "UI review").
- No iGPU-only mode (AGENTS.md). Don't run builds after every edit.
- Install a test build: `.github\publish.ps1 -Output dist`, then replace `C:\Tools\PreySense\PreySense.exe`
  (rename the running exe to `PreySense.old.exe` first; remove it afterwards so the in-app updater works).
