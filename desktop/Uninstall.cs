// Disinstalla BTV per Windows: cancella dal PC BTV-Windows.exe e tutti i suoi dati.
//  - dati: %LOCALAPPDATA%\BTV (liste, account, preferiti, impostazioni, copia cifrata liste.dat, motore web)
//  - programma: i file BTV-Windows*.exe nella cartella di questo file, in Download e sul Desktop
// Prima mostra l'elenco e chiede conferma; chiude BTV se è aperta; alla fine si cancella da solo.
// Prova senza toccare i dati veri:  Disinstalla-BTV.exe --test <cartella>  (usa <cartella>\BTV e cerca gli exe lì)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Disinstalla BTV")]
[assembly: AssemblyProduct("BTV")]
[assembly: AssemblyDescription("Cancella BTV e i suoi dati da questo PC")]
[assembly: AssemblyCopyright("BTV")]

static class Uninstall
{
    const string TITLE = "Disinstalla BTV";

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        string self = Application.ExecutablePath;
        int ti = Array.IndexOf(args, "--test");
        bool test = ti >= 0 && ti + 1 < args.Length;
        bool auto = test && Array.IndexOf(args, "--yes") >= 0;          // solo prove: nessuna domanda, solo la cartella di prova
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        List<string> dirs = new List<string>(), exes = new List<string>();
        if (test)
        {
            dirs.Add(Path.Combine(args[ti + 1], "BTV"));
            Find(exes, args[ti + 1], self);
        }
        else
        {
            dirs.Add(Path.Combine(local, "BTV"));
            dirs.Add(Path.Combine(local, "BTV-debug"));
            Find(exes, Path.GetDirectoryName(self), self);
            Find(exes, Path.Combine(user, "Downloads"), self);
            Find(exes, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), self);
        }
        dirs.RemoveAll(delegate (string d) { return !Directory.Exists(d); });

        if (dirs.Count == 0 && exes.Count == 0)
        {
            MessageBox.Show("Su questo PC non c'è niente di BTV da togliere.", TITLE, MessageBoxButtons.OK, MessageBoxIcon.Information);
            SelfDelete(self, test);
            return;
        }

        StringBuilder msg = new StringBuilder("Vuoi togliere BTV da questo PC?\n\nVerranno cancellati:\n");
        if (dirs.Count > 0) msg.Append("\n• tutti i dati di BTV: liste, account, guide, preferiti e impostazioni\n");
        foreach (string d in dirs) msg.Append("   ").Append(d).Append('\n');
        if (exes.Count > 0) msg.Append("\n• il programma:\n");
        foreach (string e in exes) msg.Append("   ").Append(e).Append('\n');
        msg.Append("\nNon si può annullare. Le liste andranno aggiunte di nuovo se reinstalli BTV.");
        if (!auto && MessageBox.Show(msg.ToString(), TITLE, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        // BTV aperta: si chiude (prima con garbo, poi forzata)
        foreach (Process p in Process.GetProcesses())
        {
            try
            {
                if (!p.ProcessName.StartsWith("BTV-Windows", StringComparison.OrdinalIgnoreCase)) continue;
                if (test && !exes.Exists(delegate (string x) { return Path.GetFileNameWithoutExtension(x).Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase); })) continue;
                p.CloseMainWindow();
                if (!p.WaitForExit(4000)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
        }

        List<string> failed = new List<string>();
        foreach (string d in dirs) if (!Retry(delegate { if (Directory.Exists(d)) Directory.Delete(d, true); })) failed.Add(d);
        foreach (string e in exes) if (!Retry(delegate { if (File.Exists(e)) File.Delete(e); })) failed.Add(e);

        if (auto) { Environment.ExitCode = failed.Count; return; }
        if (failed.Count == 0)
            MessageBox.Show("BTV è stata tolta da questo PC.", TITLE, MessageBoxButtons.OK, MessageBoxIcon.Information);
        else
            MessageBox.Show("BTV è stata tolta, ma questi elementi non si sono potuti cancellare (forse sono aperti):\n\n" +
                string.Join("\n", failed.ToArray()) + "\n\nRiavvia il PC e cancellali a mano, oppure riapri questo programma.",
                TITLE, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        SelfDelete(self, test);
    }

    static void Find(List<string> list, string dir, string self)
    {
        try
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "BTV-Windows*.exe"))
            {
                string full = Path.GetFullPath(f);
                if (full.Equals(Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase)) continue;
                if (!list.Exists(delegate (string x) { return x.Equals(full, StringComparison.OrdinalIgnoreCase); })) list.Add(full);
            }
        }
        catch { }
    }

    delegate void Action0();

    // Il motore web può tenere i file aperti per qualche istante dopo la chiusura: qualche tentativo.
    static bool Retry(Action0 a)
    {
        for (int i = 0; i < 8; i++)
        {
            try { a(); return true; } catch { Thread.Sleep(750); }
        }
        return false;
    }

    // Questo file si cancella da solo poco dopo la chiusura.
    static void SelfDelete(string self, bool test)
    {
        if (test) return;
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + self + "\"");
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.CreateNoWindow = true;
            Process.Start(psi);
        }
        catch { }
    }
}
