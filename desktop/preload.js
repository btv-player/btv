/* Le sole tre funzioni del PC che la pagina può usare: schermo sempre acceso, pagina degli aggiornamenti, chiudi. */
'use strict';
const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('BTV_DESKTOP', {
  keepAwake: (on) => ipcRenderer.invoke('btv:keepAwake', !!on),
  openUpdate: () => ipcRenderer.invoke('btv:openUpdate'),
  quit: () => ipcRenderer.invoke('btv:quit')
});
