// BTV per Windows: la stessa app delle TV (cartella www) dentro il motore di Edge già presente in Windows (WebView2).
// Un solo file .exe di pochi MB: dentro ci sono l'app (www.zip) e le librerie WebView2 di Microsoft.
// Compilato con il compilatore C# incluso in Windows (tools\build-win.ps1), nessun SDK da installare.
//
// Sicurezza: i fornitori IPTV non mandano intestazioni CORS e spesso usano http, quindi il controllo CORS del motore
// è spento. In compenso la pagina non può aprire altre finestre né navigare fuori dall'app, non ha accesso al disco
// e dal PC può chiedere solo poche cose (schermo acceso, schermo intero, pagina dell'aggiornamento su GitHub, chiudi).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("BTV")]
[assembly: AssemblyProduct("BTV")]
[assembly: AssemblyDescription("BTV - lettore IPTV")]
[assembly: AssemblyCopyright("BTV")]

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Le librerie WebView2 sono dentro l'exe: si caricano da lì.
        AppDomain.CurrentDomain.AssemblyResolve += delegate (object s, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (st == null) return null;
                byte[] b = new byte[st.Length];
                int off = 0;
                while (off < b.Length) { int n = st.Read(b, off, b.Length - off); if (n <= 0) break; off += n; }
                return Assembly.Load(b);
            }
        };
        bool debug = Array.IndexOf(args, "--debug") >= 0;          // prova: gira a parte (dati suoi), anche con BTV aperta
        bool created;
        using (Mutex m = new Mutex(true, debug ? "BTV-Windows-debug" : "BTV-Windows-single-instance", out created))
        {
            if (!created) return;                                   // BTV è già aperta
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(Host.Create(debug));
        }
    }
}

static class Host
{
    // Separato da Main: i tipi WebView2 si caricano solo dopo che AssemblyResolve è attivo.
    public static Form Create(bool debug) { return new MainForm(debug); }
}

class MainForm : Form
{
    const string HOST = "btv.invalid";                              // dominio riservato: non esiste in Internet
    const string START = "https://" + HOST + "/index.html";
    const string UPDATE_PREFIX = "https://github.com/btv-player/btv/";

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint flags);
    const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;

    readonly bool debug;
    readonly WebView2 web;
    bool full;
    FormWindowState before = FormWindowState.Maximized;

    public MainForm(bool debug)
    {
        this.debug = debug;
        Text = "BTV";
        BackColor = Color.FromArgb(11, 13, 18);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1600, 900);
        MinimumSize = new Size(960, 540);
        WindowState = FormWindowState.Maximized;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        web = new WebView2();
        web.Dock = DockStyle.Fill;
        web.DefaultBackgroundColor = BackColor;
        Controls.Add(web);
        Load += async delegate { await Start(); };
        FormClosed += delegate { SetThreadExecutionState(ES_CONTINUOUS); };
    }

    string Root()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), debug ? "BTV-debug" : "BTV");
    }

    // L'app (www) si estrae una volta per versione in %LOCALAPPDATA%\BTV\app-<versione>; le versioni vecchie si cancellano.
    static string PrepareApp(string root)
    {
        string dir = Path.Combine(root, "app-" + BuildInfo.Id);
        if (!File.Exists(Path.Combine(dir, "index.html")))
        {
            string tmp = dir + ".tmp";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            string full = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("www.zip"))
            using (ZipArchive zip = new ZipArchive(st, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry en in zip.Entries)
                {
                    string rel = en.FullName.Replace('\\', '/');
                    if (rel.EndsWith("/")) continue;
                    string dest = Path.GetFullPath(Path.Combine(tmp, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!dest.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;   // percorsi fuori cartella: ignorati
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (Stream i = en.Open())
                    using (FileStream o = File.Create(dest)) i.CopyTo(o);
                }
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(tmp, dir);
        }
        foreach (string old in Directory.GetDirectories(root, "app-*"))
        {
            if (!string.Equals(old, dir, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(old, true); } catch { } }
        }
        return dir;
    }

    static string PrepareLoader(string root)
    {
        string dir = Path.Combine(root, "bin-" + BuildInfo.WebView2);
        string dll = Path.Combine(dir, "WebView2Loader.dll");
        if (!File.Exists(dll))
        {
            Directory.CreateDirectory(dir);
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("WebView2Loader.native"))
            using (FileStream o = File.Create(dll)) st.CopyTo(o);
        }
        return dir;
    }

    async Task Start()
    {
        string root = Root(), appDir;
        try
        {
            Directory.CreateDirectory(root);
            appDir = PrepareApp(root);
            CoreWebView2Environment.SetLoaderDllFolderPath(PrepareLoader(root));
        }
        catch (Exception ex)
        {
            MessageBox.Show("BTV non riesce a prepararsi: " + ex.Message, "BTV", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        string flags = "--disable-web-security --allow-running-insecure-content --autoplay-policy=no-user-gesture-required";
        if (debug) flags += " --remote-debugging-port=9333";
        CoreWebView2Environment env;
        try
        {
            env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(root, "WebView2"), new CoreWebView2EnvironmentOptions(flags));
            await web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show("Per funzionare BTV usa Microsoft Edge WebView2, che su questo PC manca.\nVuoi aprire la pagina di Microsoft per installarlo (gratuito)?",
                "BTV", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            Close();
            return;
        }
        CoreWebView2 cw = web.CoreWebView2;
        cw.Settings.AreDevToolsEnabled = debug;
        cw.Settings.AreDefaultContextMenusEnabled = debug;
        cw.Settings.IsStatusBarEnabled = false;
        cw.Settings.IsZoomControlEnabled = false;
        cw.Settings.AreBrowserAcceleratorKeysEnabled = debug;
        cw.Settings.IsPasswordAutosaveEnabled = false;
        cw.Settings.IsGeneralAutofillEnabled = false;
        cw.SetVirtualHostNameToFolderMapping(HOST, appDir, CoreWebView2HostResourceAccessKind.Deny);
        cw.NewWindowRequested += delegate (object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
        cw.NavigationStarting += delegate (object s, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!e.Uri.StartsWith("https://" + HOST + "/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
        };
        cw.WebMessageReceived += OnMessage;
        await cw.AddScriptToExecuteOnDocumentCreatedAsync(Bridge(LoadBackup()));
        cw.Navigate(START);
    }

    // Le sole funzioni del PC che la pagina vede: window.BTV_DESKTOP.
    // Copia di liste, guide, preferiti e impostazioni in un file del PC, cifrato con l'account Windows (DPAPI):
    // restano anche se i dati del motore web si cancellano o cambia il motore. Solo questo utente di Windows la legge.
    static readonly byte[] BACKUP_SALT = Encoding.UTF8.GetBytes("BTV-liste-v1");
    string BackupFile() { return Path.Combine(Root(), "liste.dat"); }

    // Il contenuto per la pagina, in base64 (stringa sicura dentro lo script); vuoto se non c'è o non si legge.
    string LoadBackup()
    {
        try
        {
            string f = BackupFile();
            if (!File.Exists(f)) return "";
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(f), BACKUP_SALT, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(plain);
        }
        catch { return ""; }
    }

    void SaveBackup(string json)
    {
        if (json.Length > 4 * 1024 * 1024 || !json.StartsWith("{")) return;
        try
        {
            string f = BackupFile(), tmp = f + ".tmp";
            File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(json), BACKUP_SALT, DataProtectionScope.CurrentUser));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }
        catch { }
    }

    static string Bridge(string backup)
    {
        return "(function(){if(window.BTV_DESKTOP||!window.chrome||!window.chrome.webview)return;" +
            "var w=window.chrome.webview,send=function(m){w.postMessage(String(m));};" +
            "window.BTV_DESKTOP={version:'" + BuildInfo.Version + "',backup:'" + backup + "'," +
            "saveLists:function(j){send('save:'+j);}," +
            "keepAwake:function(on){send(on?'awake:1':'awake:0');}," +
            "fullscreen:function(){send('full');}," +
            "openUpdate:function(u){send('update:'+(u||''));}," +
            "quit:function(){send('quit');}};" +
            "document.addEventListener('keydown',function(e){if(e.keyCode===122||(e.keyCode===13&&e.altKey)){e.preventDefault();e.stopPropagation();send('full');}},true);" +
            "})();";
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://" + HOST + "/", StringComparison.OrdinalIgnoreCase)) return;
        string m;
        try { m = e.TryGetWebMessageAsString(); } catch { return; }
        if (m == "awake:1") SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
        else if (m == "awake:0") SetThreadExecutionState(ES_CONTINUOUS);
        else if (m == "full") ToggleFull();
        else if (m == "quit") Close();
        else if (m.StartsWith("save:")) SaveBackup(m.Substring(5));
        else if (m.StartsWith("update:"))
        {
            string u = m.Substring(7);
            if (!u.StartsWith(UPDATE_PREFIX) || u.IndexOf('"') >= 0 || u.IndexOf(' ') >= 0) u = UPDATE_PREFIX + "releases";
            try { Process.Start(u); } catch { }
        }
    }

    void ToggleFull()
    {
        if (!full)
        {
            before = WindowState == FormWindowState.Minimized ? FormWindowState.Maximized : WindowState;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;                   // necessario per coprire anche la barra delle applicazioni
            WindowState = FormWindowState.Maximized;
            full = true;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = before;
            full = false;
        }
    }
}
