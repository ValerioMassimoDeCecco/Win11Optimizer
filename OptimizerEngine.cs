using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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
        public bool Disable8Dot3 { get; set; }
        public bool ServicesStreamline { get; set; }
        public bool DisableConnectedAndDiagServices { get; set; }
        public bool DisableWindowsSearch { get; set; }
        public bool UiAndResponsiveness { get; set; }
        public bool HideTaskbarSearchBox { get; set; }
        public bool PrivacyBackgroundAndTasks { get; set; }
        public bool RemoveXbox { get; set; }
        public bool DisableSmartScreen { get; set; }
        public bool CleanTempAndDns { get; set; }
        public bool RunDismCleanup { get; set; }
        public bool RestartExplorer { get; set; }
        public bool DryRun { get; set; }

        public OptimizationOptions()
        {
            // Safe defaults: no UX preferences, SmartScreen, Xbox removal, or 8.3/CDP/DPS changes unless opted-in
            CreateRestorePoint = true;
            PowerAndCpu = true;
            StorageAndNtfs = true;
            ServicesStreamline = true;
            UiAndResponsiveness = true;
            PrivacyBackgroundAndTasks = true;
            CleanTempAndDns = true;
            RestartExplorer = true;
        }
    }

    [DataContract]
    public sealed class BackupManifest
    {
        [DataMember] public string CreatedAtUtc { get; set; }
        [DataMember] public string ActivePowerSchemeGuid { get; set; }
        [DataMember] public int? FsutilDisableLastAccess { get; set; }
        [DataMember] public int? FsutilDisable8Dot3 { get; set; }
        [DataMember] public int? FsutilMemoryUsage { get; set; }
        [DataMember] public List<RegBackupEntry> Registry { get; set; }
        [DataMember] public List<ServiceBackupEntry> Services { get; set; }
        [DataMember] public List<string> DisabledTasks { get; set; }

        public BackupManifest()
        {
            Registry = new List<RegBackupEntry>();
            Services = new List<ServiceBackupEntry>();
            DisabledTasks = new List<string>();
        }
    }

    [DataContract]
    public sealed class RegBackupEntry
    {
        [DataMember] public string Hive { get; set; }
        [DataMember] public string SubKey { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public bool Existed { get; set; }
        [DataMember] public string Kind { get; set; }
        [DataMember] public string ValueData { get; set; }
    }

    [DataContract]
    public sealed class ServiceBackupEntry
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string StartMode { get; set; }
    }

    public sealed class OptimizerEngine
    {
        public static readonly string DefaultBackupPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Win11Optimizer\backup_latest.json");

        private readonly HardwareProfile _hw;
        private readonly HardwareTuningPlan _plan;
        private readonly Action<string> _log;
        private readonly Action<int> _progress;
        private readonly HashSet<string> _recordedRegKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _recordedServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private BackupManifest _backup;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, uint pvParam, uint fWinIni);

        public OptimizerEngine(HardwareProfile hw, Action<string> log, Action<int> progress)
        {
            _hw = hw;
            _plan = HardwareProbe.DecideTuningPlan(hw.RamGb, hw.IsSystemDriveSsd, hw.HasBattery);
            _log = log ?? (_ => { });
            _progress = progress ?? (_ => { });
        }

        public static void ResolveRegistryTarget(RegistryHive requestedHive, string subKey, string interactiveUserSid, out RegistryHive effectiveHive, out string effectiveSubKey)
        {
            if (requestedHive == RegistryHive.CurrentUser && !string.IsNullOrEmpty(interactiveUserSid))
            {
                try
                {
                    using (var baseUsers = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64))
                    using (var userRoot = baseUsers.OpenSubKey(interactiveUserSid, false))
                    {
                        if (userRoot != null)
                        {
                            effectiveHive = RegistryHive.Users;
                            effectiveSubKey = interactiveUserSid + "\\" + subKey;
                            return;
                        }
                    }
                }
                catch { }
            }
            effectiveHive = requestedHive;
            effectiveSubKey = subKey;
        }

        public static string SerializeBackup(BackupManifest manifest)
        {
            var ser = new DataContractJsonSerializer(typeof(BackupManifest));
            using (var ms = new MemoryStream())
            {
                ser.WriteObject(ms, manifest);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static BackupManifest DeserializeBackup(string json)
        {
            var ser = new DataContractJsonSerializer(typeof(BackupManifest));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return (BackupManifest)ser.ReadObject(ms);
            }
        }

        public void Run(OptimizationOptions opt)
        {
            if (!_hw.IsAdmin && !opt.DryRun)
            {
                throw new InvalidOperationException("Privilegi di Amministratore richiesti per applicare le modifiche.");
            }

            if (!opt.DryRun)
            {
                _backup = File.Exists(DefaultBackupPath)
                    ? DeserializeBackup(File.ReadAllText(DefaultBackupPath, Encoding.UTF8))
                    : new BackupManifest { CreatedAtUtc = DateTime.UtcNow.ToString("o") };
                foreach (var r in _backup.Registry) _recordedRegKeys.Add(r.Hive + "|" + r.SubKey + "|" + r.Name);
                foreach (var s in _backup.Services) _recordedServices.Add(s.Name);
            }

            var steps = new List<Tuple<string, Action>>();
            if (opt.CreateRestorePoint) steps.Add(Tuple.Create("Punto di ripristino", (Action)(() => CreateRestorePoint(opt.DryRun))));
            if (opt.PowerAndCpu) steps.Add(Tuple.Create("Energia, CPU e Kernel", (Action)(() => ApplyPowerAndCpu(opt.DryRun))));
            if (opt.StorageAndNtfs) steps.Add(Tuple.Create("Storage NTFS e SSD", (Action)(() => ApplyStorageAndNtfs(opt.DryRun, opt.Disable8Dot3))));
            if (opt.ServicesStreamline) steps.Add(Tuple.Create("Snellimento Servizi", (Action)(() => ApplyServicesStreamline(opt.DryRun, opt.DisableConnectedAndDiagServices, opt.DisableWindowsSearch))));
            if (opt.UiAndResponsiveness || opt.HideTaskbarSearchBox) steps.Add(Tuple.Create("UI, Multimedia, GameDVR e Taskbar", (Action)(() => ApplyUiAndResponsiveness(opt.DryRun, opt.UiAndResponsiveness, opt.HideTaskbarSearchBox))));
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
                _progress((int)Math.Round(((i + 1) * 100.0) / steps.Count));
            }

            if (!opt.DryRun && _backup != null)
            {
                SaveBackup(_backup);
                Log("  Backup rollback salvato in: " + DefaultBackupPath);
            }

            Log(opt.DryRun
                ? "=== SIMULAZIONE COMPLETATA ==="
                : "=== COMPLETATO! Riavvia il PC per applicare al 100% le modifiche di kernel, NTFS e servizi. ===");
        }

        public void Restore(string backupPath, bool restartExplorer, bool dryRun)
        {
            if (!_hw.IsAdmin && !dryRun)
            {
                throw new InvalidOperationException("Privilegi di Amministratore richiesti per il ripristino.");
            }
            string path = string.IsNullOrEmpty(backupPath) ? DefaultBackupPath : backupPath;
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("File di backup non trovato: " + path);
            }

            BackupManifest manifest = DeserializeBackup(File.ReadAllText(path, Encoding.UTF8));
            Log((dryRun ? "[DRY-RUN] " : "") + "=== RIPRISTINO DA BACKUP (" + manifest.CreatedAtUtc + ") ===");
            _progress(0);

            int total = manifest.Registry.Count + manifest.Services.Count + manifest.DisabledTasks.Count + 2;
            int done = 0;

            foreach (var r in manifest.Registry)
            {
                if (!dryRun) RestoreRegEntry(r);
                done++;
                _progress((int)Math.Round(done * 100.0 / total));
            }
            Log("  Registro ripristinato (" + manifest.Registry.Count + " voci).");

            foreach (var s in manifest.Services)
            {
                if (!dryRun)
                {
                    string scStart = MapWmiStartModeToSc(s.StartMode);
                    int code = RunCmdExitCode("sc.exe", "config \"" + s.Name + "\" start= " + scStart);
                    if (code != 0 && code != 1060) Log("  ! sc config fallito su " + s.Name + " (exit " + code + ")");
                }
                done++;
                _progress((int)Math.Round(done * 100.0 / total));
            }
            Log("  Servizi ripristinati (" + manifest.Services.Count + ").");

            foreach (var tn in manifest.DisabledTasks)
            {
                if (!dryRun)
                {
                    int code = RunCmdExitCode("schtasks", "/Change /TN \"" + tn + "\" /Enable");
                    if (code != 0) Log("  ! Impossibile riabilitare task " + tn + " (exit " + code + ")");
                }
                done++;
                _progress((int)Math.Round(done * 100.0 / total));
            }
            Log("  Task pianificati riabilitati (" + manifest.DisabledTasks.Count + ").");

            if (!dryRun)
            {
                if (!string.IsNullOrEmpty(manifest.ActivePowerSchemeGuid))
                {
                    RunCmd("powercfg", "/setactive " + manifest.ActivePowerSchemeGuid);
                    Log("  Piano energetico ripristinato: " + manifest.ActivePowerSchemeGuid);
                }
                if (manifest.FsutilDisableLastAccess.HasValue) RunCmd("fsutil", "behavior set disablelastaccess " + manifest.FsutilDisableLastAccess.Value);
                if (manifest.FsutilDisable8Dot3.HasValue) RunCmd("fsutil", "behavior set disable8dot3 " + manifest.FsutilDisable8Dot3.Value);
                if (manifest.FsutilMemoryUsage.HasValue) RunCmd("fsutil", "behavior set memoryusage " + manifest.FsutilMemoryUsage.Value);

                SystemParametersInfo(0x006B, 400, 0, 3);
                if (restartExplorer) RestartExplorerProcess(false);
            }

            _progress(100);
            Log("=== RIPRISTINO COMPLETATO (nota: eventuali app Xbox rimosse o file temp eliminati non sono ripristinabili via JSON). ===");
        }

        private void CreateRestorePoint(bool dryRun)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] Creazione punto di ripristino 'Win11Optimizer Backup'");
                return;
            }
            int code = RunPowerShell(
                "Enable-ComputerRestore -Drive '" + _hw.SystemDrive + "\\' -ErrorAction SilentlyContinue; " +
                "Checkpoint-Computer -Description 'Win11Optimizer Backup' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop", 60000);
            Log(code == 0
                ? "  Punto di ripristino creato."
                : "  ! Punto di ripristino saltato (Windows limita a 1 ogni 24h o System Restore disattivo).");
        }

        private void ApplyPowerAndCpu(bool dryRun)
        {
            string ultimateSrc = "e9a42b02-d5df-448d-aa00-03f14749eb61";
            string highPerfSrc = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

            if (dryRun)
            {
                Log("  [DRY-RUN] Attivazione piano Prestazioni eccellenti (AC min=5%, EPP=0, Boost=2; DC min=" + _plan.DcProcessorMinPercent + "%, EPP=" + _plan.DcEpp + ")");
                Log("  [DRY-RUN] PowerThrottlingOff = 1, Win32PrioritySeparation = 38");
                if (_plan.EnablePagingExecutiveOff) Log("  [DRY-RUN] DisablePagingExecutive = 1 (RAM >= 8 GB)");
                return;
            }

            if (string.IsNullOrEmpty(_backup.ActivePowerSchemeGuid))
            {
                _backup.ActivePowerSchemeGuid = ExtractFirstGuid(RunCmdCapture("powercfg", "/getactivescheme"));
            }

            string existingList = RunCmdCapture("powercfg", "/list");
            string schemeGuid = FindPowerSchemeGuid(existingList, "Prestazioni eccellenti")
                             ?? FindPowerSchemeGuid(existingList, "Ultimate Performance");

            if (schemeGuid == null)
            {
                schemeGuid = ExtractFirstGuid(RunCmdCapture("powercfg", "-duplicatescheme " + ultimateSrc))
                          ?? ExtractFirstGuid(RunCmdCapture("powercfg", "-duplicatescheme " + highPerfSrc))
                          ?? highPerfSrc;
            }

            RunCmd("powercfg", "/setactive " + schemeGuid);

            // AC: EPP=0 + Aggressive boost gives instant clock ramp without locking idle at 100%
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMIN 5");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMAX 100");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR 36687f9e-e3a5-4dbf-b1dc-15eb381c6863 0");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR be337238-0d82-4146-a960-4f3749d470c7 2");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PROCESSOR CPMINCORES 100");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_PCIEXPRESS ee12f906-d277-404b-b6da-e5fa1a576df5 0");
            RunCmd("powercfg", "/setacvalueindex " + schemeGuid + " SUB_DISK 6738e2c4-e8a5-4a42-b16a-e040e769756e 0");

            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMIN " + _plan.DcProcessorMinPercent);
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR PROCTHROTTLEMAX 100");
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR 36687f9e-e3a5-4dbf-b1dc-15eb381c6863 " + _plan.DcEpp);
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR be337238-0d82-4146-a960-4f3749d470c7 2");
            RunCmd("powercfg", "/setdcvalueindex " + schemeGuid + " SUB_PROCESSOR CPMINCORES 100");

            RunCmd("powercfg", "/setactive " + schemeGuid);
            Log("  Piano energetico attivo: " + schemeGuid + " (AC min=5%/EPP=0, DC min=" + _plan.DcProcessorMinPercent + "%)");

            SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1);
            SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38);

            if (_plan.EnablePagingExecutiveOff)
            {
                SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 1);
                Log("  RAM >= 8 GB: DisablePagingExecutive = 1 applicato.");
            }
        }

        private void ApplyStorageAndNtfs(bool dryRun, bool disable8Dot3)
        {
            if (dryRun)
            {
                Log("  [DRY-RUN] fsutil DisableLastAccess=1" + (disable8Dot3 ? ", Disable8dot3=1" : "") + (_plan.EnableHighNtfsMemory ? ", MemoryUsage=2" : ""));
                if (_plan.DisableSysMainAndRunTrim) Log("  [DRY-RUN] SSD rilevato: ReTrim + disabilitazione eventuale protezione caduta HDD");
                return;
            }

            if (!_backup.FsutilDisableLastAccess.HasValue) _backup.FsutilDisableLastAccess = QueryFsutilInt("disablelastaccess");
            if (disable8Dot3 && !_backup.FsutilDisable8Dot3.HasValue) _backup.FsutilDisable8Dot3 = QueryFsutilInt("disable8dot3");
            if (_plan.EnableHighNtfsMemory && !_backup.FsutilMemoryUsage.HasValue) _backup.FsutilMemoryUsage = QueryFsutilInt("memoryusage");

            RunCmdLogged("fsutil", "behavior set disablelastaccess 1");
            if (disable8Dot3) RunCmdLogged("fsutil", "behavior set disable8dot3 1");
            if (_plan.EnableHighNtfsMemory) RunCmdLogged("fsutil", "behavior set memoryusage 2");

            if (_plan.DisableSysMainAndRunTrim)
            {
                RunCmdLogged("fsutil", "behavior set disabledeletenotify 0");
                string driveLetter = _hw.SystemDrive.TrimEnd(':');
                RunPowerShell("Optimize-Volume -DriveLetter '" + driveLetter + "' -ReTrim -ErrorAction SilentlyContinue", 120000);
                Log("  TRIM verificato ed eseguito su " + _hw.SystemDrive);
                DisableService("DellFFDPWmiService");
            }
            else
            {
                Log("  Disco HDD rilevato: ReTrim saltato.");
            }
        }

        private void ApplyServicesStreamline(bool dryRun, bool includeConnectedAndDiag, bool disableWSearch)
        {
            string[] toDisable =
            {
                "DiagTrack", "dmwappushservice", "InventorySvc", "MapsBroker",
                "RetailDemo", "RemoteRegistry", "Fax", "WMPNetworkSvc", "WerSvc"
            };

            var toManual = new List<string> { "TrkWks", "PcaSvc", "DusmSvc", "WpnService", "WbioSrvc", "DoSvc" };
            if (_plan.DisableSysMainAndRunTrim) toManual.Insert(0, "SysMain");
            if (includeConnectedAndDiag)
            {
                toManual.Add("DPS");
                toManual.Add("CDPSvc");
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

        private void ApplyUiAndResponsiveness(bool dryRun, bool applyUi, bool hideSearchBox)
        {
            if (dryRun)
            {
                if (applyUi) Log("  [DRY-RUN] MMCSS, MenuShowDelay=0, animazioni/trasparenze off, LaunchTo=1, GameDVR off");
                if (hideSearchBox) Log("  [DRY-RUN] SearchboxTaskbarMode=0 (nasconde casella di ricerca dalla taskbar)");
                return;
            }

            if (applyUi)
            {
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

                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);

                SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", 0);

                SystemParametersInfo(0x006B, 0, 0, 3);
                SystemParametersInfo(0x103F, 0, 0, 3);
                SystemParametersInfo(0x1043, 0, 0, 3);
                Log("  UI, MMCSS e GameDVR applicati.");
            }

            if (hideSearchBox)
            {
                SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0);
                Log("  Casella di ricerca taskbar nascosta (SearchboxTaskbarMode=0).");
            }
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
                if (exit == 0)
                {
                    disabledCount++;
                    if (!_backup.DisabledTasks.Contains(tn)) _backup.DisabledTasks.Add(tn);
                }
            }
            Log("  Policy privacy/Edge/Copilot applicate; task pianificati disabilitati: " + disabledCount + "/" + tasks.Length + ".");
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
            foreach (string dir in dirs) freedBytes += CleanDirectoryContents(dir);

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
            Log("  Esecuzione DISM StartComponentCleanup (senza /ResetBase, può richiedere alcuni minuti)...");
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
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
            Log("  explorer.exe riavviato.");
        }

        // --- Shared Helpers + Backup Recording ---

        private void DisableService(string serviceName)
        {
            RecordServiceBackup(serviceName);
            StopServiceSafe(serviceName);
            int code = RunCmdExitCode("sc.exe", "config \"" + serviceName + "\" start= disabled");
            if (code == 0) Log("  Servizio disabilitato: " + serviceName);
            else if (code != 1060) Log("  ! sc config disabled fallito su " + serviceName + " (exit " + code + ")");
        }

        private void SetServiceManualAndStop(string serviceName)
        {
            RecordServiceBackup(serviceName);
            StopServiceSafe(serviceName);
            int code = RunCmdExitCode("sc.exe", "config \"" + serviceName + "\" start= demand");
            if (code == 0) Log("  Servizio impostato su Manuale: " + serviceName);
            else if (code != 1060) Log("  ! sc config demand fallito su " + serviceName + " (exit " + code + ")");
        }

        private void RecordServiceBackup(string serviceName)
        {
            if (_backup == null || _recordedServices.Contains(serviceName)) return;
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT StartMode FROM Win32_Service WHERE Name = '" + serviceName.Replace("'", "''") + "'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string mode = Convert.ToString(obj["StartMode"]);
                        if (!string.IsNullOrEmpty(mode))
                        {
                            _backup.Services.Add(new ServiceBackupEntry { Name = serviceName, StartMode = mode });
                            _recordedServices.Add(serviceName);
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private static string MapWmiStartModeToSc(string startMode)
        {
            if (string.Equals(startMode, "Auto", StringComparison.OrdinalIgnoreCase)) return "auto";
            if (string.Equals(startMode, "Disabled", StringComparison.OrdinalIgnoreCase)) return "disabled";
            return "demand";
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

        private void SetRegDword(RegistryHive hive, string subKey, string name, int value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.DWord);
        }

        private void SetRegString(RegistryHive hive, string subKey, string name, string value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.String);
        }

        private void SetRegBinary(RegistryHive hive, string subKey, string name, byte[] value)
        {
            SetRegValue(hive, subKey, name, value, RegistryValueKind.Binary);
        }

        private void SetRegValue(RegistryHive requestedHive, string requestedSubKey, string name, object value, RegistryValueKind kind)
        {
            RegistryHive hive;
            string subKey;
            ResolveRegistryTarget(requestedHive, requestedSubKey, _hw.InteractiveUserSid, out hive, out subKey);

            using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (var key = baseKey.CreateSubKey(subKey, RegistryKeyPermissionCheck.ReadWriteSubTree))
            {
                if (key == null) throw new InvalidOperationException("Impossibile aprire o creare la chiave: " + subKey);

                RecordRegBackup(hive, subKey, name, key);
                key.SetValue(name, value, kind);
            }
        }

        private void RecordRegBackup(RegistryHive hive, string subKey, string name, RegistryKey key)
        {
            if (_backup == null) return;
            string id = hive + "|" + subKey + "|" + name;
            if (_recordedRegKeys.Contains(id)) return;
            _recordedRegKeys.Add(id);

            object existing = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (existing == null)
            {
                _backup.Registry.Add(new RegBackupEntry { Hive = hive.ToString(), SubKey = subKey, Name = name, Existed = false });
                return;
            }

            RegistryValueKind existingKind = key.GetValueKind(name);
            string encoded = existingKind == RegistryValueKind.Binary
                ? Convert.ToBase64String((byte[])existing)
                : Convert.ToString(existing);

            _backup.Registry.Add(new RegBackupEntry
            {
                Hive = hive.ToString(),
                SubKey = subKey,
                Name = name,
                Existed = true,
                Kind = existingKind.ToString(),
                ValueData = encoded
            });
        }

        private void RestoreRegEntry(RegBackupEntry entry)
        {
            RegistryHive hive = (RegistryHive)Enum.Parse(typeof(RegistryHive), entry.Hive, true);
            using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            {
                if (!entry.Existed)
                {
                    using (var key = baseKey.OpenSubKey(entry.SubKey, true))
                    {
                        if (key != null) key.DeleteValue(entry.Name, false);
                    }
                    return;
                }

                RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), entry.Kind, true);
                object val = entry.ValueData;
                if (kind == RegistryValueKind.Binary) val = Convert.FromBase64String(entry.ValueData ?? "");
                else if (kind == RegistryValueKind.DWord) val = int.Parse(entry.ValueData ?? "0");
                else if (kind == RegistryValueKind.QWord) val = long.Parse(entry.ValueData ?? "0");

                using (var key = baseKey.CreateSubKey(entry.SubKey, RegistryKeyPermissionCheck.ReadWriteSubTree))
                {
                    if (key != null) key.SetValue(entry.Name, val, kind);
                }
            }
        }

        private static void SaveBackup(BackupManifest manifest)
        {
            string dir = Path.GetDirectoryName(DefaultBackupPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(DefaultBackupPath, SerializeBackup(manifest), Encoding.UTF8);
        }

        private int? QueryFsutilInt(string settingName)
        {
            string outText = RunCmdCapture("fsutil", "behavior query " + settingName);
            var m = Regex.Match(outText, @"=\s*(\d+)");
            int val;
            return m.Success && int.TryParse(m.Groups[1].Value, out val) ? (int?)val : null;
        }

        private void RunCmdLogged(string fileName, string args)
        {
            int code = RunCmdExitCode(fileName, args);
            if (code != 0) Log("  ! Comando '" + fileName + " " + args + "' terminato con exit " + code);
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

        private static int RunPowerShell(string command, int timeoutMs)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            return RunCmdExitCode("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded, timeoutMs);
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
