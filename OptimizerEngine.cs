using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Win11Optimizer
{
    public sealed class OptimizationOptions
    {
        public bool CreateRestorePoint { get; set; }
        public bool PowerAndCpu { get; set; }
        public bool StorageAndNtfs { get; set; }
        public bool ServicesStreamline { get; set; }
        public bool DisableWindowsSearch { get; set; }
        public bool UiAndResponsiveness { get; set; }
        public bool PrivacyBackgroundAndTasks { get; set; }
        public bool RemoveXbox { get; set; }
        public bool DisableSmartScreen { get; set; }
        public bool CleanTempAndDns { get; set; }
        public bool RunDismCleanup { get; set; }
        public bool RestartExplorer { get; set; }
        public bool DryRun { get; set; }

        public OptimizationOptions()
        {
            CreateRestorePoint = true;
            PowerAndCpu = true;
            StorageAndNtfs = true;
            ServicesStreamline = true;
            UiAndResponsiveness = true;
            PrivacyBackgroundAndTasks = true;
            RemoveXbox = true;
            CleanTempAndDns = true;
            RestartExplorer = true;
        }
    }

    public sealed class OptimizerEngine
    {
        private readonly HardwareProfile _hw;
        private readonly Action<string> _log;
        private readonly Action<int> _progress;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, uint pvParam, uint fWinIni);

        public OptimizerEngine(HardwareProfile hw, Action<string> log, Action<int> progress)
        {
            _hw = hw;
            _log = log ?? (_ => { });
            _progress = progress ?? (_ => { });
        }

        public void Run(OptimizationOptions opt)
        {
            if (!_hw.IsAdmin && !opt.DryRun)
            {
                throw new InvalidOperationException("Privilegi di Amministratore richiesti per applicare le modifiche.");
            }

            var steps = new List<Tuple<string, Action>> ();
            if (opt.CreateRestorePoint) steps.Add(Tuple.Create("Punto di ripristino", (Action)(() => CreateRestorePoint(opt.DryRun))));
            if (opt.PowerAndCpu) steps.Add(Tuple.Create("Energia, CPU e Kernel", (Action)(() => ApplyPowerAndCpu(opt.DryRun))));
            if (opt.StorageAndNtfs) steps.Add(Tuple.Create("Storage NTFS e SSD", (Action)(() => ApplyStorageAndNtfs(opt.DryRun))));
            if (opt.ServicesStreamline) steps.Add(Tuple.Create("Snellimento Servizi", (Action)(() => ApplyServicesStreamline(opt.DryRun, opt.DisableWindowsSearch))));
            if (opt.UiAndResponsiveness) steps.Add(Tuple.Create("UI, Multimedia, GameDVR e Taskbar", (Action)(() => ApplyUiAndResponsiveness(opt.DryRun))));
            if (opt.PrivacyBackgroundAndTasks) steps.Add(Tuple.Create("Background, Edge, Telemetria e Task", (Action)(() => ApplyPrivacyBackgroundAndTasks(opt.DryRun))));
            if (opt.RemoveXbox) steps.Add(Tuple.Create("Rimozione Xbox", (Action)(() => ApplyRemoveXbox(opt.DryRun))));
            if (opt.DisableSmartScreen) steps.Add(Tuple.Create("Disabilitazione SmartScreen", (Action)(() => ApplyDisableSmartScreen(opt.DryRun))));
            if (opt.CleanTempAndDns) steps.Add(Tuple.Create("Pulizia Temp, DNS e Windows.old", (Action)(() => ApplyTempAndDnsCleanup(opt.DryRun))));
            if (opt.RunDismCleanup) steps.Add(Tuple.Create("Pulizia DISM WinSxS", (Action)(() => ApplyDismCleanup(opt.DryRun))));
            if (opt.RestartExplorer) steps.Add(Tuple.Create("Riavvio Explorer", (Action)(() => RestartExplorerProcess(opt.DryRun))));

            if (steps.Count == 0)
            {
                Log("Nessun modulo selezionato.");
                _progress(100);
                return;
            }

            Log(opt.DryRun
                ? "=== AVVIO SIMULAZIONE (DRY-RUN: nessuna modifica al sistema) ==="
                : "=== AVVIO OTTIMIZZAZIONE WINDOWS 11 ===");

            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                Log(string.Format("[{0}/{1}] {2}...", i + 1, steps.Count, step.Item1));
                try
                {
                    step.Item2();
                }
                catch (Exception ex)
                {
                    Log("  ! Avviso in '" + step.Item1 + "': " + ex.Message);
                }
                int pct = (int)Math.Round(((i + 1) * 100.0) / steps.Count);
                _progress(pct);
            }

            Log(opt.DryRun
                ? "=== SIMULAZIONE COMPLETATA ==="
                : "=== COMPLETATO! Riavvia il PC per applicare al 100% le modifiche di kernel, NTFS e servizi. ===");
        }

        private void CreateRestorePoint(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] Creazione punto di ripristino 'Win11Optimizer Backup'");
                return;
            }
            RunPowerShell("Enable-ComputerRestore -Drive '" + _hw.SystemDrive + "\\' -ErrorAction SilentlyContinue; " +
                          "Checkpoint-Computer -Description 'Win11Optimizer Backup' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction SilentlyContinue", 60000);
            Log("  Punto di ripristino creato (se System Restore è abilitato/disponibile).");
        }

        private void ApplyPowerAndCpu(bool dryRun)
        {
            string ultimateSrc = "e9a42b02-d5df-448d-aa00-03f14749eb61";
            string highPerfSrc = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

            if (dryRun)
            {
                Log("  [DRY-RUN] Attivazione piano Prestazioni eccellenti + tuning AC/DC CPU/PCIe/Disk");
                Log("  [DRY-RUN] PowerThrottlingOff = 1, Win32PrioritySeparation = 38");
                if (_hw.RamGb >= 7.5) Log("  [DRY-RUN] DisablePagingExecutive = 1 (RAM >= 8 GB)");
                return;
            }

            string existingList = RunCmdCapture("powercfg", "/list");
            string schemeGuid = FindPowerSchemeGuid(existingList, "Prestazioni eccellenti")
                             ?? FindPowerSchemeGuid(existingList, "Ultimate Performance");

            if (schemeGuid == null)
            {
                string dupOut = RunCmdCapture("powercfg", "-duplicatescheme " + ultimateSrc);
                schemeGuid = ExtractFirstGuid(dupOut);
                if (schemeGuid == null)
                {
                    string dupHp = RunCmdCapture("powercfg", "-duplicatescheme " + highPerfSrc);
                    schemeGuid = ExtractFirstGuid(dupHp) ?? highPerfSrc;
                }
            }

            RunCmd("powercfg", "/setactive " + schemeGuid);

            // AC (Plugged in): maximum responsiveness
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMIN 100");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMAX 100");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR 36687f9e-e3a5-4dbf-b1dc-15eb381c6863 0");   // PERFEPP = 0
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR be337238-0d82-4146-a960-4f3749d470c7 2");   // PERFBOOSTMODE = Aggressive
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR CPMINCORES 100");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PCIEXPRESS ee12f906-d277-404b-b6da-e5fa1a576df5 0"); // ASPM Off
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_DISK 6738e2c4-e8a5-4a42-b16a-e040e769756e 0");       // Disk idle 0

            // DC (Battery if laptop, else max)
            int dcMin = _hw.HasBattery ? 5 : 100;
            int dcEpp = _hw.HasBattery ? 20 : 0;
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMIN " + dcMin);
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMAX 100");
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR 36687f9e-e3a5-4dbf-b1dc-15eb381c6863 " + dcEpp);
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR be337238-0d82-4146-a960-4f3749d470c7 2");
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR CPMINCORES 100");

            RunCmd("powercfg", "/setactive " + schemeGuid);
            Log("  Piano energetico attivo: " + schemeGuid + " (AC=100%, DC min=" + dcMin + "%)");

            SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1);
            SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38);

            if (_hw.RamGb >= 7.5)
            {
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 1);
                Log("  RAM >= 8 GB rilevata: DisablePagingExecutive = 1 applicato.");
            }
            else
            {
                Log("  RAM < 8 GB: DisablePagingExecutive lasciato al valore predefinito.");
            }
        }

        private void ApplyStorageAndNtfs(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] fsutil DisableLastAccess=1, Disable8dot3=1" + (_hw.RamGb >= 7.5 ? ", MemoryUsage=2" : ""));
                if (_hw.IsSystemDriveSsd) Log("  [DRY-RUN] SSD rilevato: ReTrim + disabilitazione eventuale DellFFDPWmiService");
                return;
            }

            RunCmd("fsutil", "behavior set disablelastaccess 1");
            RunCmd("fsutil", "behavior set disable8dot3 1");
            if (_hw.RamGb >= 7.5)
            {
                RunCmd("fsutil", "behavior set memoryusage 2");
            }

            if (_hw.IsSystemDriveSsd)
            {
                RunCmd("fsutil", "behavior set disabledeletenotify 0");
                string driveLetter = _hw.SystemDrive.TrimEnd(':');
                RunPowerShell("Optimize-Volume -DriveLetter '" + driveLetter + "' -ReTrim -ErrorAction SilentlyContinue", 120000);
                Log("  TRIM verificato ed eseguito su " + _hw.SystemDrive);

                DisableService("DellFFDPWmiService");
            }
            else
            {
                Log("  Disco di sistema HDD rilevato: ReTrim e rimozione protezione caduta saltati.");
            }
        }

        private void ApplyServicesStreamline(bool dryRun, bool disableWSearch)
        {
            string[] toDisable =
            {
                "DiagTrack", "dmwappushservice", "InventorySvc", "MapsBroker",
                "RetailDemo", "RemoteRegistry", "Fax", "WMPNetworkSvc", "WerSvc"
            };

            var toManual = new List<string>
            {
                "TrkWks", "PcaSvc", "DPS", "DusmSvc", "CDPSvc", "WpnService", "WbioSrvc", "DoSvc"
            };
            if (_hw.IsSystemDriveSsd)
            {
                toManual.Insert(0, "SysMain");
            }

            if (dryRun)
            {
                Log("  [DRY-RUN] Disabilitazione servizi: " + string.Join(", ", toDisable) + (disableWSearch ? ", WSearch" : ""));
                Log("  [DRY-RUN] Impostazione su Manuale e arresto: " + string.Join(", ", toManual));
                return;
            }

            foreach (string s in toDisable) DisableService(s);
            if (disableWSearch) DisableService("WSearch");
            foreach (string s in toManual) SetServiceManualAndStop(s);
        }

        private void ApplyUiAndResponsiveness(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] MMCSS (SystemResponsiveness=10, NetworkThrottlingIndex=0xFFFFFFFF), MenuShowDelay=0, trasparenze/animazioni off, GameDVR=0, SearchboxTaskbarMode=0");
                return;
            }

            const string mm = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
            SetRegDword(RegistryHive.LocalMachine, mm, "SystemResponsiveness", 10);
            SetRegDword(RegistryHive.LocalMachine, mm, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF));

            const string mmGames = mm + @"\Tasks\Games";
            SetRegDword(RegistryHive.LocalMachine, mmGames, "GPU Priority", 8);
            SetRegDword(RegistryHive.LocalMachine, mmGames, "Priority", 6);
            SetRegString(RegistryHive.LocalMachine, mmGames, "Scheduling Category", "High");
            SetRegString(RegistryHive.LocalMachine, mmGames, "SFIO Priority", "High");

            const string desk = @"Control Panel\Desktop";
            SetRegString(RegistryHive.CurrentUser, desk, "MenuShowDelay", "0");
            SetRegString(RegistryHive.CurrentUser, desk, "AutoEndTasks", "1");
            SetRegString(RegistryHive.CurrentUser, desk, "HungAppTimeout", "1000");
            SetRegString(RegistryHive.CurrentUser, desk, "WaitToKillAppTimeout", "2000");
            SetRegString(RegistryHive.CurrentUser, desk, "FontSmoothing", "2");
            SetRegBinary(RegistryHive.CurrentUser, desk, "UserPreferencesMask", new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 });
            SetRegString(RegistryHive.CurrentUser, desk + @"\WindowMetrics", "MinAnimate", "0");
            SetRegString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "0");

            SetRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", "2000");

            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3);
            const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            SetRegDword(RegistryHive.CurrentUser, adv, "TaskbarAnimations", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "ListviewAlphaSelect", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "ListviewShadow", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "IconsOnly", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "LaunchTo", 1);
            SetRegDword(RegistryHive.CurrentUser, adv, "Start_TrackProgs", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "Start_TrackDocs", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "ShowSyncProviderNotifications", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "TaskbarDa", 0);
            SetRegDword(RegistryHive.CurrentUser, adv, "TaskbarMn", 0);

            const string serialize = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";
            SetRegDword(RegistryHive.CurrentUser, serialize, "StartupDelayInMSec", 0);
            SetRegDword(RegistryHive.CurrentUser, serialize, "WaitforIdleState", 0);

            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0);

            // Keep Taskbar Search Box hidden and web search off
            const string searchKey = @"Software\Microsoft\Windows\CurrentVersion\Search";
            SetRegDword(RegistryHive.CurrentUser, searchKey, "SearchboxTaskbarMode", 0);
            SetRegDword(RegistryHive.CurrentUser, searchKey, "BingSearchEnabled", 0);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);

            // GameDVR & GameMode
            SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0);

            // Live parameter broadcast
            SystemParametersInfo(0x006B, 0, 0, 3);
            SystemParametersInfo(0x103F, 0, 0, 3);
            SystemParametersInfo(0x1043, 0, 0, 3);
            Log("  UI, MMCSS, GameDVR e SearchboxTaskbarMode=0 applicati.");
        }

        private void ApplyPrivacyBackgroundAndTasks(bool dryRun)
        {
            string[] tasks =
            {
                @"\Microsoft\Windows\Application Experience\MareBackup",
                @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp",
                @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
                @"\Microsoft\Windows\Application Experience\PcaPatchDbTask",
                @"\Microsoft\Windows\Application Experience\SdbinstMergeDbTask",
                @"\Microsoft\Windows\Application Experience\StartupAppTask",
                @"\Microsoft\Windows\Autochk\Proxy",
                @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
                @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
                @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector",
                @"\Microsoft\Windows\Feedback\Siuf\DmClient",
                @"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload",
                @"\Microsoft\Windows\Maps\MapsToastTask",
                @"\Microsoft\Windows\RetailDemo\CleanupOfflineContent",
                @"\Microsoft\Windows\Sustainability\SustainabilityTelemetry",
                @"\Microsoft\Windows\Maintenance\WinSAT",
                @"\Microsoft\Windows\Power Efficiency Diagnostics\AnalyzeSystem",
                @"\Microsoft\Windows\MemoryDiagnostic\AutomaticOfflineMemoryDiagnostic",
                @"\Microsoft\Windows\MemoryDiagnostic\ProcessMemoryDiagnosticEvents"
            };

            if (dryRun)
            {
                Log("  [DRY-RUN] Blocco app background, Edge Boost, Delivery Optimization P2P, Telemetria, Copilot e " + tasks.Length + " task pianificati.");
                return;
            }

            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1);
            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2);

            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);

            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0);
            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);

            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);

            const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
            string[] cdmNames =
            {
                "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled",
                "SubscribedContent-338393Enabled", "SubscribedContent-353694Enabled",
                "SubscribedContent-353696Enabled", "SilentInstalledAppsEnabled",
                "SystemPaneSuggestionsEnabled", "SoftLandingEnabled", "RotatingLockScreenEnabled"
            };
            foreach (string name in cdmNames)
            {
                SetRegDword(RegistryHive.CurrentUser, cdm, name, 0);
            }

            int disabledCount = 0;
            foreach (string tn in tasks)
            {
                int exit = RunCmdExitCode("schtasks", "/Change /TN \"" + tn + "\" /Disable");
                if (exit == 0) disabledCount++;
            }
            Log("  Policy privacy/Edge/Copilot applicate; task pianificati disabilitati: " + disabledCount + ".");
        }

        private void ApplyRemoveXbox(bool dryRun)
        {
            string[] xboxSvcs = { "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc" };
            if (dryRun)
            {
                Log("  [DRY-RUN] Rimozione pacchetti Appx/Provisioned *Xbox* e *GamingApp* + disabilitazione servizi Xbox.");
                return;
            }

            RunPowerShell(
                "Get-AppxPackage -AllUsers *Xbox* | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                "Get-AppxPackage -AllUsers *GamingApp* | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                "Get-AppxProvisionedPackage -Online | Where-Object { $_.PackageName -like '*Xbox*' -or $_.PackageName -like '*GamingApp*' } | " +
                "Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null",
                120000);

            foreach (string s in xboxSvcs) DisableService(s);
            Log("  Pacchetti Xbox rimossi (eccetto componenti di sistema protetti) e servizi Xbox disabilitati.");
        }

        private void ApplyDisableSmartScreen(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] Disabilitazione SmartScreen (Sistema, Explorer, Edge, AppHost)");
                return;
            }

            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 0);
            SetRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Off");
            SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "SmartScreenEnabled", 0);
            SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation", 0);
            Log("  Windows SmartScreen disabilitato tramite policy.");
        }

        private void ApplyTempAndDnsCleanup(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] Pulizia %TEMP%, Windows\\Temp, SoftwareDistribution\\Download, Windows.old vuota e flush DNS.");
                return;
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] dirs =
            {
                Path.GetTempPath(),
                Path.Combine(winDir, "Temp"),
                Path.Combine(winDir, @"SoftwareDistribution\Download")
            };

            long freedBytes = 0;
            foreach (string dir in dirs)
            {
                freedBytes += CleanDirectoryContents(dir);
            }

            string winOld = Path.Combine(_hw.SystemDrive + "\\", "Windows.old");
            if (Directory.Exists(winOld))
            {
                try
                {
                    if (Directory.GetFileSystemEntries(winOld).Length == 0)
                    {
                        Directory.Delete(winOld, false);
                        Log("  Rimossa cartella vuota: " + winOld);
                    }
                }
                catch { }
            }

            RunCmd("ipconfig", "/flushdns");
            Log("  Cache temporanee pulite (~" + Math.Round(freedBytes / (1024.0 * 1024.0), 2) + " MB) e DNS svuotato.");
        }

        private void ApplyDismCleanup(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] DISM /Online /Cleanup-Image /StartComponentCleanup");
                return;
            }
            Log("  Esecuzione DISM StartComponentCleanup (può richiedere alcuni minuti)...");
            int code = RunCmdExitCode("DISM.exe", "/Online /Cleanup-Image /StartComponentCleanup", 600000);
            Log("  DISM completato (exit code " + code + ").");
        }

        private void RestartExplorerProcess(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] Riavvio explorer.exe");
                return;
            }
            foreach (var p in Process.GetProcessesByName("explorer"))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
            Thread.Sleep(600);
            if (Process.GetProcessesByName("explorer").Length == 0)
            {
                Process.Start("explorer.exe");
            }
            Log("  explorer.exe riavviato.");
        }

        // --- Shared Helpers ---

        private void DisableService(string serviceName)
        {
            StopServiceSafe(serviceName);
            int code = RunCmdExitCode("sc.exe", "config \"" + serviceName + "\" start= disabled");
            if (code == 0) Log("  Servizio disabilitato: " + serviceName);
        }

        private void SetServiceManualAndStop(string serviceName)
        {
            StopServiceSafe(serviceName);
            int code = RunCmdExitCode("sc.exe", "config \"" + serviceName + "\" start= demand");
            if (code == 0) Log("  Servizio impostato su Manuale: " + serviceName);
        }

        private void StopServiceSafe(string serviceName)
        {
            try
            {
                using (var sc = new ServiceController(serviceName))
                {
                    if (sc.Status == ServiceControllerStatus.Running || sc.Status == ServiceControllerStatus.StartPending)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
                    }
                }
            }
            catch { }
        }

        private static void SetRegDword(RegistryHive hive, string subKey, string name, int value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.DWord);
        }

        private static void SetRegString(RegistryHive hive, string subKey, string name, string value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.String);
        }

        private static void SetRegBinary(RegistryHive hive, string subKey, string name, byte[] value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.Binary);
        }

        private static void SetRegValue(RegistryHive hive, string subKey, string name, object value, RegistryValueKind kind)
        {
            using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (var key = baseKey.CreateSubKey(subKey, RegistryKeyPermissionCheck.ReadWriteSubTree))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("Impossibile aprire o creare la chiave: " + subKey);
                }
                key.SetValue(name, value, kind);
            }
        }

        private static long CleanDirectoryContents(string path)
        {
            long freed = 0;
            if (!Directory.Exists(path)) return 0;

            string[] files = new string[0];
            try { files = Directory.GetFiles(path); } catch { }
            foreach (string file in files)
            {
                try
                {
                    var fi = new FileInfo(file);
                    long len = fi.Length;
                    fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    freed += len;
                }
                catch { }
            }

            string[] dirs = new string[0];
            try { dirs = Directory.GetDirectories(path); } catch { }
            foreach (string sub in dirs)
            {
                freed += CleanDirectoryContents(sub);
                try { Directory.Delete(sub, false); } catch { }
            }
            return freed;
        }

        private static string FindPowerSchemeGuid(string listOutput, string namePart)
        {
            foreach (string line in listOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string g = ExtractFirstGuid(line);
                    if (g != null) return g;
                }
            }
            return null;
        }

        private static string ExtractFirstGuid(string text)
        {
            var m = Regex.Match(text ?? "", @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value : null;
        }

        private static void RunPowerShell(string command, int timeoutMs)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            RunCmdExitCode("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded, timeoutMs);
        }

        private static void RunCmd(string fileName, string args, int timeoutMs = 30000)
        {
            RunCmdExitCode(fileName, args, timeoutMs);
        }

        private static int RunCmdExitCode(string fileName, string args, int timeoutMs = 30000)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(psi))
            {
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    return -1;
                }
                return proc.ExitCode;
            }
        }

        private static string RunCmdCapture(string fileName, string args, int timeoutMs = 30000)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var proc = Process.Start(psi))
            {
                var sb = new StringBuilder();
                proc.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                }
                else
                {
                    proc.WaitForExit();
                }
                return sb.ToString();
            }
        }

        private void Log(string msg)
        {
            _log(string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg));
        }
    }
}
