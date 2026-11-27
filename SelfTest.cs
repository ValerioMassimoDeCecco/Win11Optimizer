using System;
using Microsoft.Win32;

namespace Win11Optimizer
{
    public static class SelfTest
    {
        public static int Run()
        {
            // 1. Hardware decision calibration tests
            var lowHddDesktop = HardwareProbe.DecideTuningPlan(4.0, false, false);
            Assert(!lowHddDesktop.EnablePagingExecutiveOff, "4GB RAM must not disable paging executive");
            Assert(!lowHddDesktop.EnableHighNtfsMemory, "4GB RAM must not raise NTFS memoryusage");
            Assert(!lowHddDesktop.DisableSysMainAndRunTrim, "HDD must keep SysMain and skip TRIM");
            Assert(lowHddDesktop.DcProcessorMinPercent == 100, "Desktop without battery uses 100%");

            var laptopSsd16 = HardwareProbe.DecideTuningPlan(15.86, true, true);
            Assert(laptopSsd16.EnablePagingExecutiveOff, "16GB RAM enables DisablePagingExecutive");
            Assert(laptopSsd16.EnableHighNtfsMemory, "16GB RAM enables MemoryUsage=2");
            Assert(laptopSsd16.DisableSysMainAndRunTrim, "SSD disables SysMain and enables TRIM");
            Assert(laptopSsd16.DcProcessorMinPercent == 5, "Laptop battery DC min should be 5%");
            Assert(laptopSsd16.DcEpp == 20, "Laptop battery DC EPP should be 20");

            // 2. Backup JSON round-trip test
            var manifest = new BackupManifest
            {
                CreatedAtUtc = "2026-11-27T09:00:00Z",
                ActivePowerSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e",
                FsutilDisableLastAccess = 2,
                FsutilDisable8Dot3 = 0,
                FsutilMemoryUsage = 0
            };
            manifest.Registry.Add(new RegBackupEntry { Hive = "LocalMachine", SubKey = "Test", Name = "V", Existed = true, Kind = "DWord", ValueData = "1" });
            manifest.Services.Add(new ServiceBackupEntry { Name = "DiagTrack", StartMode = "Auto" });
            manifest.DisabledTasks.Add(@"\Microsoft\Windows\Autochk\Proxy");

            string json = OptimizerEngine.SerializeBackup(manifest);
            BackupManifest decoded = OptimizerEngine.DeserializeBackup(json);
            Assert(decoded.ActivePowerSchemeGuid == manifest.ActivePowerSchemeGuid, "Power scheme round-trip mismatch");
            Assert(decoded.Registry.Count == 1 && decoded.Registry[0].ValueData == "1", "Registry backup round-trip mismatch");
            Assert(decoded.Services.Count == 1 && decoded.Services[0].StartMode == "Auto", "Service backup round-trip mismatch");
            Assert(decoded.DisabledTasks.Count == 1, "Task backup round-trip mismatch");

            // 3. Registry HKLM untouched & fallback when SID does not exist in HKU
            RegistryHive outHive;
            string outKey;
            OptimizerEngine.ResolveRegistryTarget(RegistryHive.LocalMachine, @"SOFTWARE\Test", "S-1-5-21-0-0-0-9999", out outHive, out outKey);
            Assert(outHive == RegistryHive.LocalMachine && outKey == @"SOFTWARE\Test", "HKLM must never redirect");

            OptimizerEngine.ResolveRegistryTarget(RegistryHive.CurrentUser, @"Control Panel\Desktop", "S-1-5-21-0-0-0-9999", out outHive, out outKey);
            Assert(outHive == RegistryHive.CurrentUser && outKey == @"Control Panel\Desktop", "Missing SID must fall back to HKCU");

            Console.WriteLine("All SelfTest assertions passed.");
            return 0;
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new InvalidOperationException("ASSERT FAILED: " + message);
        }
    }
}
