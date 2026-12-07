using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace HwCharge
{
    internal struct ChargeLimit
    {
        public byte Status;
        public byte Mode;
        public byte Lower;
        public byte Upper;
    }

    internal struct BatteryPowerStatus
    {
        public bool Available;
        public bool OnAc;
        public bool IsCharging;
        public int Percent;
    }

    internal static class WmiBatteryClient
    {
        private const string WmiNamespace = @"\\.\root\wmi";
        private const string InstancePath = @"OemWMIMethod.InstanceName='ACPI\PNP0C14\HWMI_0'";
        private const byte SubsystemPower = 0x03;
        private const byte CmdSetSmartMode = 0x15;
        private const byte CmdGetSmartMode = 0x16;
        private const byte DefaultMode = 0x01;
        private const byte DefaultP3 = 0x48;

        public const int MinLower = 40;
        public const int MaxUpper = 100;

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        public static bool IsElevated()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static BatteryPowerStatus GetBatteryPowerStatus()
        {
            SYSTEM_POWER_STATUS raw;
            BatteryPowerStatus result = new BatteryPowerStatus();
            if (!GetSystemPowerStatus(out raw))
            {
                return result;
            }

            result.Available = (raw.BatteryFlag & 128) == 0;
            result.OnAc = raw.ACLineStatus == 1;
            result.IsCharging = (raw.BatteryFlag & 8) != 0;
            result.Percent = raw.BatteryLifePercent <= 100 ? raw.BatteryLifePercent : -1;
            return result;
        }

        public static bool ValidateThresholds(int lower, int upper, out string error)
        {
            if (lower < MinLower || upper > MaxUpper || lower >= upper)
            {
                error = string.Format(
                    "Invalid range {0}%..{1}%. Expected {2} <= lower < upper <= {3}.",
                    lower, upper, MinLower, MaxUpper);
                return false;
            }

            error = null;
            return true;
        }

        public static ChargeLimit GetLimit()
        {
            byte[] reply = InvokeOemWmi(new byte[] { SubsystemPower, CmdGetSmartMode });
            if (reply == null || reply.Length < 5)
            {
                throw new InvalidOperationException("BIOS returned an empty or truncated u8Output buffer.");
            }

            if (reply[0] != 0)
            {
                throw new InvalidOperationException(
                    string.Format("BIOS returned non-zero status 0x{0:X2}.", reply[0]));
            }

            ChargeLimit limit = new ChargeLimit();
            limit.Status = reply[0];
            limit.Mode = reply[1];
            limit.Lower = reply[3];
            limit.Upper = reply[4];
            return limit;
        }

        public static ChargeLimit SetLimit(byte lower, byte upper)
        {
            string validationError;
            if (!ValidateThresholds(lower, upper, out validationError))
            {
                throw new ArgumentOutOfRangeException("upper", validationError);
            }

            byte[] setReply = InvokeOemWmi(new byte[]
            {
                SubsystemPower,
                CmdSetSmartMode,
                DefaultMode,
                DefaultP3,
                lower,
                upper
            });

            if (setReply == null || setReply.Length < 1 || setReply[0] != 0)
            {
                string st = (setReply != null && setReply.Length > 0)
                    ? string.Format("0x{0:X2}", setReply[0])
                    : "null";
                throw new InvalidOperationException("BIOS rejected set command (status=" + st + ").");
            }

            return GetLimit();
        }

        public static string FormatFriendlyError(Exception ex)
        {
            ManagementException mex = ex as ManagementException;
            if (mex != null)
            {
                if (mex.ErrorCode == ManagementStatus.AccessDenied)
                {
                    return "Access denied to ROOT\\WMI (0x80041003). Run as Administrator.";
                }
                if (mex.ErrorCode == ManagementStatus.NotFound || mex.ErrorCode == ManagementStatus.InvalidClass)
                {
                    return "Huawei ACPI-WMI interface (OemWMIMethod / ACPI\\PNP0C14\\HWMI_0) was not found on this system.";
                }
                return string.Format("WMI error ({0}): {1}", mex.ErrorCode, mex.Message);
            }

            return ex.Message;
        }

        private static byte[] InvokeOemWmi(byte[] payload)
        {
            ManagementScope scope = new ManagementScope(WmiNamespace);
            scope.Connect();

            using (ManagementObject obj = new ManagementObject(scope, new ManagementPath(InstancePath), null))
            using (ManagementBaseObject inParams = obj.GetMethodParameters("OemWMIfun"))
            {
                byte[] input = new byte[64];
                Array.Copy(payload, input, Math.Min(payload.Length, input.Length));
                inParams["u8Input"] = input;

                using (ManagementBaseObject outParams = obj.InvokeMethod("OemWMIfun", inParams, null))
                {
                    if (outParams == null)
                    {
                        return null;
                    }
                    return outParams["u8Output"] as byte[];
                }
            }
        }
    }
}
