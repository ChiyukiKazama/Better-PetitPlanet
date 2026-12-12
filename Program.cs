namespace BetterPetitPlanet;

internal static class Program
{
#if PORTABLE
    internal const string TitleSuffix = "   ·   Portable";
#else
    internal const string TitleSuffix = "";
#endif

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool preview = args.Contains("--preview");
        using var instance = new Mutex(false, preview ? null : @"Local\BetterPetitPlanet.Panel." + MainForm.IsAdmin(), out bool first);
        if (!first)
        {
            MessageBox.Show("已有面板正在运行。若已收至托盘，点击托盘图标可恢复面板。切换版本前请先退出原面板。",
                "Better Petit Planet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var window = new MainForm(preview);
        Application.Run(window);
    }
}
