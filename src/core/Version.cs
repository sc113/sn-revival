using System;
using System.Diagnostics;
using System.Reflection;

namespace sweepnet
{
    public static class Version
    {
        public const int major = 3;
        public const int minor = 0;
        public static bool single = false;

        public static String GetName()
        {
            return "Sweep-Net";
        }
        public static String GetVersion()
        {
            return major + "." + minor;
        }

        internal static string GetDisplayVersion()
        {
            var fileVersion = typeof(Version).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>();
            return System.Version.TryParse(fileVersion?.Version, out var version) && version.Revision > 0
                ? $"{GetVersion()} rev {version.Revision}"
                : GetVersion();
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
