using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace sweepnet
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            AppIdentity.RegisterTaskbarIdentity();
            ApplicationConfiguration.Initialize();
            Version.single = Version.IsSingleInstance();
            Options.LoadOptions();
            DesktopTheme.SetDarkMode(Options.GetOptionInt(Options.DarkTheme) == 1);
            i18n.LoadLanguage(Options.GetOption("language"));
            while (true)
            {
                using var signIn = new AuthForm();
                if (signIn.ShowDialog() != DialogResult.OK)
                    return;
                if (!RunWorkspace(signIn.Connection))
                    return;
            }
        }

        private static bool RunWorkspace(CoreOperations connection)
        {
            var projects = new Dictionary<string, CoreOperations> { [connection.ProjectKey] = connection };
            try
            {
                while (true)
                {
                    SiteManagerClass.current = connection.ProjectKey;
                    using var main = new MainForm(connection);
                    Application.Run(main);
                    if (main.ChangeAccountRequested)
                        return true;
                    if (main.RequestedLanguage == null)
                        return false;

                    if (i18n.LoadLanguage(main.RequestedLanguage))
                    {
                        Options.SetOption("language", main.RequestedLanguage);
                        Options.SaveOptions();
                    }
                    string selected = main.RequestedProject;
                    if (!projects.TryGetValue(selected, out CoreOperations next))
                    {
                        using var signIn = new AuthForm(restoreSignIn: false, selectedProject: selected);
                        if (signIn.ShowDialog() == DialogResult.OK)
                        {
                            next = signIn.Connection;
                            if (projects.TryGetValue(next.ProjectKey, out CoreOperations previous))
                                previous.mysite.Dispose();
                            projects[next.ProjectKey] = next;
                        }
                    }
                    connection = next ?? connection;
                    connection.Clear();
                }
            }
            finally
            {
                foreach (CoreOperations project in projects.Values)
                    project.mysite.Dispose();
            }
        }
    }
}
