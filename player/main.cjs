'use strict';
const { app, BrowserWindow, ipcMain, session, dialog, webContents, nativeImage } = require('electron');
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const http = require('node:http');
const { formats, webURL, videoID, level, sourceName, accountURL, mediaItem, mediaLibrary } = require('./rules.cjs');
const { duplicateLeft } = require('./frame-compose.cjs');

// Account data belongs to this Windows user and this computer, never the portable ZIP.
const diagnosticMode = process.argv.includes('--diagnostic') || app.getVersion().includes('diagnostic');
const profilePath = path.join(app.getPath('appData'), 'Screen-to-OMT-Web-Player' + (diagnosticMode ? '-Diagnostics' : ''));
fs.mkdirSync(profilePath, { recursive: true });
app.setPath('userData', profilePath);
app.commandLine.appendSwitch('disable-background-media-suspend');
if (!app.requestSingleInstanceLock({ version: app.getVersion() })) {
  dialog.showErrorBox('舊視窗仍在執行', `請先關閉這個工具的所有舊視窗，再重新開啟。這次要啟動的版本：${app.getVersion()}。`);
  app.exit(0);
}
const diagnostics = require('./diagnostics.cjs')(profilePath);
diagnostics.reset();
diagnostics.record('app', 'start', { version: app.getVersion(), electron: process.versions.electron, chrome: process.versions.chrome, platform: process.platform, arch: process.arch, isolated: diagnosticMode });
const preferences = path.join(app.getPath('userData'), 'player-preferences.json');
let controller, output, preview, previewTimer, previewCapturing = false, previewAt = 0, account, youtube, websites, helper, captureTimer, captureEpoch = 0, busy = false, exiting = false, server, uiOrigin;
app.on('second-instance', () => { if (controller && !controller.isDestroyed()) { controller.show(); controller.focus(); } });
let measuredFrames = 0, measuredAt = Date.now();
let musicPriorityUntil = 0, preferenceWrites = Promise.resolve();
let websiteGuest = null, videoGuest = null;
const inputQueues = new WeakMap();
function browserInput(target, command, parameters) {
  const queued = (inputQueues.get(target) || Promise.resolve()).catch(() => {}).then(async () => {
    if (target.isDestroyed()) throw Error('網頁內容已關閉。');
    if (!target.debugger.isAttached()) target.debugger.attach('1.3');
    return target.debugger.sendCommand(command, parameters);
  });
  inputQueues.set(target, queued); return queued;
}
let saved = {};
try { saved = JSON.parse(fs.readFileSync(preferences, 'utf8')); } catch {}
const state = {
  version: app.getVersion(), diagnosticMode,
  websiteURL: '', videoURL: '', musicURL: '', sourceName: 'Web YouTube 32x9', quality: '540p', fps: 30,
  musicVolume: 60, videoVolume: 100, fadeMs: 800,
  ...Object.fromEntries(Object.entries(saved).filter(([key]) => ['websiteURL', 'videoURL', 'musicURL', 'sourceName', 'quality', 'fps', 'musicVolume', 'videoVolume', 'fadeMs'].includes(key))),
  mode: 'black', websiteEnabled: false, websiteToken: '', videoId: '', videoToken: '', videoPaused: false,
  musicId: '', musicToken: '', musicPaused: true, seek: 0, seekToken: '', time: 0, duration: 0,
  omt: false, busy: false, omtRate: 0, status: '尚未開始 OMT', musicStatus: '背景音樂尚未開始',
  accountStatus: '登入資料保存在本機；請由 YouTube 頁面確認帳號。'
};
state.musicLibrary = mediaLibrary(saved.musicLibrary);
state.videoLibrary = mediaLibrary(saved.videoLibrary);
state.musicTitle = ''; state.videoTitle = '';
state.musicEngine = saved.musicEngine === 'embed' ? 'embed' : 'web';
state.videoEngine = saved.videoEngine === 'embed' ? 'embed' : 'web';
state.websiteZoom = Number.isFinite(saved.websiteZoom) ? Math.max(50, Math.min(150, saved.websiteZoom)) : 100;
if (!formats[state.quality]) state.quality = '540p';
if (![30, 60].includes(state.fps)) state.fps = 30;
for (const key of ['musicVolume', 'videoVolume']) { try { state[key] = level(state[key]); } catch { state[key] = 60; } }
try { state.fadeMs = level(state.fadeMs, 5000); } catch { state.fadeMs = 800; }
try { state.sourceName = sourceName(state.sourceName); } catch { state.sourceName = 'Web YouTube 32x9'; }
function token() { return `${Date.now()}-${Math.random().toString(16).slice(2)}`; }
function persist() {
  const data = {};
  for (const key of ['websiteURL', 'videoURL', 'musicURL', 'sourceName', 'quality', 'fps', 'musicVolume', 'videoVolume', 'fadeMs']) data[key] = state[key];
  data.musicLibrary = state.musicLibrary; data.videoLibrary = state.videoLibrary;
  data.musicEngine = state.musicEngine;
  data.videoEngine = state.videoEngine;
  data.websiteZoom = state.websiteZoom;
  const snapshot = JSON.stringify(data);
  preferenceWrites = preferenceWrites.catch(() => {}).then(async () => {
    await fs.promises.writeFile(preferences + '.tmp', snapshot);
    await fs.promises.rename(preferences + '.tmp', preferences);
  });
  return preferenceWrites;
}
function publish() {
  for (const win of [controller, output]) if (win && !win.isDestroyed()) win.webContents.send('player-state', { ...state, busy });
}
function trusted(event) {
  try { const url = new URL(event.senderFrame.url); return url.origin === uiOrigin && ['/control.html', '/output.html'].includes(url.pathname); }
  catch { return false; }
}
async function serveUI() {
  const files = { '/control.html': 'text/html; charset=utf-8', '/output.html': 'text/html; charset=utf-8', '/control.js': 'text/javascript; charset=utf-8',
    '/output.js': 'text/javascript; charset=utf-8', '/youtube.js': 'text/javascript; charset=utf-8', '/style.css': 'text/css; charset=utf-8',
    '/preview.html': 'text/html; charset=utf-8', '/preview.js': 'text/javascript; charset=utf-8', '/music-web.js': 'text/javascript; charset=utf-8',
    '/input-check.html': 'text/html; charset=utf-8', '/input-check.js': 'text/javascript; charset=utf-8',
    '/input-frame-check.html': 'text/html; charset=utf-8', '/input-frame-check.js': 'text/javascript; charset=utf-8' };
  server = http.createServer((request, response) => {
    let route; try { route = new URL(request.url, 'http://localhost').pathname; } catch { response.writeHead(400); return response.end(); }
    if (request.method === 'GET' && route === '/input-check-click') {
      const count = Number(new URL(request.url, 'http://localhost').searchParams.get('count'));
      if (Number.isInteger(count) && count > 0 && count <= 10000) diagnostics.record('input-check', 'button-clicked', { count });
      response.writeHead(204); return response.end();
    }
    if (request.method !== 'GET' || !files[route]) { response.writeHead(404); return response.end(); }
    response.writeHead(200, { 'Content-Type': files[route], 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff', 'Referrer-Policy': 'strict-origin-when-cross-origin' });
    fs.createReadStream(path.join(__dirname, route.slice(1))).pipe(response);
  });
  await new Promise((resolve, reject) => { server.once('error', reject); server.listen(0, '127.0.0.1', resolve); });
  uiOrigin = `http://127.0.0.1:${server.address().port}`;
}
function controlOnly(event) { if (!trusted(event) || event.sender !== controller?.webContents) throw Error('不允許的控制來源。'); }
function preferencesFor(ses, withWebview = false) {
  return { session: ses, preload: path.join(__dirname, 'preload.cjs'), contextIsolation: true, sandbox: true,
    nodeIntegration: false, webSecurity: true, webviewTag: withWebview, backgroundThrottling: false, autoplayPolicy: 'no-user-gesture-required' };
}
function secure(win, withWebview) {
  const role = win === controller ? 'controller' : win === output ? 'output' : 'preview';
  win.webContents.on('preload-error', (_event, _file, error) => diagnostics.record(role, 'preload-error', { message: error.message }));
  win.webContents.on('render-process-gone', (_event, details) => diagnostics.record(role, 'renderer-gone', { reason: details.reason, exitCode: details.exitCode }));
  win.webContents.on('did-fail-load', (_event, code, _description, _url, isMainFrame) => diagnostics.record(role, 'load-failed', { code, isMainFrame }));
  win.webContents.on('did-finish-load', () => diagnostics.record(role, 'document-ready'));
  win.webContents.on('did-attach-webview', (_event, guest) => diagnostics.record(role, 'guest-attached', { id: guest.id, type: guest.getType(), host: guest.hostWebContents?.id || -1 }));
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  win.webContents.on('will-navigate', event => event.preventDefault());
  if (withWebview) win.webContents.on('will-attach-webview', (event, prefs, params) => {
    try {
      diagnostics.record(role, 'attach-request', { partition: params.partition || '(missing)', preferencePartition: prefs.partition || '(missing)', hasSource: Boolean(params.src) });
      webURL(params.src);
      const musicView = (win === controller || win === output) && params.partition === 'persist:youtube-account';
      if (musicView) {
        const url = new URL(params.src);
        if (url.origin !== 'https://www.youtube.com' || url.pathname !== '/watch') throw Error('Unexpected music page');
        videoID(params.src);
      } else if (win !== output || params.partition !== 'persist:web-pages') throw Error('Unexpected website session');
      delete prefs.preload; prefs.nodeIntegration = false; prefs.contextIsolation = true; prefs.sandbox = true; prefs.webSecurity = true;
      diagnostics.record(role, 'attach-allowed');
    } catch (error) {
      diagnostics.record(role, 'attach-denied', { message: error.message }); event.preventDefault();
      if (win === controller) state.musicStatus = '播放器建立遭拒：' + error.message;
      else state.status = '網頁建立遭拒：' + error.message;
      publish();
    }
  });
}
function createOutput() {
  if (output && !output.isDestroyed()) return output;
  const [width, height] = formats[state.quality];
  output = new BrowserWindow({ title: 'Web YouTube 32x9 Output', width, height, useContentSize: true, show: false,
    frame: true, backgroundColor: '#000000', webPreferences: preferencesFor(youtube, true) });
  output.setAspectRatio(32 / 9); output.setMenu(null); secure(output, true);
  output.setContentSize(width, height);
  output.on('close', event => { if (!exiting) { event.preventDefault(); output.hide(); } });
  output.webContents.on('did-finish-load', publish);
  output.loadURL(uiOrigin + '/output.html');
  return output;
}
function previewImage(image) {
  if ((!preview || preview.isDestroyed() || !preview.isVisible()) && (!output || output.isDestroyed() || !output.isVisible())) return;
  if (image.isEmpty() || Date.now() - previewAt < 500) return;
  previewAt = Date.now();
  const data = { image: 'data:image/png;base64,' + image.toPNG().toString('base64'), version: state.version,
    token: state.mode === 'web' ? state.websiteToken : state.videoToken };
  if (preview && !preview.isDestroyed()) preview.webContents.send('player-preview', data);
  if (state.mode === 'video' && state.videoEngine === 'web' && output && !output.isDestroyed()) output.webContents.send('player-preview', data);
}
function videoFrame(image) {
  const [width, height] = formats[state.quality];
  const bytes = duplicateLeft(image.resize({ width, height, quality: 'good' }).toBitmap({ scaleFactor: 1 }), width, height);
  return { image: nativeImage.createFromBitmap(bytes, { width, height, scaleFactor: 1 }), bytes };
}
function showPreview() {
  if (preview && !preview.isDestroyed()) { preview.show(); preview.focus(); return; }
  preview = new BrowserWindow({ title: 'OMT 小型預覽', width: 820, height: 310, minWidth: 420, minHeight: 180,
    backgroundColor: '#000000', webPreferences: preferencesFor(youtube) });
  preview.setMenu(null); secure(preview, false);
  preview.on('close', event => { if (!exiting) { event.preventDefault(); preview.hide(); } });
  preview.loadURL(uiOrigin + '/preview.html');
}
async function previewWithoutOMT() {
  if (exiting || helper || previewCapturing || !preview?.isVisible() || !output || output.isDestroyed()) return;
  previewCapturing = true;
  try { let image = await output.webContents.capturePage(undefined, { stayHidden: true, stayAwake: true }); if (!image.isEmpty() && state.mode === 'video' && state.videoEngine === 'web') image = videoFrame(image).image; previewImage(image); }
  catch {} finally { previewCapturing = false; }
}
function showAccount(url = 'https://www.youtube.com/') {
  if (account && !account.isDestroyed()) { account.show(); account.focus(); return; }
  account = new BrowserWindow({ width: 1100, height: 780, title: 'YouTube 登入／帳號',
    webPreferences: { session: youtube, nodeIntegration: false, contextIsolation: true, sandbox: true, webSecurity: true } });
  account.setMenu(null);
  account.webContents.on('page-title-updated', event => event.preventDefault());
  account.webContents.on('did-navigate', (_event, target) => {
    if (account && !account.isDestroyed()) account.setTitle(`YouTube 登入／帳號 · ${new URL(target).hostname}`);
  });
  account.webContents.on('will-navigate', (event, target) => { if (!accountURL(target)) event.preventDefault(); });
  account.webContents.on('will-redirect', (event, target) => { if (!accountURL(target)) event.preventDefault(); });
  account.webContents.setWindowOpenHandler(({ url: target }) => {
    if (accountURL(target)) account.loadURL(target);
    return { action: 'deny' };
  });
  account.on('closed', () => {
    account = null; youtube.flushStorageData(); youtube.cookies.flushStore().catch(() => {});
    state.accountStatus = '本機登入環境已保存；是否登入請從 YouTube 頁面的帳號圖示確認。'; publish();
  });
  account.loadURL(url);
}
function sendBytes(stream, bytes) {
  return new Promise((resolve, reject) => {
    if (stream.destroyed || !stream.writable) return reject(Error('OMT 接收程序已結束。'));
    stream.write(bytes, error => error ? reject(error) : resolve());
  });
}
async function startOMT() {
  if (helper) return;
  const [width, height] = formats[state.quality]; const win = createOutput(); win.setContentSize(width, height); showPreview();
  const native = path.join(process.resourcesPath, 'app.asar.unpacked', 'native');
  const directory = fs.existsSync(path.join(native, 'OmtVideoSender.exe')) ? native : path.join(__dirname, 'native');
  const child = spawn(path.join(directory, 'OmtVideoSender.exe'), [sourceName(state.sourceName), String(width), String(height), String(state.fps)],
    { cwd: directory, windowsHide: true, stdio: ['pipe', 'ignore', 'pipe'] });
  helper = child;
  child.stdin.on('error', () => {});
  child.on('exit', () => {
    if (helper !== child) return;
    helper = null; state.omt = false; ++captureEpoch; clearTimeout(captureTimer);
    state.status = 'OMT 已停止；若無法啟動，請確認完整解壓縮與防火牆設定。'; publish();
  });
  await new Promise((resolve, reject) => {
    let text = ''; const timeout = setTimeout(() => reject(Error('等待 OMT 啟動逾時。')), 8000);
    const fail = () => { clearTimeout(timeout); reject(Error('OMT 元件無法啟動，請使用完整 Windows 安裝包。')); };
    child.once('error', fail); child.once('exit', fail);
    child.stderr.on('data', bytes => {
      text = (text + bytes.toString()).slice(-1024);
      if (text.includes('READY')) { clearTimeout(timeout); child.removeListener('exit', fail); child.removeListener('error', fail); resolve(); }
    });
  });
  if (helper !== child || child.exitCode !== null) throw Error('OMT 程序已結束，請確認完整元件後重新開始。');
  state.omt = true; state.status = `OMT 來源：${state.sourceName}｜${width}×${height}`;
  const epoch = ++captureEpoch; measuredFrames = 0; measuredAt = Date.now(); publish();
  const capture = async () => {
    const began = Date.now();
    try {
      if (epoch !== captureEpoch || helper !== child || win.isDestroyed()) return;
      const image = await win.webContents.capturePage(undefined, { stayHidden: true, stayAwake: true });
      if (epoch !== captureEpoch || helper !== child) return;
      if (!image.isEmpty()) {
        const composed = state.mode === 'video' && state.videoEngine === 'web' ? videoFrame(image) : null;
        previewImage(composed ? composed.image : image);
        const size = image.getSize();
        const frame = size.width === width && size.height === height ? image : image.resize({ width, height, quality: 'good' });
        const bytes = composed ? composed.bytes : frame.toBitmap({ scaleFactor: 1 });
        if (bytes.length !== width * height * 4) throw Error('畫面尺寸不符，請重新開始 OMT。');
        const header = Buffer.alloc(8); header.writeInt32LE(width); header.writeInt32LE(height, 4);
        await sendBytes(child.stdin, header); await sendBytes(child.stdin, bytes); measuredFrames++;
        if (Date.now() - measuredAt >= 1000) { state.omtRate = Math.round(measuredFrames * 1000 / (Date.now() - measuredAt)); measuredFrames = 0; measuredAt = Date.now(); publish(); }
      }
    } catch (error) {
      if (epoch === captureEpoch) { await stopOMT(); state.status = error.message || 'OMT 擷取已停止。'; publish(); } return;
    }
    const limit = Date.now() < musicPriorityUntil ? Math.min(15, state.fps) : state.fps;
    if (epoch === captureEpoch) captureTimer = setTimeout(capture, Math.max(0, 1000 / limit - (Date.now() - began)));
  };
  captureTimer = setTimeout(capture, 0);
}
async function stopOMT() {
  ++captureEpoch; clearTimeout(captureTimer); const child = helper; helper = null; state.omt = false; state.omtRate = 0;
  if (child) {
    child.stdin.end();
    await new Promise(resolve => {
      if (child.exitCode !== null) return resolve();
      const timeout = setTimeout(() => { child.kill(); resolve(); }, 3000);
      child.once('exit', () => { clearTimeout(timeout); resolve(); });
    });
  }
  state.status = 'OMT 已停止，最後已送出黑畫面。'; publish();
}
function stopPlayback() {
  musicPriorityUntil = 0;
  state.mode = 'black'; state.websiteEnabled = false; state.videoPaused = true; state.musicPaused = true;
  state.musicToken = ''; state.videoToken = ''; state.musicId = ''; state.videoId = ''; state.status = '播放已停止；OMT 開啟時維持黑畫面。'; publish();
}
function playMedia(kind, url, title = '') {
  const id = videoID(url);
  if (kind === 'music') {
    musicPriorityUntil = Date.now() + 35000;
    state.musicId = id; state.musicURL = String(url).trim(); state.musicToken = token(); state.musicPaused = false; state.musicTitle = title;
  } else {
    videoGuest = null;
    state.videoId = id; state.videoURL = String(url).trim(); state.videoToken = token(); state.videoPaused = false;
    state.seek = 0; state.seekToken = ''; state.mode = 'video'; state.time = state.duration = 0;
    state.videoTitle = title; state.status = '載入左右影片，背景音樂淡出中…'; createOutput();
  }
}
function libraryAction(value) {
  if (!value || !['music', 'video'].includes(value.kind)) throw Error('清單類型無效。');
  const key = value.kind + 'Library', list = state[key];
  const index = list.findIndex(item => item.id === value.id);
  if (value.operation === 'add') {
    if (list.length >= 200) throw Error('每份清單最多 200 個項目。');
    state[key] = [...list, { id: token(), ...mediaItem(value) }];
  } else {
    if (index < 0) throw Error('請先選擇清單項目。');
    if (value.operation === 'update') state[key] = list.map((item, i) => i === index ? { id: item.id, ...mediaItem(value) } : item);
    else if (value.operation === 'remove') state[key] = list.filter((_item, i) => i !== index);
    else if (value.operation === 'play') playMedia(value.kind, list[index].url, list[index].name);
    else throw Error('清單操作無效。');
  }
}
async function logout() {
  const choice = await dialog.showMessageBox(controller, { type: 'question', buttons: ['取消', '登出此工具'], defaultId: 0, cancelId: 0,
    message: '停止播放並登出這個工具的 YouTube？', detail: '只清除此工具的 YouTube 登入資料，不影響 Chrome、Edge 或其他電腦。' });
  if (choice.response !== 1) return;
  const wasActive = Boolean(helper);
  stopPlayback(); await stopOMT(); if (account && !account.isDestroyed()) account.close();
  if (output && !output.isDestroyed()) { output.destroy(); output = null; }
  await controller.loadURL(uiOrigin + '/control.html');
  await youtube.clearStorageData({ storages: ['cookies', 'localstorage', 'indexdb', 'serviceworkers', 'cachestorage'] });
  await youtube.cookies.flushStore();
  state.accountStatus = '已清除此工具的 YouTube 登入資料。';
  // If OMT was active, rebuild its output view and restart capture with the same source name.
  if (wasActive) await startOMT(); publish();
}
async function closeGuests(host, wantedSession) {
  const guests = webContents.getAllWebContents().filter(guest => !guest.isDestroyed() && guest.hostWebContents === host && guest.getType() === 'webview' && (!wantedSession || guest.session === wantedSession));
  diagnostics.record('browser', 'close-guests', { host: host.id, count: guests.length });
  await Promise.all(guests.map(guest => new Promise((resolve, reject) => {
    if (guest.isDestroyed()) return resolve();
    const timer = setTimeout(() => { guest.removeListener('destroyed', done); reject(Error('前一個網頁尚未關閉，已取消載入下一個。')); }, 3000);
    const done = () => { clearTimeout(timer); resolve(); };
    guest.once('destroyed', done);
    try { guest.close({ waitForBeforeUnload: false }); }
    catch (error) { clearTimeout(timer); if (guest.isDestroyed()) resolve(); else reject(error); }
  })));
}
ipcMain.handle('release-website', async event => {
  if (!trusted(event) || event.sender !== output?.webContents) throw Error('不允許的來源。');
  await closeGuests(output.webContents, websites);
});
ipcMain.handle('release-music-web', async event => { controlOnly(event); await closeGuests(controller.webContents); });
ipcMain.handle('release-video-web', async event => { if (!trusted(event) || event.sender !== output?.webContents) throw Error('不允許的來源。'); await closeGuests(output.webContents, youtube); });
ipcMain.on('preview-input', (event, data) => {
  const feedback = (ok, reason, target) => {
    if (data?.type === 'mouseMove') return;
    diagnostics.record('preview', ok ? 'input-sent' : 'input-rejected', { type: data?.type || '', reason, target: target?.id || -1, targetType: target && !target.isDestroyed() ? target.getType() : '', outputVisible: Boolean(output?.isVisible()) });
    if (event.sender === preview?.webContents && !event.sender.isDestroyed()) event.sender.send('preview-feedback', { ok, reason });
  };
  try {
    if (event.sender !== preview?.webContents || new URL(event.senderFrame.url).href !== uiOrigin + '/preview.html' || !data) { feedback(false, '來源驗證未通過'); return; }
    const expected = state.mode === 'web' ? state.websiteToken : state.mode === 'video' ? state.videoToken : '';
    if (!expected || data.token !== expected || !output || output.isDestroyed()) { feedback(false, '尚未播放或預覽畫面已過期'); return; }
    const singleVideo = state.mode === 'video' && state.videoEngine === 'web';
    const target = state.mode === 'web' ? websiteGuest : singleVideo ? videoGuest : output.webContents;
    if (!target || target.isDestroyed() || (state.mode === 'web' && target.hostWebContents !== output.webContents)) { feedback(false, '尚未取得可操作的網頁內容'); return; }
    const modifiers = Array.isArray(data.modifiers) ? data.modifiers.filter(item => ['shift', 'control', 'alt', 'meta', 'leftButtonDown', 'rightButtonDown'].includes(item)) : [];
    const keyModifiers = (modifiers.includes('alt') ? 1 : 0) | (modifiers.includes('control') ? 2 : 0) | (modifiers.includes('meta') ? 4 : 0) | (modifiers.includes('shift') ? 8 : 0);
    if (data.type === 'text') { if (typeof data.text === 'string' && data.text.length <= 4000) browserInput(target, 'Input.insertText', { text: data.text }).then(() => feedback(true, '文字已送達', target)).catch(error => feedback(false, diagnostics.clean(error.message))); return; }
    if (['keyDown', 'keyUp'].includes(data.type)) {
      if (typeof data.keyCode === 'string' && data.keyCode.length <= 30) {
        const keys = { Return: ['Enter',13], Escape:['Escape',27], Backspace:['Backspace',8], Delete:['Delete',46], Tab:['Tab',9], Left:['ArrowLeft',37], Right:['ArrowRight',39], Up:['ArrowUp',38], Down:['ArrowDown',40], Home:['Home',36], End:['End',35], PageUp:['PageUp',33], PageDown:['PageDown',34] };
        const mapped = keys[data.keyCode] || [data.keyCode, data.keyCode.length === 1 ? data.keyCode.toUpperCase().charCodeAt(0) : 0];
        const parameters = { type: data.type, key: mapped[0], windowsVirtualKeyCode: mapped[1], modifiers: keyModifiers };
        if (data.type === 'keyDown' && !(keyModifiers & 7)) { if (data.keyCode.length === 1) parameters.text = data.keyCode; else if (data.keyCode === 'Return') parameters.text = '\r'; }
        browserInput(target, 'Input.dispatchKeyEvent', parameters).then(() => feedback(true, '按鍵已送達', target)).catch(error => feedback(false, diagnostics.clean(error.message)));
      }
      return;
    }
    if (!['mouseDown', 'mouseUp', 'mouseMove', 'mouseWheel'].includes(data.type) || !Number.isFinite(data.x) || !Number.isFinite(data.y) || data.x < 0 || data.x > 1 || data.y < 0 || data.y > 1) return;
    const [fullWidth, height] = output.getContentSize(), width = singleVideo ? Math.floor(fullWidth / 2) : fullWidth;
    const x = singleVideo ? (data.x < 0.5 ? data.x * 2 : (data.x - 0.5) * 2) : data.x;
    const zoom = target.getZoomFactor();
    const input = { type: { mouseDown:'mousePressed',mouseUp:'mouseReleased',mouseMove:'mouseMoved',mouseWheel:'mouseWheel' }[data.type], x: Math.min(width - 1, x * width) / zoom, y: Math.min(height - 1, data.y * height) / zoom, modifiers: keyModifiers };
    if (data.type === 'mouseWheel') {
      input.deltaX = -Math.max(-1200, Math.min(1200, Number(data.deltaX) || 0)) / zoom; input.deltaY = -Math.max(-1200, Math.min(1200, Number(data.deltaY) || 0)) / zoom;
    } else {
      input.button = data.type === 'mouseMove' ? 'none' : ['left', 'right', 'middle'].includes(data.button) ? data.button : 'left'; input.clickCount = data.clickCount === 2 ? 2 : 1;
      input.buttons = (modifiers.includes('leftButtonDown') ? 1 : 0) | (modifiers.includes('rightButtonDown') ? 2 : 0);
      if (data.type === 'mouseDown') input.buttons |= input.button === 'right' ? 2 : input.button === 'middle' ? 4 : 1;
    }
    browserInput(target, 'Input.dispatchMouseEvent', input).then(() => { previewAt = 0; feedback(true, '已送達頁面（包含內嵌框架）', target); }).catch(error => feedback(false, diagnostics.clean(error.message)));
  } catch (error) { feedback(false, diagnostics.clean(error.message)); }
});
ipcMain.handle('player-state', event => { if (!trusted(event)) throw Error('不允許的來源。'); return { ...state, busy }; });
ipcMain.handle('player-action', async (event, request) => {
  try {
    controlOnly(event); if (!request || typeof request.action !== 'string') throw Error('不允許的操作。');
    const { action, value } = request;
    diagnostics.record('control', 'action', { action });
    if (busy && ['start-omt', 'stop-omt', 'format', 'logout'].includes(action)) throw Error('正在開始或停止，請稍候。');
    switch (action) {
      case 'web': state.websiteURL = webURL(value); state.websiteToken = token(); websiteGuest = null; state.videoToken = ''; state.websiteEnabled = true; state.mode = 'web'; createOutput(); break;
      case 'input-check': state.websiteURL = uiOrigin + '/input-check.html'; state.websiteToken = token(); websiteGuest = null; state.videoToken = ''; state.websiteEnabled = true; state.mode = 'web'; createOutput(); diagnostics.record('input-check', 'requested'); break;
      case 'input-frame-check': state.websiteURL = uiOrigin + '/input-frame-check.html'; state.websiteToken = token(); websiteGuest = null; state.videoToken = ''; state.websiteEnabled = true; state.mode = 'web'; createOutput(); break;
      case 'video': playMedia('video', value); break;
      case 'music': playMedia('music', value); break;
      case 'music-engine':
        if (!['web', 'embed'].includes(value)) throw Error('播放方式無效。');
        state.musicEngine = value; if (state.musicId) state.musicToken = token(); break;
      case 'video-engine':
        if (!['web', 'embed'].includes(value)) throw Error('播放方式無效。');
        state.videoEngine = value; if (state.mode === 'video') { videoGuest = null; state.videoToken = token(); } break;
      case 'web-zoom': state.websiteZoom = Math.max(50, Math.min(150, level(value, 150))); break;
      case 'library': libraryAction(value); break;
      case 'pause-video': state.videoPaused = !state.videoPaused; break;
      case 'stop-video': state.mode = state.websiteEnabled ? 'web' : 'black'; state.videoToken = ''; state.status = '影片已停止，背景音樂恢復。'; break;
      case 'pause-music': state.musicPaused = !state.musicPaused; break;
      case 'stop-music': state.musicPaused = true; state.musicToken = ''; state.musicId = ''; musicPriorityUntil = 0; break;
      case 'stop-all': stopPlayback(); break;
      case 'video-volume': state.videoVolume = level(value); break;
      case 'music-volume': state.musicVolume = level(value); break;
      case 'fade': state.fadeMs = level(value, 5000); break;
      case 'seek': state.seek = level(value, state.duration || 86400); state.seekToken = token(); break;
      case 'format':
        if (helper || !formats[value?.quality] || ![30, 60].includes(value?.fps)) throw Error('請先停止 OMT，再選擇畫質與幀率。');
        state.quality = value.quality; state.fps = value.fps; state.sourceName = sourceName(value.name); break;
      case 'show-output': createOutput(); showPreview(); break;
      case 'hide-output': preview?.hide(); break;
      case 'show-native-output': {
        const win = createOutput(); win.show(); win.focus(); diagnostics.record('output', 'native-window-shown'); break;
      }
      case 'export-diagnostics': {
        const result = await dialog.showSaveDialog(controller, { title: '匯出播放與點擊診斷', defaultPath: 'Screen-to-OMT-diagnostics.txt', filters: [{ name: '診斷文字', extensions: ['txt'] }] });
        if (!result.canceled && result.filePath) {
          const header = { version: app.getVersion(), electron: process.versions.electron, platform: process.platform, arch: process.arch, isolated: diagnosticMode, mode: state.mode, musicEngine: state.musicEngine, quality: state.quality, fps: state.fps, omt: state.omt, websiteEnabled: state.websiteEnabled, musicRequested: Boolean(state.musicToken) };
          await fs.promises.writeFile(result.filePath, JSON.stringify(header) + '\n' + diagnostics.rows.map(row => JSON.stringify(row)).join('\n') + '\n');
        }
        break;
      }
      case 'login': showAccount(); break;
      case 'logout': busy = true; publish(); try { await logout(); } finally { busy = false; } break;
      case 'start-omt': busy = true; publish(); try { await startOMT(); } catch (error) { await stopOMT(); throw error; } finally { busy = false; } break;
      case 'stop-omt': busy = true; publish(); try { await stopOMT(); } finally { busy = false; } break;
      default: throw Error('不允許的操作。');
    }
    await persist(); publish(); return { ok: true };
  } catch (error) { diagnostics.record('control', 'action-error', { message: error.message }); publish(); return { ok: false, error: error.message || '操作未完成。' }; }
});
ipcMain.on('player-report', (event, data) => {
  if (!trusted(event) || !data || typeof data.event !== 'string') return;
  if (data.event === 'diagnostic') {
    diagnostics.record(event.sender === controller?.webContents ? 'music-ui' : 'output-ui', String(data.stage || 'unknown'), { message: String(data.message || ''), code: Number.isFinite(data.code) ? data.code : -1 }); return;
  }
  if (event.sender === controller?.webContents) {
    if (data.event === 'music-settled' && data.token === state.musicToken) musicPriorityUntil = Date.now() + state.fadeMs + 1000;
    if (data.event === 'music-status' && typeof data.message === 'string') {
      if (state.musicStatus !== data.message.slice(0, 160)) diagnostics.record('music', 'status', { message: data.message });
      state.musicStatus = data.message.slice(0, 160); publish();
    } return;
  }
  if (event.sender === output?.webContents && data.event === 'website-ready' && data.token === state.websiteToken && Number.isInteger(data.id)) {
    const guest = webContents.fromId(data.id);
    if (guest && !guest.isDestroyed() && guest.hostWebContents === output.webContents && guest.getType() === 'webview') websiteGuest = guest;
    diagnostics.record('output', 'website-ready-report', { id: data.id, found: Boolean(guest), accepted: websiteGuest === guest, guestType: guest && !guest.isDestroyed() ? guest.getType() : '', host: guest?.hostWebContents?.id || -1 });
    return;
  }
  if (event.sender === output?.webContents && data.event === 'video-guest-ready' && data.token === state.videoToken && Number.isInteger(data.id)) {
    const guest = webContents.fromId(data.id);
    if (guest && !guest.isDestroyed() && guest.hostWebContents === output.webContents && guest.session === youtube) videoGuest = guest;
    return;
  }
  if (event.sender === output?.webContents && data.event === 'website-error' && data.token === state.websiteToken) {
    state.status = String(data.message || '網頁切換失敗。').slice(0, 160); publish(); return;
  }
  if (event.sender !== output?.webContents || data.token !== state.videoToken || state.mode !== 'video') return;
  if (data.event === 'ended' || data.event === 'video-error') {
    state.mode = state.websiteEnabled ? 'web' : 'black'; state.videoToken = '';
    state.status = data.event === 'ended' ? '影片已結束，背景音樂恢復。' : String(data.message || 'YouTube 無法播放；請確認網路或登入限制。背景音樂恢復。').slice(0, 160);
  } else if (data.event === 'tick' && Number.isFinite(data.time) && Number.isFinite(data.duration)) {
    state.time = level(data.time, 1e8); state.duration = level(data.duration, 1e8);
  } else if (data.event === 'playing') { state.videoPaused = false; state.status = '左右同步播放中（只播放一份聲音）'; }
  else if (data.event === 'video-paused') { state.videoPaused = true; state.status = '影片已暫停'; }
  publish();
});
app.whenReady().then(async () => {
  app.setAppUserModelId('org.screentoomt.webplayer');
  await serveUI();
  youtube = session.fromPartition('persist:youtube-account'); websites = session.fromPartition('persist:web-pages');
  for (const ses of [youtube, websites]) {
    ses.setPermissionRequestHandler((_contents, _permission, callback) => callback(false));
    ses.setPermissionCheckHandler(() => false);
    ses.on('will-download', event => event.preventDefault());
  }
  app.on('web-contents-created', (_event, contents) => {
    diagnostics.record('browser', 'contents-created', { id: contents.id, type: contents.getType() });
    if (contents.getType() === 'webview') {
      if (contents.session === youtube) contents.setAudioMuted(true);
      contents.setWindowOpenHandler(() => ({ action: 'deny' }));
      contents.on('will-navigate', (event, url) => { try { webURL(url); if (contents.session === youtube && !accountURL(url)) event.preventDefault(); } catch { event.preventDefault(); } });
      contents.on('will-redirect', (event, url) => { if (contents.session === youtube && !accountURL(url)) event.preventDefault(); });
    }
  });
  controller = new BrowserWindow({ title: '網頁／YouTube → OMT', width: 1140, height: 850, minWidth: 820, minHeight: 650,
    backgroundColor: '#101722', webPreferences: preferencesFor(youtube, true) });
  controller.setMenu(null); secure(controller, true);
  controller.webContents.on('did-finish-load', publish); controller.loadURL(uiOrigin + '/control.html');
  showPreview(); previewTimer = setInterval(previewWithoutOMT, 250);
  controller.on('close', event => {
    if (exiting) return;
    event.preventDefault(); exiting = true; clearInterval(previewTimer); stopPlayback();
    stopOMT().finally(async () => { await preferenceWrites.catch(() => {}); await diagnostics.flush(); youtube.flushStorageData(); await youtube.cookies.flushStore().catch(() => {}); server?.close(); app.quit(); });
  });
});
app.on('window-all-closed', () => app.quit());
