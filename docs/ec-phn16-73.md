# PHN16-73 (Macan_ARX) fan and EC research

Findings from the PHN16-73's ACPI tables and one measured run of `PreySense.exe --ec-research` (2026-12-02,
idle, on AC, CPU 50-55 °C, GPU 45-50 °C, operating mode Performance unless noted). Read-only on the EC: the
fans were only driven through the Acer gaming WMI calls PreySense already uses.

## ACPI

- EC device `\_SB.PC00.LPCB.EC0`. Its RAM is memory-mapped: `OperationRegion ERAM, SystemMemory, 0xFE800500, 0x100`
  (plus `EUBC` at `0xFE800B00`) — the same Quanta window and nearly the same field layout as the PHN16S-71.
- Named ERAM fields of interest (offset within ERAM): `EFN1` 0x49, `EFN2` 0x4A, `EFN3` 0x4B, `FANM` 0x54,
  `CTMP` 0x58, `GTMP` 0x59, `CPUF` 0x5C (16-bit), `GPUF` 0x6A (16-bit), `ACTP` 0x6D, `NPWM` 0xF5.
- The gaming WMI methods (`\_SB.PC00.WMID.WMBH`, in an SSDT) do not touch EC fields: they copy their arguments to
  the shared buffer `WMIB` and raise a software SMI. Fan requests are handled by BIOS SMM firmware, which talks to
  the EC; the ACPI tables therefore cannot reveal RPM target registers.

## EC registers observed (window base 0xFE800000; ERAM = +0x500)

| Window offset | ERAM name | Meaning (observed) |
| --- | --- | --- |
| 0x55C-0x55D | `CPUF` | CPU fan RPM, **big-endian** (high byte first) |
| 0x56A-0x56B | `GPUF` | GPU fan RPM, **big-endian** |
| 0x549 | `EFN1` | CPU fan request in % as applied by firmware: the Custom %, 100 in Max, the firmware's own level in Auto (37 at idle) |
| 0x54A | `EFN2` | GPU fan request in % (same rules) |
| 0x554 | `FANM` | Operating profile: 1 = Performance, 3 = Quiet |
| 0x54F, 0x555 | — | 2 = Performance, 0 = Quiet |
| 0x564 | — | 0x41 in Auto, 0x71 in Max/Custom |
| 0xAF0 | — | Fan control mode: 5 = Auto, 10 = Max, 15 = Custom |
| 0xAF1, 0xAF2 | — | Last Custom % for CPU / GPU as written over WMI |
| 0xA05 | — | 0x81 in Auto, 0xCD in Max/Custom |
| 0xA07 | — | 2 in Auto, 0xFF in Max, the GPU Custom % otherwise |
| 0x76B-0x780 | — | Change with the operating mode (power-limit related) |

No absolute RPM target table was found in the 4 KB window (0x800-0x8FF reads 0xFF; no RPM ladders anywhere).
The firmware converts the % request to a speed internally.

## Measured fan response (settled medians)

| Step | CPU RPM | GPU RPM |
| --- | --- | --- |
| Auto (idle) | 2066 | 2067 |
| Max | 6323 | 6091 |
| Custom 0 % | 1992 | 1957 |
| Custom 25 % | 3075 | 3003 |
| Custom 50 % | 4154 | 4007 |
| Custom 75 % | 5259 | 5049 |
| Custom 100 % | 6323 | 6073 |
| Custom CPU 100 / GPU 0 | 6323 | 2051 |
| Custom 50 % in **Quiet** | 3170 | 3129 |
| Custom 50 % in Performance | 4154 | 4030 |

- In Custom the response is linear and repeatable: CPU ≈ 1990 + 43 × %, GPU ≈ 1960 + 41 × % RPM (Performance).
- Custom 100 % equals Max. Custom 0 % is not stopped (~2000 RPM floor in Performance).
- **The % is not a fixed duty:** the same 50 % gives ~3170 RPM in Quiet and ~4150 RPM in Performance, so the
  scale depends on the operating mode (the firmware maps % per profile).
- Each fan follows its own request (CPU 100 / GPU 0 holds the GPU at its floor).
- Speeds ramp over several seconds; a step down from Max still read ~5300 RPM 20 s later in Auto.

## Response per operating mode

Second run (same day, idle on AC), Custom 0 / 50 / 100 % under every operating mode, settled RPM (CPU / GPU):

| Mode | 0 % | 50 % | 100 % |
| --- | --- | --- | --- |
| Eco (0x06) | 0 / 0 | 3172 / 3024 | 6341 / 6056 |
| Quiet (0x00) | 0 / 0 | 3242 / 3136 | 6341 / 6056 |
| Balanced (0x01) | 1755 / 1810 | 4022 / 3892 | 6323 / 6073 |
| Performance (0x04) | 1998 / 2000 | 4216 / 4065 | 6323 / 6073 |
| Turbo (0x05) | 0 / 0 | 4126 / 4030 | 6323 / 6073 |

- In Eco, Quiet and Turbo a 0 % request lets the firmware stop the fans at idle temperatures; Balanced and
  Performance keep a ~1750-2000 RPM floor. 100 % is the same top speed in every mode (≈ Max).
- `FANM` (0x554) reads 4 = Eco, 3 = Quiet, 2 = Balanced, 1 = Performance, 0 = Turbo.
- `PreySense.Mode.FanRpmCalibration` stores these points (linear between 0, 50 and 100 %; the 25/75 % points of
  the first run fall on those lines) and the fan editor uses them for its RPM estimate on this model only.

## Consequences for PreySense

- RPM targets would be achievable without EC writes (read `CPUF`/`GPUF`, adjust the WMI Custom % in a closed
  loop), but they gain little: the range is the same as the % curves (Eco/Quiet/Turbo 0-6340, Balanced/Performance
  ~1750-6320 RPM), curves are already per mode, and a loop needs many more WMI calls (each an SMI). Decided
  against; the editor shows calibrated RPM estimates instead.
- One %→RPM conversion does not hold across operating modes, hence the per-mode calibration points.
- Upstream's absolute EC fan tables (PHN16S-71 EC 1.08) have no visible equivalent here; finding one would need
  the EC firmware itself, which is out of scope.
