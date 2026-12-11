using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

// Setup.exe: carries Hawwilni.exe inside, installs it for the current user, and starts it.
static class Setup
{
    const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        if (MessageBox.Show("تثبيت حوّلني على جهازك؟\n\nبيتحط اختصار على سطح المكتب وفي قائمة ابدأ، ويشتغل مع الويندوز.",
                "تثبيت " + Installer.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) != DialogResult.Yes)
            return 1;

        try
        {
            byte[] exe;
            using (var s = typeof(Setup).Assembly.GetManifestResourceStream("Hawwilni.exe"))
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                exe = ms.ToArray();
            }
            string problems = Installer.Install(exe);
            Process.Start(Installer.ExePath);
            if (problems != null)
                MessageBox.Show("تم تثبيت حوّلني ويشتغل، بس ما قدرت أسوي الاختصار:\n" + problems + "\nتقدر تفتحه من قائمة ابدأ أو تسوي اختصار بنفسك.",
                    Installer.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, Rtl);
        }
        catch (Exception ex)
        {
            MessageBox.Show("ما قدرت أثبّت حوّلني:\n" + ex.GetBaseException().Message, Installer.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);
            return 2;
        }
        return 0;
    }
}
