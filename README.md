# HwCharge

Minimal battery charge limiter for Huawei MateBook / MagicBook laptops.  
**8 KB CLI + ~30 KB GUI** — no Huawei PC Manager required.

HwCharge talks directly to the laptop's ACPI-WMI BIOS interface (`OemWMIMethod` on `ACPI\PNP0C14\HWMI_0`) to read and set battery charge thresholds. It replaces the charge-limit feature of the ~500 MB Huawei PC Manager with a single lightweight executable.

> [!WARNING]
> This tool writes to the BIOS/EC charge controller via WMI.  
> Only tested on specific Huawei MateBook models. **Use at your own risk.**  
> Always verify your thresholds with `HwChargeCli.exe get` after applying.

## Features

- **Tray icon** showing current upper charge limit with color coding  
  🟢 ≤80% · 🟡 81–95% · 🔵 100% · 🔴 error
- **Quick presets** — 70%, 80%, 90%, 100% in one click (tray menu or window)
- **Custom range** — set any `lower..upper` threshold (40–100%)
- **Re-apply after sleep** — automatically restores your limit when the laptop wakes from hibernation/sleep
- **Start with Windows** — registers a Task Scheduler job that runs elevated (no UAC popup)
- **CLI mode** — scriptable, same WMI core (`HwChargeCli.exe`)
- **Zero dependencies** — built with the Windows built-in .NET Framework `csc.exe`; no SDK, NuGet, or Huawei DLLs needed

## Requirements

- **Huawei laptop** with `OemWMIMethod` WMI class in `ROOT\WMI` (MateBook, MagicBook series)
- **Windows 10/11** (64-bit) with .NET Framework 4.x (pre-installed)
- **Administrator privileges** (WMI access to `ROOT\WMI` requires elevation)

### Verify compatibility

Open PowerShell as Administrator and run:

```powershell
Get-CimClass -Namespace root\wmi -ClassName OemWMIMethod
```

If this returns without error, HwCharge will work on your laptop.

## Installation

### Option 1: Download release

Download `HwCharge.exe` and `HwChargeCli.exe` from [Releases](https://github.com/Castaman/HwCharge/releases) and place them anywhere (e.g. `C:\Tools\`).

### Option 2: Build from source

```powershell
git clone https://github.com/Castaman/HwCharge.git
cd HwCharge
.\build.ps1
# Output: bin\HwCharge.exe + bin\HwChargeCli.exe
```

No Visual Studio or .NET SDK required — uses the `csc.exe` compiler built into Windows.

## Usage

### GUI (tray application)

```
# Run (shows window):
bin\HwCharge.exe

# Run minimized to tray:
bin\HwCharge.exe --tray
```

- **Left-click** tray icon → toggle window
- **Right-click** tray icon → quick preset menu
- **Close (X)** → minimizes to tray (use tray menu → Exit to quit)
- **Start with Windows** checkbox → creates a Task Scheduler job with highest privileges

### CLI

```
# Read current mode and thresholds:
HwChargeCli.exe get

# Set upper limit (lower = upper - 5 automatically):
HwChargeCli.exe set 80        # → 75%..80%

# Set explicit range:
HwChargeCli.exe set 60 85     # → 60%..85%

# Remove limit (charge to 100%):
HwChargeCli.exe full           # → 95%..100%
```

Exit codes: `0` success, `1` WMI/BIOS error, `2` invalid arguments, `5` access denied (not admin).

## How it works

HwCharge was built by reverse-engineering the Huawei PC Manager battery charge-limit feature using static binary analysis (Ghidra + REA). The full chain:

```
SmartChargePlugin.dll (UI plugin)
  → WmiUtil.dll!BiosWmi::SetSmartChargeMode()
    → COM WMI: IWbemServices::ExecMethod("OemWMIfun")
      → ACPI\PNP0C14\HWMI_0 (BIOS/EC WMI provider)
        → Embedded Controller (hardware)
```

HwCharge calls `OemWMIfun` directly via `System.Management`, bypassing all Huawei user-space components.

### WMI protocol

| Command | Payload bytes `[0..5]` | Description |
|---|---|---|
| Get mode | `03 16 00 00 00 00` | Read current mode + thresholds |
| Set smart | `03 15 mode 48 lower upper` | Set smart charge mode with thresholds |

**Reply** (from `u8Output`): `byte[0]` = status (0 = OK), `byte[1]` = mode (1–6), `byte[3]` = lower%, `byte[4]` = upper%.

### Valid threshold ranges

- `40 ≤ lower < upper ≤ 100`
- Huawei PC Manager uses: 65/70, 75/80, 85/90, 95/100

## Project structure

```
HwCharge/
├── src/
│   ├── WmiBattery.cs          # WMI communication + battery status (P/Invoke)
│   ├── CliProgram.cs          # CLI entry point (console app)
│   ├── GuiProgram.cs          # GUI entry point (WinForms, single-instance mutex)
│   ├── MainForm.cs            # Window UI (presets, custom range, options)
│   ├── TrayIconRenderer.cs    # GDI+ numeric tray icon generator
│   ├── SystemIntegration.cs   # Task Scheduler autostart + registry settings
│   └── app.manifest           # DPI awareness + requireAdministrator
├── build.ps1                  # Build script (uses built-in csc.exe)
├── LICENSE
└── README.md
```

## Disabling Huawei PC Manager services

Once HwCharge is working, you can disable the heavy Huawei services:

```powershell
# PowerShell (Admin):
Get-Service MBAMainService, HwPCCoreService, HwDistributedMainService |
    Set-Service -StartupType Disabled

# Verify charge limit still works:
HwChargeCli.exe get
HwChargeCli.exe set 80
```

> [!NOTE]
> Keep the `HW_OSDServer` service if you want Fn-key OSD indicators.  
> The `HwOs2ECx64` kernel driver stays loaded but is not used by HwCharge — it communicates via WMI only.

## Tested on

- Huawei MateBook (BIOS with `ACPI\PNP0C14\HWMI_0`)
- Windows 11

If you test on another Huawei model, please open an issue with the output of:
```powershell
Get-CimInstance -Namespace root\wmi -ClassName OemWMIMethod | Select InstanceName
HwChargeCli.exe get
```

## License

[MIT](LICENSE)

## Disclaimer

This software interacts with your laptop's BIOS/EC charge controller. While the WMI interface is the same one used by Huawei PC Manager, incorrect use could theoretically affect battery behavior. The author is not responsible for any damage. Always verify settings after applying and keep a way to restore defaults (`HwChargeCli.exe full`).
