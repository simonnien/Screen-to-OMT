'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('playerApp', Object.freeze({
  state: () => ipcRenderer.invoke('player-state'),
  action: (action, value) => ipcRenderer.invoke('player-action', { action, value }),
  onState: callback => { const listener = (_, state) => callback(state); ipcRenderer.on('player-state', listener); return () => ipcRenderer.removeListener('player-state', listener); },
  onPreview: callback => { const listener = (_, image) => callback(image); ipcRenderer.on('player-preview', listener); return () => ipcRenderer.removeListener('player-preview', listener); },
  onPreviewFeedback: callback => { const listener = (_, value) => callback(value); ipcRenderer.on('preview-feedback', listener); return () => ipcRenderer.removeListener('preview-feedback', listener); },
  report: value => ipcRenderer.send('player-report', value),
  previewInput: value => ipcRenderer.send('preview-input', value),
  releaseWebsite: id => ipcRenderer.invoke('release-website', id),
  releaseMusicWeb: () => ipcRenderer.invoke('release-music-web'),
  releaseVideoWeb: () => ipcRenderer.invoke('release-video-web'),
}));
