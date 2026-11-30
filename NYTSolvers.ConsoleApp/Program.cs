using System;
using System.Windows.Forms;
using NYTSolvers.Wordle;
using FormsTimer = System.Windows.Forms.Timer;

namespace NYTSolvers
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 1. Force the HTML Scanner
            IWordleScanner scanner = new WordleHtmlScanner();

            // 2. Start the game
            var game = new WordleGame(scanner);

            // 3. Run the 1.5 second loop
            var timer = new FormsTimer { Interval = 1500 };
            timer.Tick += (s, e) =>
            {
                game.ProcessScreen();
                if (game.IsSolved) timer.Stop();
            };
            timer.Start();

            // Keep the app alive (the overlay is the visible UI)
            Application.Run(new ApplicationContext());
        }
    }
}