# Win11Optimizer

Standalone Windows 11 (x64, built-in .NET Framework 4.8) optimization & debloat GUI/CLI utility with automatic hardware calibration, Windows Restore Point + JSON rollback (`--restore`), and reproducible GitHub Actions builds.

*(Italiano sotto)*

## Features & Safety

- **Zero dependencies**: compiles directly with Windows' built-in .NET 4.8 `csc.exe` (`build.ps1`), UAC `requireAdministrator` manifest, PerMonitorV2 DPI aware.
- **Full Rollback (`backup_latest.json` + Restore Point)**:
  - Creates a Windows System Restore Point before applying changes (when enabled).
  - Records original values for Registry keys (`HKLM` and interactive desktop user `HKU\<SID>` when elevated via a separate Admin UAC account), Service `StartMode`, Scheduled Tasks, active Power Scheme, and `fsutil` settings in `%ProgramData%\Win11Optimizer\backup_latest.json`.
  - Click **Ripristina Backup** (or run `--restore`) to revert them. *Note: removed Xbox Appx packages and deleted Temp files are not restored by JSON.*
- **Hardware-aware defaults (`--safe`)**:
  - **Power & CPU**: activates *Ultimate Performance* (fallback *High Performance*), AC `PROCTHROTTLEMIN = 5%` with `PERFEPP = 0` & aggressive boost (instant Speed Shift ramp without locking idle at 100%), DC `5%` / `EPP = 20` on laptops, `PowerThrottlingOff = 1`, `Win32PrioritySeparation = 38`, `DisablePagingExecutive = 1` (only if RAM >= 8 GB).
  - **Storage & NTFS**: `DisableLastAccess = 1`, `MemoryUsage = 2` (only if RAM >= 8 GB), verifies TRIM + runs `ReTrim` and disables legacy HDD Free-Fall service (`DellFFDPWmiService`) only on SSDs.
  - **Safe Services**: disables `DiagTrack`, `dmwappushservice`, `InventorySvc`, `MapsBroker`, `RetailDemo`, `RemoteRegistry`, `Fax`, `WMPNetworkSvc`, `WerSvc`; sets `TrkWks`, `PcaSvc`, `DusmSvc`, `WpnService`, `WbioSrvc`, `DoSvc` (and `SysMain` on SSDs only) to Manual.
  - **UI & Privacy**: `SystemResponsiveness = 10`, `NetworkThrottlingIndex = 0xFFFFFFFF`, `MenuShowDelay = 0`, `StartupDelayInMSec = 0`, `LaunchTo = 1` (This PC), disables heavy transparency/animations while keeping `FontSmoothing = 2`, disables GameDVR, Edge Startup Boost/Background, Delivery Optimization P2P, Copilot, ContentDeliveryManager suggestions, and sets `AllowTelemetry = 0` *(Note: on Home/Pro editions, Windows treats `0` the same as `1` / Required)*.
  - **19 Disabled Scheduled Tasks**: `Application Experience` (`MareBackup`, `Microsoft Compatibility Appraiser Exp`, `Microsoft Compatibility Appraiser`, `PcaPatchDbTask`, `SdbinstMergeDbTask`, `StartupAppTask`), `Autochk\Proxy`, `Customer Experience Improvement Program` (`Consolidator`, `UsbCeip`), `DiskDiagnosticDataCollector`, `Feedback\Siuf` (`DmClient`, `DmClientOnScenarioDownload`), `MapsToastTask`, `RetailDemo\CleanupOfflineContent`, `SustainabilityTelemetry`, `Maintenance\WinSAT`, `Power Efficiency Diagnostics\AnalyzeSystem`, `MemoryDiagnostic` (`AutomaticOfflineMemoryDiagnostic`, `ProcessMemoryDiagnosticEvents`).
- **Opt-in / Aggressive options** (unchecked by default in `--safe`):
  - `--disable-8dot3`: disables legacy NTFS 8.3 short names (can affect old installers).
  - `--disable-cdp-dps`: sets `CDPSvc` (Nearby Sharing / Phone Link) and `DPS` (Troubleshooters) to Manual.
  - `--hide-search`: hides taskbar search box (`SearchboxTaskbarMode = 0`).
  - `--xbox`: removes `*Xbox*` / `*GamingApp*` Appx & provisioned packages and disables Xbox services (breaks Game Pass / Game Bar).
  - `--disable-wsearch`: disables Windows Search indexing (`WSearch`).
  - `--smartscreen`: disables Windows SmartScreen policies.
  - `--dism`: runs `DISM /Online /Cleanup-Image /StartComponentCleanup` (without `/ResetBase`).

## Usage

Download `Win11Optimizer.exe` and `Win11Optimizer.exe.config` from **GitHub Releases** and verify the `.sha256` hash:

```powershell
Get-FileHash .\Win11Optimizer.exe -Algorithm SHA256
```

- **GUI**: double-click `Win11Optimizer.exe`
- **CLI**:
```powershell
.\Win11Optimizer.exe --help
.\Win11Optimizer.exe --dry-run --all
.\Win11Optimizer.exe --safe
.\Win11Optimizer.exe --aggressive
.\Win11Optimizer.exe --restore
.\Win11Optimizer.exe --self-test
```

## Build from Source

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

---

## Italiano (Sintesi)

Utility Windows 11 (x64, .NET Framework 4.8 integrato) con calibrazione automatica su SSD/HDD, RAM e batteria, punto di ripristino Windows + backup JSON locale (`%ProgramData%\Win11Optimizer\backup_latest.json`) con pulsante **Ripristina Backup** / `--restore`, profili **Sicuro** (`--safe`) e **Aggressivo** (`--aggressive`), modalità simulazione `--dry-run`, test unitari integrati (`--self-test`) e compilazione verificabile tramite GitHub Actions.
