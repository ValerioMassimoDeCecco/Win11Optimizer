using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Win11Optimizer
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (!Console.IsOutputRedirected) AttachConsole(-1);
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(HardwareProbe.Detect()));
            return 0;
        }

        private static int RunCli(string[] args)
        {
            var set = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);

            if (set.Contains("--help") || set.Contains("-h") || set.Contains("/?"))
            {
                PrintHelp();
                return 0;
            }

            if (set.Contains("--self-test"))
            {
                return SelfTest.Run();
            }

            HardwareProfile hw = HardwareProbe.Detect();
            Console.WriteLine("Win11Optimizer CLI v1.1.0");
            Console.WriteLine("OS: {0} (Build {1}) | {2}", hw.OsCaption, hw.OsBuild, hw.Model);
            Console.WriteLine("CPU: {0} ({1}C/{2}T) | RAM: {3:0.##} GB | System: {4} ({5}) | Battery: {6} | Admin: {7}",
                hw.CpuName, hw.Cores, hw.LogicalProcessors, hw.RamGb,
                hw.SystemDrive, hw.IsSystemDriveSsd ? "SSD" : "HDD", hw.HasBattery, hw.IsAdmin);

            bool dryRun = set.Contains("--dry-run");
            if (!hw.IsAdmin && !dryRun)
            {
                Console.Error.WriteLine("ERRORE: Privilegi di Amministratore richiesti (oppure usa --dry-run).");
                return 1;
            }

            var engine = new OptimizerEngine(hw, msg => Console.WriteLine(msg), pct => { });

            try
            {
                if (set.Contains("--restore"))
                {
                    engine.Restore(OptimizerEngine.DefaultBackupPath, !set.Contains("--no-restart-explorer"), dryRun);
                    return 0;
                }

                bool all = set.Contains("--all");
                bool aggressive = all || set.Contains("--aggressive");

                var opt = new OptimizationOptions
                {
                    CreateRestorePoint = !set.Contains("--no-restore-point"),
                    PowerAndCpu = true,
                    StorageAndNtfs = true,
                    Disable8Dot3 = aggressive || set.Contains("--disable-8dot3"),
                    ServicesStreamline = true,
                    DisableConnectedAndDiagServices = aggressive || set.Contains("--disable-cdp-dps"),
                    DisableWindowsSearch = aggressive || set.Contains("--disable-wsearch"),
                    UiAndResponsiveness = true,
                    HideTaskbarSearchBox = aggressive || set.Contains("--hide-search"),
                    PrivacyBackgroundAndTasks = true,
                    RemoveXbox = aggressive || set.Contains("--xbox"),
                    DisableSmartScreen = all || set.Contains("--smartscreen"),
                    CleanTempAndDns = true,
                    RunDismCleanup = all || set.Contains("--dism"),
                    RestartExplorer = !set.Contains("--no-restart-explorer"),
                    DryRun = dryRun
                };

                engine.Run(opt);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERRORE: " + ex.Message);
                return 2;
            }
        }

        private static void PrintHelp()
        {
            Console.WriteLine("Uso: Win11Optimizer.exe [opzioni]");
            Console.WriteLine("  (nessun argomento)     Avvia l'interfaccia grafica (GUI)");
            Console.WriteLine("  --safe                 Ottimizzazioni sicure (default: senza SmartScreen/Xbox/WSearch/8.3/Searchbox)");
            Console.WriteLine("  --aggressive           Include Xbox off, WSearch off, 8.3 off, CDPSvc/DPS Manuale, nascondi Searchbox");
            Console.WriteLine("  --all                  Tutto quanto sopra + SmartScreen off + DISM /StartComponentCleanup");
            Console.WriteLine("  --restore              Ripristina registro, servizi, piano energia, fsutil e task da backup_latest.json");
            Console.WriteLine("  --xbox                 Include rimozione pacchetti/servizi Xbox");
            Console.WriteLine("  --hide-search          Nasconde la casella di ricerca dalla taskbar");
            Console.WriteLine("  --disable-8dot3        Disabilita creazione nomi brevi NTFS 8.3");
            Console.WriteLine("  --disable-cdp-dps      Imposta su Manuale CDPSvc e DPS");
            Console.WriteLine("  --smartscreen          Disabilita Windows SmartScreen");
            Console.WriteLine("  --disable-wsearch      Disabilita indicizzazione WSearch");
            Console.WriteLine("  --dism                 Esegue DISM /StartComponentCleanup");
            Console.WriteLine("  --no-restore-point     Salta la creazione del punto di ripristino");
            Console.WriteLine("  --no-restart-explorer  Non riavvia explorer.exe al termine");
            Console.WriteLine("  --dry-run              Simula tutte le operazioni senza modificare il sistema");
            Console.WriteLine("  --self-test            Esegue i test unitari integrati");
            Console.WriteLine("  --help                 Mostra questo messaggio");
        }
    }
}
