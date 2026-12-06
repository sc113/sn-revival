using System;
using System.Diagnostics;

namespace sweepnet
{
    public static class Version
    {
        public const int major = 3;
        public const int minor = 1;
        public const int patch = 1;
        public static bool single = false;

        public static String GetName()
        {
            return "Sweep-Net";
        }
        public static String GetVersion()
        {
            return $"{major}.{minor}.{patch}";
        }

        public static bool IsSingleInstance()
        {
            using var current = Process.GetCurrentProcess();
            foreach (Process candidate in Process.GetProcessesByName(current.ProcessName))
            {
                using (candidate)
                {
                    if (candidate.Id == current.Id)
                        continue;
                    try
                    {
                        if (string.Equals(candidate.MainModule?.FileName, current.MainModule?.FileName,
                            StringComparison.OrdinalIgnoreCase))
                            return false;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            return true;
        }
    }
}
