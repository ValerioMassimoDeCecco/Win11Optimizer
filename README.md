# Win11Optimizer

Applicazione standalone per Windows 11 (x64, .NET Framework 4.8 integrato in Windows) che replica in modo sicuro e modulare tutte le ottimizzazioni eseguite in questa sessione, adattandosi automaticamente all'hardware rilevato (SSD vs HDD, RAM >= 8 GB, presenza batteria/portatile).

## Utilizzo su un altro PC Windows 11

Copia semplicemente `Win11Optimizer.exe` (e opzionalmente `Win11Optimizer.exe.config`) sul nuovo PC Windows 11 e fai doppio clic: l'app richiede automaticamente i privilegi di **Amministratore** (UAC) e apre l'interfaccia grafica.

### Moduli inclusi
- **Energia, CPU e Kernel**: attiva il profilo *Prestazioni eccellenti* (con fallback a *Prestazioni elevate*), configura AC (100% min/max, EPP 0, Boost aggressivo, unparking core, PCIe ASPM off) e DC (5% min su portatili a batteria), `PowerThrottlingOff = 1`, `Win32PrioritySeparation = 38`, `DisablePagingExecutive = 1` (se RAM >= 8 GB).
- **Storage NTFS & SSD**: `DisableLastAccess = 1`, `Disable8dot3 = 1`, `MemoryUsage = 2` (se RAM >= 8 GB); su SSD verifica TRIM, esegue `ReTrim` e disabilita eventuale `DellFFDPWmiService`.
- **Snellimento Servizi**: disabilita servizi inutili/telemetria (`DiagTrack`, `dmwappushservice`, `InventorySvc`, `MapsBroker`, `RetailDemo`, `RemoteRegistry`, `Fax`, `WMPNetworkSvc`, `WerSvc`) e imposta su `Manual` arrestandoli (`TrkWks`, `PcaSvc`, `DPS`, `DusmSvc`, `CDPSvc`, `WpnService`, `WbioSrvc`, `DoSvc`, più `SysMain` solo su SSD).
- **UI, Multimedia, GameDVR & Taskbar**: `SystemResponsiveness = 10`, `NetworkThrottlingIndex = 0xFFFFFFFF`, `MenuShowDelay = 0`, `StartupDelayInMSec = 0`, `LaunchTo = 1` (Questo PC), trasparenze/animazioni pesanti off mantenendo `FontSmoothing = 2`, GameDVR off, `SearchboxTaskbarMode = 0` (nasconde la casella di ricerca dalla taskbar).
- **Privacy, Edge, Telemetria & Attività Pianificate**: app in background off, Edge Startup Boost e Background Mode off, Delivery Optimization P2P off, Copilot off, `AllowTelemetry = 0`, disabilitazione di 19 task pianificati diagnostici/telemetria.
- **Rimozione Xbox**: rimozione pacchetti Appx/Provisioned `*Xbox*` e `*GamingApp*` + disabilitazione servizi Xbox (`XblAuthManager`, `XblGameSave`, `XboxNetApiSvc`, `XboxGipSvc`).
- **Pulizia Temp, DNS & Windows.old**: pulizia `%TEMP%`, `Windows\Temp`, `SoftwareDistribution\Download`, eventuale `Windows.old` vuota e `ipconfig /flushdns`.
- **Opzionali**: disabilitazione *Windows SmartScreen*, disabilitazione *WSearch*, pulizia *DISM WinSxS*.

### Modalità riga di comando (CLI)
```powershell
.\Win11Optimizer.exe --help
.\Win11Optimizer.exe --dry-run --all
.\Win11Optimizer.exe --safe
.\Win11Optimizer.exe --all
```

### Compilazione da sorgente
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
