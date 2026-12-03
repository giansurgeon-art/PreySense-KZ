# LCD overdrive backend

The backend setting applies to the laptop's internal panel through Acer gaming
firmware. It has no monitor identifier and does not control HDMI, DisplayPort,
USB-C or other external displays. External-display overdrive remains a monitor
feature; this protocol does not establish a way to change it.

Settings provides an LCD Overdrive switch above USB Power-Off Charging. It starts
disabled and is enabled after a defined firmware state is read. Startup and resume
restore the persisted preference when the hardware reports a different state.
`TryGetLcdOverdrive` reports an unavailable state separately from disabled. Writes
require a readable defined state and matching readback. An already selected state
is a no-op.

In the inspected BIOS 1.26 firmware, `GetGamingProfile` (WMI method 3, input 0)
places overdrive in output byte six, bits 48–55. Values 0 and 1 are accepted;
FF denotes unsupported in the inspected backend, and other values are treated as
unknown. `SetGamingProfile` (method 1) selects overdrive with input mask 0x10,
using input byte six for its value: 0x1000000000010 on, 0x10 off.

Evidence: A01WMISmmCallback RVAs BAB4–BBF6 read profile selectors and place ODM
selector 6 at output byte six (BBD0–BBD3); B931–B94A writes that selector from
input byte six. A01ODMSmmServiceDriver 29D0–2A19 reads selector 6, returning FF
when EC-mapped AEA is at least 2; otherwise it calls the panel accessor with
index 0D. Setter 4420–45C7 handles selector 6 via the corresponding accessor and
platform state. The inspected image alone does not establish support for every
Acer panel, every firmware revision or a replacement internal panel.

## PHN16-73 with BIOS V1.28

The same SMM accessor reads the policy byte from extended CMOS. Its setter also
updates the existing UEFI variable `ODM_PANEL_OD_PIN_SETTING` under
`{52454341-1111-1111-0D33-445566778899}`. For the verified Tianma `TMA2045` panel,
EC offsets `0xFE800AEA` and `0xFE800AE4` report `01` and `61`. The UEFI variable
contains `00 61` when disabled and `01 61` when enabled, with attributes `07`.
All 18 sampled states agreed with WMI before and after the WMI read, including
repeated toggles and the initial and restored states. The ACPI NVS byte named
`ODST` stayed at zero. The panel returned no DDC/CI capabilities through Windows.

Startup uses the UEFI variable on the matching model, board, BIOS and panel ID.
Unavailable or invalid values fall back to WMI. Resume and explicit changes use
the WMI backend, including verification after a write. Both read paths report
firmware state. Pixel response time was outside the scope of this check.
