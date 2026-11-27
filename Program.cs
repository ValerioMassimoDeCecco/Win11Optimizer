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
                if (!Console.IsOutputRedirected)
                {
                    AttachConsole(-1);
                }
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            HardwareProfile hw = HardwareProbe.Detect();
            Application.Run(new MainForm(hw));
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

            HardwareProfile hw = HardwareProbe.Detect();
            Console.WriteLine("Win11Optimizer CLI");
            Console.WriteLine("OS: {0} (Build {1}) | {2}", hw.OsCaption, hw.OsBuild, hw.Model);
            Console.WriteLine("CPU: {0} ({1}C/{2}T) | RAM: {3:0.##} GB | System: {4} ({5}) | Battery: {6} | Admin: {7}",
                hw.CpuName, hw.Cores, hw.LogicalProcessors, hw.RamGb,
                hw.SystemDrive, hw.IsSystemDriveSsd ? "SSD" : "HDD", hw.HasBattery, hw.IsAdmin);

            bool all = set.Contains("--all");
            var opt = new OptimizationOptions
            {
                CreateRestorePoint = !set.Contains("--no-restore-point"),
                PowerAndCpu = true,
                StorageAndNtfs = true,
                ServicesStreamline = true,
                DisableWindowsSearch = all || set.Contains("--disable-wsearch"),
                UiAndResponsiveness = true,
                PrivacyBackgroundAndTasks = true,
                RemoveXbox = !set.Contains("--no-xbox"),
                DisableSmartScreen = all || set.Contains("--smartscreen"),
                CleanTempAndDns = true,
                RunDismCleanup = all || set.Contains("--dism"),
                RestartExplorer = !set.Contains("--no-restart-explorer"),
                DryRun = set.Contains("--dry-run")
            };

            if (!hw.IsAdmin && !opt.DryRun)
            {
                Console.Error.WriteLine("ERRORE: Privilegi di Amministratore richiesti (oppure usa --dry-run).");
                return 1;
            }

            try
            {
                var engine = new OptimizerEngine(
                    hw,
                    msg => Console.WriteLine(msg),
                    pct => { }
                );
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
            Console.WriteLine("  --safe                 Esegue tutte le ottimizzazioni di velocità sicure (senza SmartScreen/WSearch/DISM)");
            Console.WriteLine("  --all                  Esegue tutto, inclusi SmartScreen off, WSearch off e DISM StartComponentCleanup");
            Console.WriteLine("  --smartscreen          Include la disabilitazione di Windows SmartScreen");
            Console.WriteLine("  --disable-wsearch      Include la disabilitazione dell'indicizzazione WSearch");
            Console.WriteLine("  --dism                 Include la pulizia DISM WinSxS (/StartComponentCleanup)");
            Console.WriteLine("  --no-xbox              Salta la rimozione dei pacchetti Xbox");
            Console.WriteLine("  --no-restore-point     Salta la creazione del punto di ripristino");
            Console.WriteLine("  --no-restart-explorer  Non riavvia explorer.exe al termine");
            Console.WriteLine("  --dry-run              Simula tutte le operazioni senza modificare il sistema");
            Console.WriteLine("  --help                 Mostra questo messaggio");
        }
    }
}
