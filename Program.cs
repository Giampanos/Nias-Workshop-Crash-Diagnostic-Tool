using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Nias Workshop Diagnostic Tool")]
[assembly: AssemblyDescription("Windows crash and restart diagnostics")]
[assembly: AssemblyCompany("Nias Workshop")]
[assembly: AssemblyProduct("Nias Workshop Diagnostic Tool")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace NiasDiagnostic
{
    internal static class Program
    {
        [System.STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
