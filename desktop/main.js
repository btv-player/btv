/* BTV per Windows: la stessa app delle TV (cartella www) in una finestra.
 * La pagina è servita da app://btv/ (non da file://: così funzionano Worker, IndexedDB e la CSP 'self').
 * I fornitori IPTV non mandano intestazioni CORS e spesso usano http: in un browser normale verrebbero bloccati,
 * quindi la finestra ha webSecurity spento. In compenso la pagina non ha accesso a Node, è isolata (sandbox),
 * non può aprire altre finestre né navigare altrove, e carica solo il codice dell'app (CSP in index.html). */
'use strict';
const { app, BrowserWindow, protocol, net, ipcMain, shell, powerSaveBlocker, Menu } = require('electron');
const path = require('path');
const { pathToFileURL } = require('url');

const ROOT = path.join(__dirname, 'www');
const RELEASES = 'https://github.com/btv-player/btv/releases/latest';

protocol.registerSchemesAsPrivileged([
  { scheme: 'app', privileges: { standard: true, secure: true, supportFetchAPI: true, corsEnabled: true, stream: true } }
]);

if (!app.requestSingleInstanceLock()) app.quit();

let win = null, blocker = -1;

function createWindow() {
  win = new BrowserWindow({
    width: 1600, height: 900, minWidth: 960, minHeight: 540,
    backgroundColor: '#0b0d12', show: false, title: 'BTV', autoHideMenuBar: true,
    icon: path.join(__dirname, 'www', 'icon.png'),
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true, nodeIntegration: false, sandbox: true,
      webSecurity: false,                 // vedi sopra: liste e canali dei fornitori (http, senza CORS)
      spellcheck: false, devTools: !app.isPackaged
    }
  });
  Menu.setApplicationMenu(null);
  win.once('ready-to-show', () => { win.maximize(); win.show(); });
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  win.webContents.on('will-navigate', (e, url) => { if (!url.startsWith('app://btv/')) e.preventDefault(); });
  // F11 o Alt+Invio: schermo intero
  win.webContents.on('before-input-event', (e, input) => {
    if (input.type !== 'keyDown') return;
    if (input.key === 'F11' || (input.key === 'Enter' && input.alt)) { win.setFullScreen(!win.isFullScreen()); e.preventDefault(); }
  });
  win.on('closed', () => { win = null; });
  win.loadURL('app://btv/index.html');
}

app.on('second-instance', () => { if (win) { if (win.isMinimized()) win.restore(); win.focus(); } });

app.whenReady().then(() => {
  // Solo i file dentro www: niente altro del disco è raggiungibile dalla pagina.
  protocol.handle('app', (req) => {
    const u = new URL(req.url);
    const rel = decodeURIComponent(u.pathname).replace(/^\/+/, '') || 'index.html';
    const file = path.normalize(path.join(ROOT, rel));
    if (u.host !== 'btv' || (file !== ROOT && !file.startsWith(ROOT + path.sep))) return new Response('', { status: 404 });
    return net.fetch(pathToFileURL(file).toString());
  });

  ipcMain.handle('btv:keepAwake', (e, on) => {
    if (on && blocker < 0) blocker = powerSaveBlocker.start('prevent-display-sleep');
    if (!on && blocker >= 0) { powerSaveBlocker.stop(blocker); blocker = -1; }
  });
  ipcMain.handle('btv:openUpdate', () => shell.openExternal(RELEASES));
  ipcMain.handle('btv:quit', () => app.quit());

  createWindow();
});

app.on('window-all-closed', () => app.quit());
