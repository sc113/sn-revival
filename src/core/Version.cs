using System;
using System.Diagnostics;

namespace sweepnet
{
    public static class Version
    {
        internal const string Release = "3.2";
        internal const string RepositoryUrl = "https://github.com/sc113/sn-revival";
        public static bool single = false;

        public static String GetName()
        {
            return "Sweep-Net";
        }
        public static String GetVersion()
        {
            return Release;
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
