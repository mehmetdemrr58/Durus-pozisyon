using AkilliDurusAnalizi.Forms;
using AkilliDurusAnalizi.Services;

namespace AkilliDurusAnalizi;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var db = new DatabaseService();

        while (true)
        {
            using var login = new LoginForm(db);
            if (login.ShowDialog() != DialogResult.OK || login.AuthenticatedUser is null)
                return;

            bool relogin = false;
            using var main = new MainForm(db, login.AuthenticatedUser);
            main.LogoutRequested += (_, _) => relogin = true;
            Application.Run(main);

            if (!relogin)
                return;
        }
    }
}
