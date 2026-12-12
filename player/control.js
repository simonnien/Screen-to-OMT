'use strict';
const byId = id => document.getElementById(id);
window.addEventListener('error', event => {
  byId('error').textContent = '介面錯誤：' + event.message;
  window.playerApp?.report?.({ event: 'diagnostic', stage: 'control-error', message: event.message });
});
window.playerApp.report({ event: 'diagnostic', stage: 'control-script-start' });
let state, initialized = false, activeMusic = null, requestedMusic = '', lastMusicControls = '', rampFrame = 0;
const slots = [null, null];
let musicLoadQueue = Promise.resolve();
const musicTrace = [];
function traceMusic(slot, event, player) {
  let snapshot = '';
  try { snapshot = ` state=${player.getPlayerState()} time=${Number(player.getCurrentTime()).toFixed(1)} duration=${Number(player.getDuration()).toFixed(1)} muted=${player.isMuted()} volume=${player.getVolume()}`; } catch {}
  musicTrace.push(`${new Date().toLocaleTimeString()} ${slot?.id || ''} ${String(event).replace(/https?:\/\/\S+/g, '[網址]').slice(0, 200)}${snapshot}`);
  if (musicTrace.length > 30) musicTrace.shift();
  byId('music-diagnostics').value = musicTrace.join('\n');
  window.playerApp.report({ event: 'diagnostic', stage: 'music-event', message: String(event) + snapshot });
}
const libraryVersions = { music: '', video: '' };
function chooseMedia(kind) {
  const selected = state[kind + 'Library'].find(item => item.id === byId(kind + '-list').value);
  if (selected) { byId(kind + '-name').value = selected.name; byId(kind + '-url').value = selected.url; }
}
function renderLibrary(kind) {
  const list = state[kind + 'Library'];
  const version = JSON.stringify(list);
  if (version !== libraryVersions[kind]) {
    const select = byId(kind + '-list'), previous = select.value;
    const options = list.map((item, index) => { const option = document.createElement('option'); option.value = item.id; option.textContent = `${index + 1}. ${item.name}`; return option; });
    select.replaceChildren(...options);
    if (list.some(item => item.id === previous)) select.value = previous;
    else if (list.length) { select.value = list[list.length - 1].id; chooseMedia(kind); }
    libraryVersions[kind] = version;
  }
  const selected = byId(kind + '-list').selectedIndex;
  for (const suffix of ['update', 'remove', 'play-selected']) byId(kind + '-' + suffix).disabled = selected < 0;
  byId(kind + '-previous').disabled = selected <= 0;
  byId(kind + '-next').disabled = selected < 0 || selected >= list.length - 1;
  const playing = kind === 'music' ? Boolean(state.musicToken) : state.mode === 'video';
  byId(kind + '-current').textContent = playing ? `目前${kind === 'music' ? '音樂' : '影片'}：${state[kind + 'Title'] || state[kind + 'URL']}` : '目前未播放';
}
function clock(value) { return `${Math.floor(value / 60)}:${Math.floor(value % 60).toString().padStart(2, '0')}`; }
async function action(name, value) {
  byId('error').textContent = '';
  try { const reply = await window.playerApp.action(name, value); if (!reply.ok) byId('error').textContent = reply.error; return reply.ok; }
  catch { byId('error').textContent = '控制連線已中斷，請重新開啟工具。'; return false; }
}
function musicStatus(message) { window.playerApp.report({ event: 'music-status', message }); }
function musicSettled(slot) { window.playerApp.report({ event: 'music-settled', token: slot.token }); }
function destroySlot(index) {
  const slot = slots[index]; if (!slot) return Promise.resolve();
  let closing;
  clearTimeout(slot.timeout); clearTimeout(slot.loopTimer); clearTimeout(slot.startTimer); try { slot.player?.mute(); slot.player?.pauseVideo(); closing = slot.player?.destroy(); } catch {}
  slot.container.remove(); slots[index] = null;
  return Promise.resolve(closing).catch(error => { traceMusic(slot, '關閉播放器失敗：' + error.message); throw error; });
}
function failMusic(slot, message) {
  if (slots[slot.index] !== slot) return;
  traceMusic(slot, message, slot.player);
  clearTimeout(slot.timeout); clearTimeout(slot.loopTimer); clearTimeout(slot.startTimer); musicSettled(slot);
  if (activeMusic === slot) { clearTimeout(rampFrame); activeMusic = null; slot.level = 0; try { slot.player?.mute(); } catch {} }
  lastMusicControls = ''; musicControls();
  // Keep the iframe and its actual error visible; a manual Play can recover autoplay restrictions.
  musicStatus(message + (activeMusic ? '目前音樂繼續播放。' : '播放器保留在下方，可按播放重試；或重新選播。'));
}
function loadMusic() {
  if (requestedMusic === state.musicToken) return;
  requestedMusic = state.musicToken;
  const request = { token: requestedMusic, id: state.musicId, engine: state.musicEngine };
  musicLoadQueue = musicLoadQueue.catch(() => {}).then(() => loadMusicRequest(request)).catch(error => musicStatus('切換已取消：' + error.message));
}
async function loadMusicRequest(request) {
  if (request.token !== requestedMusic) return;
  if (!request.token || !request.id) { clearTimeout(rampFrame); activeMusic = null; await Promise.all([destroySlot(0), destroySlot(1)]); musicStatus('背景音樂已停止'); return; }
  const sequential = request.engine === 'web' || slots.some(slot => slot?.engine === 'web');
  if (sequential) {
    clearTimeout(rampFrame); activeMusic = null;
    await Promise.all([destroySlot(0), destroySlot(1)]);
    await window.playerApp.releaseMusicWeb();
    if (request.token !== requestedMusic) return;
  }
  const index = activeMusic?.index === 0 ? 1 : 0; await destroySlot(index);
  if (request.token !== requestedMusic) return;
  const container = document.createElement('div'); container.className = request.engine === 'web' ? 'deck web-page' : 'deck';
  const target = document.createElement('div'); container.append(target); byId('music-decks').append(container);
  const slot = { index, token: request.token, id: request.id, engine: request.engine, container, target, player: null, level: 0, sentLevel: 0, timeout: null, loopTimer: null, startTimer: null, endedAt: 0 }; slots[index] = slot;
  traceMusic(slot, '開始載入');
  container.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  musicStatus(sequential ? '已關閉前一個播放器，正在開啟 YouTube 網頁…' : '載入下一首；開始播放後才淡出目前音樂…');
  slot.timeout = setTimeout(() => failMusic(slot, '音樂未成功開始（30 秒）。'), 30000);
  void (async () => { try {
    const create = request.engine === 'web' ? window.createMusicWeb : window.createYouTube;
    const player = await create(target, request.id, {
      ready: player => {
        if (slots[index] !== slot) { player.destroy(); return; }
        traceMusic(slot, '播放器就緒', player);
        // Request playback muted first. Only the playing event may unmute and start the fade.
        slot.player = player; player.setVolume(0); player.mute(); player.playVideo();
      },
      change: (code, player) => {
        if (slots[index] !== slot) return;
        traceMusic(slot, `YouTube 事件 ${code}`, player);
        if (code !== 1) { clearTimeout(slot.startTimer); slot.startTimer = null; }
        if (code === 0 && activeMusic !== slot) { failMusic(slot, 'YouTube 在音樂尚未開始前就回報結束。'); return; }
        if (code === 0 && activeMusic === slot) {
          if (state.musicPaused || state.mode === 'video') return;
          const now = Date.now();
          if (now - slot.endedAt < 1500) { failMusic(slot, '音樂立即結束，未能正常循環。'); return; }
          slot.endedAt = now;
          musicStatus('本首音樂已結束，正在重新循環…');
          clearTimeout(slot.loopTimer);
          slot.loopTimer = setTimeout(() => {
            if (slots[index] !== slot || activeMusic !== slot || state.musicPaused || state.mode === 'video') return;
            try { player.seekTo(0, true); player.playVideo(); } catch { failMusic(slot, '循環播放失敗。'); }
          }, 150); return;
        }
        if (code !== 1 || slot.token !== requestedMusic) return;
        if (activeMusic === slot) {
          if (state.musicPaused || state.mode === 'video') player.pauseVideo();
          else musicStatus('背景音樂播放中；換投影片不會重新開始。');
          return;
        }
        if (slot.startTimer) return;
        // Keep the current song audible until the new player has actually stayed in PLAYING.
        slot.startTimer = setTimeout(() => {
          slot.startTimer = null;
          if (slots[index] !== slot || slot.token !== requestedMusic) return;
          try {
            if (player.getPlayerState() !== 1) return;
            clearTimeout(slot.timeout); activeMusic = slot; musicSettled(slot); lastMusicControls = ''; musicControls();
          } catch { failMusic(slot, '無法確認新音樂的播放狀態。'); }
        }, 400);
      },
      error: code => failMusic(slot, request.engine === 'web' ? String(code) : window.youtubeError(code)),
    });
    if (slots[index] !== slot) player.destroy(); else slot.player = player;
  } catch (error) { failMusic(slot, error.message); } })();
}
function musicControls() {
  if (!state || !activeMusic?.player) return;
  const key = JSON.stringify([activeMusic.token, state.mode === 'video', state.musicPaused, state.musicVolume, state.fadeMs]);
  if (key === lastMusicControls) return; lastMusicControls = key;
  clearTimeout(rampFrame);
  const chosen = activeMusic, hold = state.musicPaused || state.mode === 'video';
  const destination = hold ? 0 : state.musicVolume;
  if (!hold) { try {
    if (chosen.player.getPlayerState() === 0) chosen.player.seekTo(0, true);
    chosen.player.unMute();
    if (chosen.player.getPlayerState() !== 1) chosen.player.playVideo();
  } catch {} }
  const from = slots.map(slot => slot?.level || 0), start = performance.now(), duration = state.fadeMs;
  const tick = () => {
    if (activeMusic !== chosen || slots[chosen.index] !== chosen) return;
    const progress = duration > 0 ? Math.min(1, (performance.now() - start) / duration) : 1;
    slots.forEach((slot, index) => {
      if (!slot?.player) return;
      const target = slot === chosen ? destination : 0;
      slot.level = from[index] + (target - from[index]) * progress;
      const volume = Math.round(slot.level);
      if (volume !== slot.sentLevel) { try { slot.player.setVolume(volume); slot.sentLevel = volume; } catch {} }
    });
    if (progress < 1) rampFrame = setTimeout(tick, 50);
    else {
      slots.forEach((slot, index) => { if (slot && slot !== chosen && slot.token !== requestedMusic) destroySlot(index); });
      if (hold) { try { chosen.player.pauseVideo(); } catch {} }
      if (chosen.token === requestedMusic || hold) musicStatus(state.mode === 'video' ? '影片播放中：音樂已淡出並暫停，影片結束後恢復原位置。' : state.musicPaused ? '背景音樂已淡出並暫停。' : '背景音樂播放中；換投影片不會重新開始。');
    }
  };
  rampFrame = setTimeout(tick, 50);
}
function render(next) {
  state = next;
  byId('build-version').textContent = `Web & YouTube to OMT · ${state.version || '版本資訊缺失，請完整關閉後重開'}${state.diagnosticMode ? ' · 隔離診斷環境' : ''}`;
  if (!initialized) {
    initialized = true;
    for (const [id, key] of [['source-name', 'sourceName'], ['website', 'websiteURL'], ['video-url', 'videoURL'], ['music-url', 'musicURL'], ['quality', 'quality'], ['fps', 'fps']]) byId(id).value = state[key];
  }
  renderLibrary('music'); renderLibrary('video');
  byId('music-engine').value = state.musicEngine;
  byId('video-engine').value = state.videoEngine;
  if (document.activeElement !== byId('web-zoom')) byId('web-zoom').value = state.websiteZoom;
  byId('web-zoom-value').textContent = `${state.websiteZoom}%`;
  for (const [id, value] of [['music-volume', state.musicVolume], ['video-volume', state.videoVolume], ['fade', state.fadeMs / 1000]]) if (document.activeElement !== byId(id)) byId(id).value = value;
  byId('music-level').textContent = `${state.musicVolume}%`; byId('video-level').textContent = `${state.videoVolume}%`;
  byId('status').textContent = state.status; byId('music-status').textContent = state.musicStatus;
  byId('account-status').textContent = state.accountStatus; byId('rate').textContent = state.omt ? `傳送中 · ${state.omtRate} fps` : '';
  byId('time').textContent = `${clock(state.time)}／${clock(state.duration)}`;
  byId('start-omt').disabled = state.omt || state.busy; byId('stop-omt').disabled = !state.omt || state.busy;
  for (const id of ['source-name', 'quality', 'fps']) byId(id).disabled = state.omt || state.busy;
  byId('pause-video').disabled = state.mode !== 'video'; byId('pause-video').textContent = state.videoPaused ? '繼續影片' : '暫停影片';
  byId('pause-music').textContent = state.musicPaused ? '恢復音樂' : '淡出／暫停音樂';
  byId('login').disabled = byId('logout').disabled = state.busy;
  loadMusic(); musicControls();
}
byId('start-omt').onclick = async () => { if (await action('format', { name: byId('source-name').value, quality: byId('quality').value, fps: Number(byId('fps').value) })) action('start-omt'); };
for (const [id, name] of [['stop-omt', 'stop-omt'], ['show-output', 'show-output'], ['hide-output', 'hide-output'], ['black', 'stop-all'], ['pause-video', 'pause-video'], ['stop-video', 'stop-video'], ['pause-music', 'pause-music'], ['stop-music', 'stop-music'], ['login', 'login'], ['logout', 'logout']]) byId(id).onclick = () => action(name);
byId('show-web').onclick = () => action('web', byId('website').value);
byId('play-video').onclick = () => action('video', byId('video-url').value);
byId('play-music').onclick = () => action('music', byId('music-url').value);
byId('music-engine').onchange = event => action('music-engine', event.target.value);
byId('video-engine').onchange = event => action('video-engine', event.target.value);
byId('web-zoom').onchange = event => action('web-zoom', Number(event.target.value));
byId('music-volume').oninput = event => action('music-volume', event.target.value);
byId('video-volume').oninput = event => action('video-volume', event.target.value);
byId('fade').onchange = event => action('fade', Number(event.target.value) * 1000);
byId('seek-button').onclick = () => action('seek', byId('seek').value);
for (const kind of ['music', 'video']) {
  byId(kind + '-list').onchange = () => { chooseMedia(kind); renderLibrary(kind); };
  for (const operation of ['add', 'update', 'remove']) byId(kind + '-' + operation).onclick = () => action('library', {
    kind, operation, id: byId(kind + '-list').value, name: byId(kind + '-name').value, url: byId(kind + '-url').value
  });
  byId(kind + '-play-selected').onclick = () => action('library', { kind, operation: 'play', id: byId(kind + '-list').value });
  for (const [suffix, step] of [['previous', -1], ['next', 1]]) byId(kind + '-' + suffix).onclick = () => {
    const select = byId(kind + '-list'), index = select.selectedIndex + step;
    if (index >= 0 && index < select.options.length) { select.selectedIndex = index; chooseMedia(kind); renderLibrary(kind); }
  };
}
window.playerApp.onState(render); window.playerApp.state().then(render);
byId('select-music-diagnostics').onclick = () => { byId('music-diagnostics').focus(); byId('music-diagnostics').select(); };
byId('export-diagnostics').onclick = () => action('export-diagnostics');
byId('input-check').onclick = () => action('input-check');
byId('show-native-output').onclick = () => action('show-native-output');
window.playerApp.report({ event: 'diagnostic', stage: 'control-bindings-ready' });
window.addEventListener('unhandledrejection', event => traceMusic(activeMusic, '控制錯誤：' + String(event.reason?.message || event.reason)));
window.addEventListener('beforeunload', () => { clearTimeout(rampFrame); destroySlot(0); destroySlot(1); });
