
using System;
using System.Windows.Forms;

namespace PdfInspector.WinForms
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
//            Application.Run(new MainForm());
            Application.Run(new MainForm2());
        }
    }
}
