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

- In Custom the response is linear and repeatable at a given temperature. Custom 100 % equals Max.
- **The % is not a fixed duty:** the same 50 % gives ~3170 RPM in Quiet and ~4150 RPM in Performance.
- Each fan follows its own request (CPU 100 / GPU 0 holds the GPU at its floor).
- Speeds ramp over several seconds; a step down from Max still read ~5300 RPM 20 s later in Auto.

## Response per operating mode

Second run (same day, idle on AC, CPU 51-57 °C), Custom 0 / 50 / 100 % under every operating mode, settled RPM
(CPU / GPU):

| Mode | 0 % | 50 % | 100 % |
| --- | --- | --- | --- |
| Eco (0x06) | 0 / 0 | 3172 / 3024 | 6341 / 6056 |
| Quiet (0x00) | 0 / 0 | 3242 / 3136 | 6341 / 6056 |
| Balanced (0x01) | 1755 / 1810 | 4022 / 3892 | 6323 / 6073 |
| Performance (0x04) | 1998 / 2000 | 4216 / 4065 | 6323 / 6073 |
| Turbo (0x05) | 0 / 0 | 4126 / 4030 | 6323 / 6073 |

`FANM` (0x554) reads 4 = Eco, 3 = Quiet, 2 = Balanced, 1 = Performance, 0 = Turbo. The 6323 vs 6341 top speeds are
the tachometer's quantization, not a difference between modes.

### Correction: 0 % is the firmware's own speed, not a per-mode constant

A third run (verify plan, EC and WMI RPM logged side by side; they agree within WMI's 100 RPM rounding) held
Custom 0 % for 40 s per step at CPU 58-61 °C:

| Step | Settled RPM (CPU / GPU) |
| --- | --- |
| Turbo 0 % | ~2000 / ~1980 |
| Balanced 0 % | ~1770 / ~1785 |
| Turbo 0 % again (60 °C) | ~2320 / ~2310 |

So Turbo does **not** stop at 0 %; the zeros above were measured a few degrees cooler. Every operating-mode change
also drops both fans to near 0 for 2-4 s before they recover. The model that fits all three runs is the one decoded
on the PHN16S-71: the Custom request is a **boost over the firmware's own speed for the current temperature and
mode**. 0 % keeps that speed (0 when cool in some modes, ~1750-2300 RPM at 55-60 °C, rising with heat), 100 % is the
maximum (~6320 CPU / ~6070 GPU, every mode), and in between RPM ≈ own + (max − own) × % / 100 (Performance:
2000 + 50 % × 4320 ≈ 4160; Eco: 0 + 50 % × 6340 ≈ 3170). The firmware's own speed table is not in the EC window.

## Consequences for PreySense

- RPM targets would be achievable without EC writes (read `CPUF`/`GPUF`, adjust the WMI Custom % in a closed
  loop), but they gain little: the range is the same as the % curves, curves are already per mode, and a loop needs
  many more WMI calls (each an SMI). Decided against.
- A request's RPM depends on the firmware's own temperature-based speed, which is not exposed, so the editor shows
  the only firm figure: the **minimum**, the request's share of the measured maximum (`FanRpmCalibration`,
  6323 CPU / 6073 GPU on this model). The fan runs at least that fast.
- Upstream's absolute EC fan tables (PHN16S-71 EC 1.08) have no visible equivalent here; finding one would need
  the EC firmware itself, which is out of scope.

## Startup settings verified against WMI

Two runs on the PHN16-73 with BIOS V1.28 sampled the same 4 KB window while switching Acer settings through WMI.
The offsets below are relative to `0xFE800000`.

| Setting | Window offsets | Result |
| --- | --- | --- |
| Acer operating mode | `0x554`, `0xAF4` | The five `FANM` values 0–4 map to WMI modes 5, 4, 1, 0, 6. `0xAF4` holds the WMI value. Both fields agreed with WMI in 30 reads. |
| USB power-off charging | `0x564` bit 7, `0x5D2` | The bit is set when charging is enabled. The cutoff byte holds 10, 20 or 30 percent and retains its value when disabled. The decoded setting agreed with WMI in 51 reads. |
| Fan control mode and request | `0xAF0`–`0xAF2`, `0x549`–`0x54A` | Bits 0–1 and 2–3 of `0xAF0` are the CPU and GPU modes, with 1 for Auto, 2 for Max and 3 for Custom. `0xAF1` and `0xAF2` hold the last requested percentages. WMI agreed in 33 reads, including mixed modes. A Custom request is considered applied when it agrees with `EFN1` or `EFN2` for that fan. |
| LCD overdrive | `0x563` bit 2 (`ODST`) | The bit stayed set during tests with overdrive off and on, disagreeing with WMI in 18 of 39 reads. Other candidate bytes failed repeated toggles or varied while the setting was held. The separate startup read uses the [verified UEFI variable](lcd_overdrive.md#phn16-73-with-bios-v128). |

PreySense uses the verified setting reads on this model, board and BIOS version. It uses WMI when an EC read is
unavailable or fails validation, and when a setting needs to change.

## Activating the Custom fan curve at startup

On BIOS V1.28, the OEM `SetGamingFanBehavior` handler loads the cached CPU and GPU requests from `0xAF1` and
`0xAF2` when it enters Custom. With both fans in Auto (`0xAF0 = 0x05`), these cached bytes can be set without
changing the applied requests. The firmware command then switches both fans to Custom and applies the two staged
requests. Tests with pairs 78/35, 35/78 and 50/44 confirmed the mode and both applied requests in the EC immediately
and agreed with WMI readback after settling. A later speed update was accepted for each fan while Custom was active.

PreySense uses this path only for the initial Custom request on the verified model, board and BIOS when both fans
report Auto. After the OEM command, it verifies Custom and both applied requests. Other starting states and failed
verification use the standard WMI control. The ongoing curve and the return to Auto on exit use their existing paths.

### Activation alternatives checked on BIOS V1.28

Writing the mode mirror `0xAF0` after staging the percentages made `GetGamingFanBehavior` report Custom.
In two seven-second holds, `EFN1` and `EFN2` kept their previous values and both fans continued to slow down
in Auto. The OEM command applied both staged requests immediately, and both fans accelerated. The mode mirror
is therefore insufficient to confirm activation by itself.

The loaded `ACRPRDCT` SSDT routes `SetGamingFanBehavior` through `WSMI`, so evaluating the corresponding ACPI
method directly still enters SMM. The generic fan `_FSL` methods in the loaded thermal SSDT depend on
`H_EC.DPTF.FNSL`, which has no implementation in the loaded firmware tables. The remaining OEM handler sends
multiple commands and data values through an EC channel also used by ACPI for other platform functions. A raw
port replay has no verified way to serialize that transaction with those callers. The verified startup path retains
the OEM activation command.

## Changing Custom requests without WMI

Two runs of `PreySense.exe --ec-efn-test` on 2026-12-03 (BIOS V1.28, idle, Balanced) entered Custom 30/30 once
over WMI and then wrote the applied requests `EFN1` (`0x549`) and `EFN2` (`0x54A`) directly. Each run sampled the
EC every 500 ms for 107 s without WMI.

| Direct write | Settled RPM (CPU / GPU) | Held |
| --- | --- | --- |
| Custom 30/30 over WMI | 3129 / 3075 | — |
| `EFN` 70/70 | ~4980 / ~4780 | 25 s |
| `EFN` 20/20 | ~2775 / ~2755 | 30 s |
| `EFN` 70/30 | ~4990 / ~3100 | 40 s |

- The firmware never overwrote `EFN1`/`EFN2`, and `0x564` stayed `0x71` (bits 4-5: Custom) throughout.
- The fans followed each value within 5-8 s, each fan independently. A WMI RPM read afterwards agreed.
- The cached requests `0xAF1`/`0xAF2` kept the WMI value (30); a direct write does not update them.
- A concurrent StallProbe saw no machine-wide pause at any of the three direct writes. Its only pause (15.75 ms)
  was the final WMI call that restored Auto.

PreySense therefore changes the Custom requests on this model, board and BIOS through the EC once both fans already
run in Custom (`0xAF0 = 0x0F` and both `0x564` ownership bits set). It writes the cached requests first, so a firmware
reload applies the same values, then `EFN1`/`EFN2`, and reads them back. Any other state, a failed write or a failed
readback uses the WMI call. Entering Custom, leaving it and operating-mode changes still use WMI.

## Factory fan stage table (EC XRAM 0x0800, read through ITE EC2I)

The EC is an ITE part (Super I/O chip ID `0x5570` at `0x2E`/`0x2F`). `PreySense.exe --ec-xram-dump <folder>`
(2026-12-04, BIOS V1.28) read its XRAM through EC2I, read-only. The memory window at `0xFE800000` mirrors XRAM
`0x400-0x7FF` and `0x900-0xFFF`; `0x000-0x3FF` and `0x800-0x8FF` read `0xFF` there, which is why the earlier window
research found no table. Two full XRAM reads differed in only 37 live bytes (sensors and counters); the table
region was identical.

XRAM `0x0800-0x0883` holds 12 records of 11 bytes, the same layout upstream documents for the PHN16S-71. It is
reloaded on every operating-mode change: Quiet and Eco share one table, Balanced, Performance and Turbo each have
their own.

| Byte | Meaning (inferred from the five tables) |
| --- | --- |
| 0 | Stage index 0-11 |
| 1 | `0x05` for stages that can advance, `0xFF` otherwise (transition counter/delay) |
| 2, 3 | CPU rise threshold (to the next stage) and fall threshold (to the previous stage), °C; 127 = never |
| 4, 5 | GPU rise and fall thresholds, °C |
| 6-7, 8-9 | CPU and GPU target RPM, big-endian |
| 10 | Flag, `01` on the lower stages, `00` above |

Balanced (CPU rise/fall · GPU rise/fall → CPU/GPU RPM):

| Stage | CPU °C | GPU °C | RPM |
| --- | --- | --- | --- |
| 0 | 54 / – | 53 / – | 0 / 0 |
| 1 | 59 / 38 | 58 / 38 | 1750 / 1750 |
| 2 | 64 / 53 | 63 / 52 | 1850 / 1850 |
| 3 | 68 / 58 | 68 / 57 | 2000 / 2000 |
| 4 | 72 / 63 | 72 / 62 | 2150 / 2200 |
| 5 | 75 / 67 | 76 / 67 | 2350 / 2350 |
| 6 | 78 / 71 | 79 / 71 | 2550 / 2600 |
| 7 | – / 74 | 82 / 75 | 2850 / 2900 |
| 8-10 | – / 127 | – / 78 | 3000 / 3000 |
| 11 | – | – | 6400 / 6150 (Custom 100 % / Max ceiling) |

- The fans start at 1750 RPM when the CPU reaches 54 °C or the GPU 53 °C, and return to 0 RPM only after both
  fall to 38 °C. An idle CPU at 55-60 °C therefore never lets them stop.
- Stage 1 targets match the Custom 0 % floors measured above (Balanced ~1750, Performance ~1850, Turbo ~2000).
- Stage 11 (6400 / 6150) is the ceiling that Custom 100 % and Max reach (measured 6323 / 6073).
- First stage per mode: Quiet/Eco 60 °C → 1750, Performance CPU 46 °C / GPU 55 °C → 1850, Turbo 55 °C → 2000.
  Every mode drops back to 0 RPM only at 38 °C.
- The dump wrote nothing. The table is reloaded on every operating-mode change.

### Write test

`PreySense.exe --ec-fantable-test <folder>` (2026-12-04, Balanced, both fans in Auto, idle CPU 56-57 °C) refused to
write unless the live table matched the Balanced snapshot above byte for byte. It then set the CPU target RPM of
stages 1 and 2 (XRAM `0x0811-0x0812`, `0x081C-0x081D`) to 0 through EC2I and left the GPU targets as a control.

| Phase | CPU °C | CPU fan | GPU fan |
| --- | --- | --- | --- |
| Baseline (stage 2) | 56-57 | ~1830 RPM | ~1830 RPM |
| Modified, 30 s | 57 → 61 | 0 RPM within ~5 s | ~1810 RPM |
| Restored | 61-62 | restarted ~10 s later | ~1810 RPM |

- Every byte write read back correctly, and the modified table was still in place after 30 s.
- Restoring the four original bytes returned the exact 132-byte table.
- So the EC follows a live edit of its stage table on this model and BIOS. A mode change reloads the factory
  table, so any edit has to be reapplied after each one.

### Idle with slower or stopped fans

Two longer runs (`--ec-fantable-test <folder> idle` and `idle:1200`, Balanced, desktop idle, PreySense closed) set
both fans' targets on stages 1-3 for up to 4 minutes, then restored the exact table.

| Run | Before | With the change |
| --- | --- | --- |
| Stages 1-3 at 0 RPM | CPU 58 °C / GPU 51 °C, ~1800 RPM | CPU rose ~2 °C every 15 s to 69 °C in 75 s; stage 4 (2150/2200 RPM) started the fans, the CPU fell to 64 °C, the fans stopped again and the cycle repeated |
| Stages 1-3 at 1200 RPM (~1270 measured) | CPU 61-62 °C, ~1900 RPM | CPU rose to 68 °C in 90 s; stage 4 took over at ~2075 RPM and the CPU settled at 65 °C |

At this idle load the PHN16-73 in Balanced does not hold a stable temperature below about 65 °C with its fans
stopped or at 1200 RPM. A "fans off at idle" table edit would cycle the fans on and off every couple of minutes
instead of keeping them quiet, so PreySense does not offer one. Lower idle power (a quieter operating mode or Windows
power mode) would have to come first.
