# Win11Optimizer

[![Build and Release](https://github.com/ValerioMassimoDeCecco/Win11Optimizer/actions/workflows/release.yml/badge.svg)](https://github.com/ValerioMassimoDeCecco/Win11Optimizer/actions/workflows/release.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Standalone Windows 11 (`x64`) optimization & debloat GUI/CLI utility built on the built-in **.NET Framework 4.8** (zero external runtime dependencies), with hardware-aware tuning, automatic JSON rollback + Windows Restore Point, and reproducible GitHub Actions builds.

*(Scorri sotto per la sezione in italiano)*

---

## Quick Start

1. Download `Win11Optimizer.exe` and `Win11Optimizer.exe.config` from [**Releases**](https://github.com/ValerioMassimoDeCecco/Win11Optimizer/releases/latest).
2. *(Recommended)* Verify the SHA-256 checksum against `Win11Optimizer.exe.sha256`:
   ```powershell
   Get-FileHash .\Win11Optimizer.exe -Algorithm SHA256
   ```
3. Double-click `Win11Optimizer.exe` (accept the UAC prompt) or run from an elevated terminal:
   ```powershell
   .\Win11Optimizer.exe --dry-run --safe   # Preview changes safely
   .\Win11Optimizer.exe --safe             # Apply conservative optimizations
   .\Win11Optimizer.exe --restore          # Roll back changes from backup
   ```

> **Unsigned binary notice:** `Win11Optimizer.exe` is compiled by GitHub Actions directly from the source files in this repository without an Authenticode certificate, so Windows SmartScreen may show a warning on first launch. Verify the `.sha256` hash or build locally with `build.ps1`.

---

## Profiles & CLI Flags

| Flag / Mode | Included Tweaks | Trade-offs / Notes |
|---|---|---|
| `--safe` *(GUI default)* | Power plan, NTFS `DisableLastAccess`, TRIM/SSD checks, safe telemetry services, UI/MMCSS/GameDVR, Edge/Copilot/privacy policies, 19 diagnostic tasks, Temp/DNS cleanup | Safe for daily use; keeps Xbox, Searchbox, `WSearch`, `CDPSvc`, `DPS`, `8.3` names, and SmartScreen intact |
| `--aggressive` | Everything in `--safe` + `--xbox`, `--hide-search`, `--disable-8dot3`, `--disable-cdp-dps`, `--disable-wsearch` | Removes Xbox/Game Pass/Game Bar, disables Phone Link/Nearby Sharing (`CDPSvc`), Troubleshooters (`DPS`), legacy 8.3 names, and search indexing |
| `--all` | Everything in `--aggressive` + `--smartscreen` + `--dism` | Disables Windows SmartScreen policies and runs `DISM /StartComponentCleanup` (takes a few minutes) |
| `--restore` | Reverts Registry, Services, Scheduled Tasks, Active Power Scheme, and `fsutil` settings | Reads `%ProgramData%\Win11Optimizer\backup_latest.json` |
| `--dry-run` | Simulates selected steps without touching the system | Can run even without Administrator rights |
| `--self-test` | Runs built-in unit assertions (`HardwareProbe`, JSON backup round-trip, SID mapping) | Runs in CI on every push |

Additional granular flags: `--xbox`, `--hide-search`, `--disable-8dot3`, `--disable-cdp-dps`, `--disable-wsearch`, `--smartscreen`, `--dism`, `--no-restore-point`, `--no-restart-explorer`, `--help`.

---

## What It Modifies (Hardware-Calibrated)

### Safe Defaults (`--safe`)
- **Power & CPU**: Duplicates/activates *Ultimate Performance* (fallback *High Performance*), configures AC (`PROCTHROTTLEMIN = 5%`, `PERFEPP = 0`, aggressive boost, `CPMINCORES = 100`, PCIe ASPM off, disk idle `0`) and DC (`5%` / `EPP = 20` on laptops with battery; `100%` / `0` on desktops), sets `PowerThrottlingOff = 1`, `Win32PrioritySeparation = 38`, and `DisablePagingExecutive = 1` **only if RAM >= 8 GB**.
- **Storage & NTFS**: Sets `DisableLastAccess = 1` and `MemoryUsage = 2` **only if RAM >= 8 GB**. If the system drive is an **SSD**, ensures TRIM is active (`DisableDeleteNotify = 0`), runs `Optimize-Volume -ReTrim`, and disables HDD-only free-fall sensor services (`DellFFDPWmiService`) if present.
- **Services**:
  - Disabled: `DiagTrack`, `dmwappushservice`, `InventorySvc`, `MapsBroker`, `RetailDemo`, `RemoteRegistry`, `Fax`, `WMPNetworkSvc`, `WerSvc`.
  - Manual + Stopped: `TrkWks`, `PcaSvc`, `DusmSvc`, `WpnService`, `WbioSrvc`, `DoSvc`, plus `SysMain` **only on SSDs**.
- **UI, MMCSS & GameDVR**: `SystemResponsiveness = 10`, `NetworkThrottlingIndex = 0xFFFFFFFF`, `Tasks\Games` priority, `MenuShowDelay = 0`, `StartupDelayInMSec = 0`, `KeyboardDelay = 0`, `LaunchTo = 1` (This PC), disables heavy transparency/animations while preserving `FontSmoothing = 2`, disables `GameDVR` / `AppCaptureEnabled`, enables `AutoGameModeEnabled = 1`.
- **Privacy & Edge**: Disables background UWP apps (`GlobalUserDisabled = 1`, `LetAppsRunInBackground = 2`), Edge `StartupBoostEnabled` & `BackgroundModeEnabled`, Delivery Optimization P2P (`DODownloadMode = 0`), Copilot (`TurnOffWindowsCopilot = 1`), `ContentDeliveryManager` ad/app suggestions, and sets `AllowTelemetry = 0` *(Note: on Windows 11 Home/Pro, `0` is treated by Windows as `1` / Required)*.
- **Temp & DNS**: Cleans `%TEMP%`, `%WINDIR%\Temp`, `%WINDIR%\SoftwareDistribution\Download`, removes empty `C:\Windows.old`, and runs `ipconfig /flushdns`.

<details>
<summary><strong>19 Disabled Scheduled Tasks</strong></summary>

- `\Microsoft\Windows\Application Experience\MareBackup`
- `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp`
- `\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser`
- `\Microsoft\Windows\Application Experience\PcaPatchDbTask`
- `\Microsoft\Windows\Application Experience\SdbinstMergeDbTask`
- `\Microsoft\Windows\Application Experience\StartupAppTask`
- `\Microsoft\Windows\Autochk\Proxy`
- `\Microsoft\Windows\Customer Experience Improvement Program\Consolidator`
- `\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip`
- `\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector`
- `\Microsoft\Windows\Feedback\Siuf\DmClient`
- `\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload`
- `\Microsoft\Windows\Maps\MapsToastTask`
- `\Microsoft\Windows\RetailDemo\CleanupOfflineContent`
- `\Microsoft\Windows\Sustainability\SustainabilityTelemetry`
- `\Microsoft\Windows\Maintenance\WinSAT`
- `\Microsoft\Windows\Power Efficiency Diagnostics\AnalyzeSystem`
- `\Microsoft\Windows\MemoryDiagnostic\AutomaticOfflineMemoryDiagnostic`
- `\Microsoft\Windows\MemoryDiagnostic\ProcessMemoryDiagnosticEvents`

</details>

---

## Rollback & Multi-User UAC Safety

- **System Restore Point**: Created before changes by default (`Checkpoint-Computer`), unless `--no-restore-point` is passed (subject to Windows' 1-point-per-24h limit).
- **JSON Backup (`%ProgramData%\Win11Optimizer\backup_latest.json`)**: Captures each item's original pre-optimization state only once (subsequent runs won't overwrite your original baseline). Restores Registry keys/deletes added values, Services `StartMode`, Scheduled Tasks, active Power Scheme, and `fsutil` settings via **Ripristina Backup** or `--restore`.
  - *Cannot be undone via JSON*: deleted temporary files and uninstalled Xbox Appx packages (reinstallable from Microsoft Store / Windows Restore Point).
- **Interactive User `HKCU` Resolution**: When elevated via UAC using a different administrator account, user-level registry tweaks target the active desktop session's `HKEY_USERS\<SID>` (from `explorer.exe`) rather than the elevated admin's hive.

---

## Build from Source

Requires only Windows (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\Win11Optimizer.exe --self-test
```

---

## Italiano

**Win11Optimizer** è un'utility standalone per Windows 11 (`x64`, .NET Framework 4.8 integrato) con calibrazione automatica su hardware (SSD/HDD, RAM >= 8 GB, portatile/desktop), punto di ripristino + backup JSON per rollback e compilazione verificabile via GitHub Actions.

- **Avvio rapido**: scarica `Win11Optimizer.exe` e `Win11Optimizer.exe.config` da [**Releases**](https://github.com/ValerioMassimoDeCecco/Win11Optimizer/releases/latest), verifica l'hash `.sha256` e avvia con doppio clic (GUI) o da terminale Admin (`--safe`, `--aggressive`, `--all`, `--restore`, `--dry-run`).
- **Profilo predefinito (`--safe`)**: non tocca Xbox, casella di ricerca, `WSearch`, `CDPSvc`, `DPS`, nomi NTFS `8.3` né SmartScreen (tutti attivabili esplicitamente come opt-in).
- **Rollback**: il pulsante **Ripristina Backup** (o `--restore`) ripristina registro, servizi, attività pianificate, piano energetico e `fsutil` da `%ProgramData%\Win11Optimizer\backup_latest.json` (i file temporanei eliminati e i pacchetti Xbox disinstallati non sono ripristinabili da JSON).

## License

[MIT](LICENSE)
