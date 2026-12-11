'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('playerApp', Object.freeze({
  state: () => ipcRenderer.invoke('player-state'),
  action: (action, value) => ipcRenderer.invoke('player-action', { action, value }),
  onState: callback => { const listener = (_, state) => callback(state); ipcRenderer.on('player-state', listener); return () => ipcRenderer.removeListener('player-state', listener); },
  report: value => ipcRenderer.send('player-report', value),
}));
