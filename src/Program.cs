using System;
using System.Windows.Forms;

namespace sweepnet
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            Version.single = Version.IsSingleInstance();
            Options.LoadOptions();
            DesktopTheme.SetDarkMode(Options.GetOptionInt(Options.DarkTheme) == 1);
            i18n.LoadLanguage(Options.GetOption("language"));
            while (true)
            {
                using var session = new AuthForm();
                if (session.ShowDialog() != DialogResult.OK)
                    return;

                using var main = new MainForm(session.Connection);
                Application.Run(main);
                if (!main.ChangeAccountRequested)
                    return;
            }
        }
    }
}
