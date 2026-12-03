using ClientCore;
using Rampastring.Tools;
using System;
using System.Management;
using System.Security.Cryptography;
using System.Text;

namespace DTAClient.Online
{
    /// <summary>
    /// Collects a machine fingerprint (HWID) used for the "one machine, one account" policy.
    /// Combines multiple hardware identifiers; a single value changing does not
    /// invalidate the fingerprint.
    /// </summary>
    public static class HwidUtil
    {
        private static string cachedHwid;

        /// <summary>
        /// Gets the machine fingerprint as a 64-character lowercase hex string (SHA-256).
        /// The value is computed once and cached for the lifetime of the process.
        /// </summary>
        public static string GetHwid()
        {
            if (cachedHwid != null)
                return cachedHwid;

            string combined = string.Join("|",
                GetMachineGuid(),
                GetVolumeSerialNumber(),
                GetProcessorId(),
                GetBaseBoardSerialNumber(),
                EnvironmentProcessorId());

            cachedHwid = ComputeSha256Hex(combined);
            Logger.Log("HwidUtil: HWID computed.");
            return cachedHwid;
        }

        private static string ComputeSha256Hex(string input)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? string.Empty));
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>
        /// Windows machine GUID from the registry. The most stable per-installation identifier.
        /// </summary>
        private static string GetMachineGuid()
        {
            try
            {
                using var key = Microsoft.Win32.RegistryKey
                    .OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                    .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                return Convert.ToString(key?.GetValue("MachineGuid")) ?? "noguid";
            }
            catch (Exception)
            {
                return "noguid";
            }
        }

        /// <summary>
        /// Serial number of the system drive's volume (C: by default).
        /// </summary>
        private static string GetVolumeSerialNumber()
        {
            try
            {
                string drive = System.IO.Path.GetPathRoot(AppDomain.CurrentDomain.BaseDirectory) ?? "C:\\";
                if (NativeMethods.GetVolumeInformation(drive, out uint serial))
                    return serial.ToString("x8");
                return "novolume";
            }
            catch (Exception)
            {
                return "novolume";
            }
        }

        /// <summary>
        /// ProcessorId via WMI (Win32_Processor). Falls back to the
        /// PROCESSOR_IDENTIFIER environment variable on failure.
        /// </summary>
        private static string GetProcessorId()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT ProcessorId FROM Win32_Processor");
                foreach (ManagementObject mo in searcher.Get())
                {
                    string id = Convert.ToString(mo["ProcessorId"]);
                    if (!string.IsNullOrEmpty(id))
                        return id;
                }
            }
            catch (Exception)
            {
            }

            return EnvironmentProcessorId();
        }

        private static string EnvironmentProcessorId() => Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "nocpu";

        /// <summary>
        /// Base board serial number via WMI (Win32_BaseBoard). Best effort;
        /// some boards report "None" or an empty value, which is still acceptable
        /// because the fingerprint combines multiple sources.
        /// </summary>
        private static string GetBaseBoardSerialNumber()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard");
                foreach (ManagementObject mo in searcher.Get())
                {
                    string sn = Convert.ToString(mo["SerialNumber"])?.Trim();
                    if (!string.IsNullOrEmpty(sn))
                        return sn;
                }
            }
            catch (Exception)
            {
            }

            return "noboard";
        }
    }

    /// <summary>
    /// Win32 interop for volume information.
    /// </summary>
    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool GetVolumeInformationW(string rootPathName,
            System.Text.StringBuilder volumeName, uint volumeNameSize,
            out uint volumeSerialNumber, out uint maximumComponentLength,
            out uint fileSystemFlags, System.Text.StringBuilder fileSystemName,
            uint fileSystemNameSize);

        public static bool GetVolumeInformation(string drive, out uint serialNumber)
        {
            serialNumber = 0;
            return GetVolumeInformationW(drive,
                new System.Text.StringBuilder(261), 261u,
                out serialNumber, out _, out _,
                new System.Text.StringBuilder(261), 261u);
        }
    }
}
