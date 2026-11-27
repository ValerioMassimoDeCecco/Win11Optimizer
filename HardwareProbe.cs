using System;
using System.Diagnostics;
using System.Management;
using System.Security.Principal;

namespace Win11Optimizer
{
    public sealed class HardwareProfile
    {
        public string OsCaption { get; set; }
        public string OsBuild { get; set; }
        public string Model { get; set; }
        public string CpuName { get; set; }
        public int Cores { get; set; }
        public int LogicalProcessors { get; set; }
        public double RamGb { get; set; }
        public string SystemDrive { get; set; }
        public bool IsSystemDriveSsd { get; set; }
        public bool HasBattery { get; set; }
        public bool IsAdmin { get; set; }
        public string InteractiveUserSid { get; set; }
    }

    public sealed class HardwareTuningPlan
    {
        public bool EnablePagingExecutiveOff { get; set; }
        public bool EnableHighNtfsMemory { get; set; }
        public bool DisableSysMainAndRunTrim { get; set; }
        public int DcProcessorMinPercent { get; set; }
        public int DcEpp { get; set; }
    }

    public static class HardwareProbe
    {
        public static HardwareTuningPlan DecideTuningPlan(double ramGb, bool isSsd, bool hasBattery)
        {
            return new HardwareTuningPlan
            {
                EnablePagingExecutiveOff = ramGb >= 7.5,
                EnableHighNtfsMemory = ramGb >= 7.5,
                DisableSysMainAndRunTrim = isSsd,
                DcProcessorMinPercent = hasBattery ? 5 : 100,
                DcEpp = hasBattery ? 20 : 0
            };
        }

        public static HardwareProfile Detect()
        {
            var profile = new HardwareProfile
            {
                OsCaption = "Windows 11",
                OsBuild = Environment.OSVersion.Version.Build.ToString(),
                Model = "Unknown PC",
                CpuName = "Unknown CPU",
                Cores = Environment.ProcessorCount,
                LogicalProcessors = Environment.ProcessorCount,
                RamGb = 8.0,
                SystemDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\'),
                IsSystemDriveSsd = true,
                HasBattery = false,
                IsAdmin = IsCurrentProcessAdmin(),
                InteractiveUserSid = DetectInteractiveUserSid()
            };

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        profile.OsCaption = Convert.ToString(obj["Caption"]) ?? profile.OsCaption;
                        profile.OsBuild = Convert.ToString(obj["BuildNumber"]) ?? profile.OsBuild;
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string mfg = Convert.ToString(obj["Manufacturer"]) ?? "";
                        string mdl = Convert.ToString(obj["Model"]) ?? "";
                        profile.Model = (mfg + " " + mdl).Trim();
                        if (obj["TotalPhysicalMemory"] != null)
                        {
                            double bytes = Convert.ToDouble(obj["TotalPhysicalMemory"]);
                            profile.RamGb = Math.Round(bytes / (1024.0 * 1024.0 * 1024.0), 2);
                        }
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        profile.CpuName = (Convert.ToString(obj["Name"]) ?? profile.CpuName).Trim();
                        if (obj["NumberOfCores"] != null) profile.Cores = Convert.ToInt32(obj["NumberOfCores"]);
                        if (obj["NumberOfLogicalProcessors"] != null) profile.LogicalProcessors = Convert.ToInt32(obj["NumberOfLogicalProcessors"]);
                        break;
                    }
                }
            }
            catch { }

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Battery"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        profile.HasBattery = true;
                        break;
                    }
                }
            }
            catch { }

            profile.IsSystemDriveSsd = DetectSystemDriveIsSsd(profile.SystemDrive);
            return profile;
        }

        private static string DetectInteractiveUserSid()
        {
            // When elevated via UAC as another admin, HKCU points to that admin instead of the logged-in desktop user.
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name = 'explorer.exe'"))
                {
                    foreach (ManagementObject proc in searcher.Get())
                    {
                        object[] outParams = new object[1];
                        uint res = Convert.ToUInt32(proc.InvokeMethod("GetOwnerSid", outParams));
                        if (res == 0 && outParams[0] != null)
                        {
                            string sid = outParams[0].ToString();
                            if (!string.IsNullOrEmpty(sid)) return sid;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id.User != null) return id.User.Value;
                }
            }
            catch { }
            return null;
        }

        private static bool DetectSystemDriveIsSsd(string systemDrive)
        {
            try
            {
                string driveLetter = systemDrive.TrimEnd(':');
                string ps = string.Format(
                    "$p = Get-Partition -DriveLetter '{0}' -ErrorAction SilentlyContinue; " +
                    "if ($p) {{ $d = Get-PhysicalDisk | Where-Object {{ $_.DeviceId -eq $p.DiskNumber }} | Select-Object -First 1; " +
                    "if ($d) {{ Write-Output $d.MediaType }} }}",
                    driveLetter);

                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(5000);
                    if (!string.IsNullOrWhiteSpace(output))
                    {
                        string val = output.Trim();
                        if (val.Equals("HDD", StringComparison.OrdinalIgnoreCase)) return false;
                        if (val.Equals("SSD", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            catch { }
            return true;
        }

        private static bool IsCurrentProcessAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
