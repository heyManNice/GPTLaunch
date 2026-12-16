using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("GPTLaunch.Tests")]
namespace GPTLaunch;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 1 && args[0] == "--inspect")
            {
                Inspection.Display();
                return;
            }
            using var gate = new Mutex(true, @"Local\GPTLaunch.Main.v1", out bool first);
            if (!first)
            {
                if (EventWaitHandle.TryOpenExisting(@"Local\GPTLaunch.Show.v1", out var signal))
                    using (signal) signal.Set();
                return;
            }
            using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GPTLaunch.Show.v1");
            var prefs = Preferences.Load(Preferences.PathName);
            bool quick = prefs.Quick && !args.Contains("--settings") && (Control.ModifierKeys & Keys.Shift) == 0;
            using var form = new LauncherForm(new ChatClient(), prefs, Preferences.PathName, wake, quick);
            Application.Run(form);
        }
        catch (Exception e)
        {
            MessageBox.Show("无法打开启动器。\n" + e.Message, "GPTLaunch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
