using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace HwCharge
{
    internal static class SettingsStore
    {
        private const string RegistryKeyPath = @"Software\HwCharge";

        public static void SaveLastLimit(byte lower, byte upper)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath))
                {
                    if (key != null)
                    {
                        key.SetValue("LastLower", (int)lower, RegistryValueKind.DWord);
                        key.SetValue("LastUpper", (int)upper, RegistryValueKind.DWord);
                    }
                }
            }
            catch
            {
                // Non-fatal: persistence is best-effort.
            }
        }

        public static bool TryGetLastLimit(out byte lower, out byte upper)
        {
            lower = 75;
            upper = 80;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    object l = key.GetValue("LastLower");
                    object u = key.GetValue("LastUpper");
                    if (l is int && u is int)
                    {
                        string err;
                        if (WmiBatteryClient.ValidateThresholds((int)l, (int)u, out err))
                        {
                            lower = (byte)(int)l;
                            upper = (byte)(int)u;
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry read failures.
            }

            return false;
        }

        public static bool GetReapplyAfterSleep()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath))
                {
                    if (key == null)
                    {
                        return true;
                    }

                    object val = key.GetValue("ReapplyAfterSleep");
                    if (val is int)
                    {
                        return (int)val != 0;
                    }
                }
            }
            catch
            {
                // Default to enabled.
            }

            return true;
        }

        public static void SetReapplyAfterSleep(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath))
                {
                    if (key != null)
                    {
                        key.SetValue("ReapplyAfterSleep", enabled ? 1 : 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch
            {
                // Non-fatal.
            }
        }
    }

    internal static class TaskSchedulerHelper
    {
        private const string TaskName = "HwCharge";

        public static bool IsAutoStartEnabled()
        {
            string output;
            int code = RunSchtasks("/Query /TN \"" + TaskName + "\"", out output);
            return code == 0;
        }

        public static void SetAutoStart(bool enabled, string exePath)
        {
            string output;
            if (!enabled)
            {
                int delCode = RunSchtasks("/Delete /TN \"" + TaskName + "\" /F", out output);
                if (delCode != 0 && IsAutoStartEnabled())
                {
                    throw new InvalidOperationException("Failed to remove scheduled task: " + output);
                }
                return;
            }

            string userName;
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                userName = id.Name;
            }

            string xml = BuildTaskXml(userName, exePath);
            string tempFile = Path.Combine(Path.GetTempPath(), "HwChargeTask_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tempFile, xml, Encoding.Unicode);
                int createCode = RunSchtasks("/Create /TN \"" + TaskName + "\" /XML \"" + tempFile + "\" /F", out output);
                if (createCode != 0)
                {
                    throw new InvalidOperationException("Failed to register scheduled task: " + output);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempFile))
                    {
                        File.Delete(tempFile);
                    }
                }
                catch
                {
                    // Ignore cleanup error.
                }
            }
        }

        private static string BuildTaskXml(string userId, string exePath)
        {
            string escapedUser = SecurityElement.Escape(userId);
            string escapedExe = SecurityElement.Escape(exePath);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
            sb.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
            sb.AppendLine("  <RegistrationInfo>");
            sb.AppendLine("    <Description>Start HwCharge tray utility on logon with elevated WMI access.</Description>");
            sb.AppendLine("  </RegistrationInfo>");
            sb.AppendLine("  <Triggers>");
            sb.AppendLine("    <LogonTrigger>");
            sb.AppendLine("      <Enabled>true</Enabled>");
            sb.AppendLine("      <UserId>" + escapedUser + "</UserId>");
            sb.AppendLine("    </LogonTrigger>");
            sb.AppendLine("  </Triggers>");
            sb.AppendLine("  <Principals>");
            sb.AppendLine("    <Principal id=\"Author\">");
            sb.AppendLine("      <UserId>" + escapedUser + "</UserId>");
            sb.AppendLine("      <LogonType>InteractiveToken</LogonType>");
            sb.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
            sb.AppendLine("    </Principal>");
            sb.AppendLine("  </Principals>");
            sb.AppendLine("  <Settings>");
            sb.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
            sb.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
            sb.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
            sb.AppendLine("    <AllowHardTerminate>false</AllowHardTerminate>");
            sb.AppendLine("    <StartWhenAvailable>true</StartWhenAvailable>");
            sb.AppendLine("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>");
            sb.AppendLine("    <AllowStartOnDemand>true</AllowStartOnDemand>");
            sb.AppendLine("    <Enabled>true</Enabled>");
            sb.AppendLine("    <Hidden>false</Hidden>");
            sb.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
            sb.AppendLine("    <Priority>7</Priority>");
            sb.AppendLine("  </Settings>");
            sb.AppendLine("  <Actions Context=\"Author\">");
            sb.AppendLine("    <Exec>");
            sb.AppendLine("      <Command>" + escapedExe + "</Command>");
            sb.AppendLine("      <Arguments>--tray</Arguments>");
            sb.AppendLine("    </Exec>");
            sb.AppendLine("  </Actions>");
            sb.AppendLine("</Task>");
            return sb.ToString();
        }

        private static int RunSchtasks(string arguments, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "schtasks.exe";
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;

            using (Process proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(10000);
                output = (stdout + " " + stderr).Trim();
                return proc.ExitCode;
            }
        }
    }
}
