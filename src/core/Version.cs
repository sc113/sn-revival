using System;
using System.Diagnostics;
using System.Reflection;

namespace sweepnet
{
    public static class Version
    {
        internal static readonly string Release = typeof(Version).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        internal const string RepositoryUrl = "https://github.com/sc113/sn-revival";
        public static bool single = false;

        public static String GetName()
        {
            return "Sweep-Net";
        }
        public static String GetVersion()
        {
            string number = Release.Split('-', 2)[0];
            return number.EndsWith(".0", StringComparison.Ordinal) ? number[..^2] : number;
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
