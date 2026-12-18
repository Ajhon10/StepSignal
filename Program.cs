using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("StepSignal")]
[assembly: AssemblyProduct("StepSignal")]
[assembly: AssemblyDescription("Stereo footstep equalizer for Windows")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: InternalsVisibleTo("Checks")]

namespace StepSignal
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\StepSignal-5DA7DA88-9F1E", out first))
            {
                if (!first)
                {
                    MessageBox.Show("StepSignal is already open. Check the taskbar.", "StepSignal");
                    return;
                }
                var app = new Application();
                app.Run(new MainWindow());
            }
        }
    }
}
