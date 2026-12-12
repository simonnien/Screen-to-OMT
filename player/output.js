'use strict';
const site = document.getElementById('site'), pair = document.getElementById('pair');
let state, website, websiteSource = '', websiteToken = '', websiteReady = false, websiteAppliedZoom = 0, siteQueue = Promise.resolve(), movie, requestedVideo = '', videoQueue = Promise.resolve();
function applyWebZoom() {
  if (!website || !websiteReady || websiteAppliedZoom === state.websiteZoom) return;
  try { website.setZoomFactor(state.websiteZoom / 100); websiteAppliedZoom = state.websiteZoom; }
  catch (error) { window.playerApp.report({ event: 'website-error', token: websiteToken, message: error.message }); }
}
async function replaceWebsite(request) {
  if ((state.websiteEnabled ? state.websiteToken : '') !== request.token) return;
  if (websiteToken === request.token) return;
  const previous = website; website = null; websiteSource = ''; websiteToken = ''; websiteReady = false; websiteAppliedZoom = 0;
  if (previous) {
    try { previous.stop(); } catch {}
    previous.remove();
  }
  await window.playerApp.releaseWebsite();
  if (!request.enabled || !state.websiteEnabled || state.websiteToken !== request.token) return;
  const view = document.createElement('webview'); website = view; websiteSource = request.url; websiteToken = request.token;
  view.setAttribute('partition', 'persist:web-pages'); view.src = request.url;
  view.addEventListener('dom-ready', () => {
    if (view !== website) return;
    websiteReady = true; applyWebZoom();
    cleanArtifact(view);
    window.playerApp.report({ event: 'website-ready', token: request.token, id: view.getWebContentsId() });
  });
  view.addEventListener('did-fail-load', event => {
    if (view === website && event.isMainFrame && event.errorCode !== -3) window.playerApp.report({ event: 'website-error', token: request.token, message: `網頁載入失敗（${event.errorCode}）。` });
  });
  site.replaceChildren(view);
}
function report(item, event, data = {}) { window.playerApp.report({ token: item.token, event, ...data }); }
function stopVideo() {
  if (!movie) return Promise.resolve();
  const previous = movie; movie = null;
  clearInterval(previous.interval); clearTimeout(previous.launch); clearTimeout(previous.timeout);
  const closing = previous.players.map(player => { try { player?.mute?.(); player?.pauseVideo?.(); return player?.destroy?.(); } catch {} });
  pair.replaceChildren(); return Promise.all(closing);
}
function cleanArtifact(view) {
  view.setAudioMuted(true);
  if (new URL(websiteSource).hostname !== 'claude.ai') return;
  view.executeJavaScript(`(() => {
    const expand=()=>{const frame=document.getElementById('frame-content');if(!frame)return;
      frame.style.cssText+=';position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;z-index:9999!important';
      const iframe=frame.querySelector('iframe');if(iframe)iframe.style.cssText+=';width:100%!important;height:100%!important;border:0!important';};
    expand();new MutationObserver(expand).observe(document.body,{childList:true,subtree:true});
  })()`).catch(() => {});
}
function applyControls(item) {
  if (movie !== item || !item.started || item.players.some(player => !player)) return;
  const key = JSON.stringify([state.videoPaused, state.videoVolume, state.seekToken]);
  if (item.controlKey === key) return; item.controlKey = key;
  if (item.web) {
    const player = item.players[0]; player.setVolume(state.videoVolume);
    state.videoVolume > 0 ? player.unMute() : player.mute();
    if (item.paused !== state.videoPaused) { state.videoPaused ? player.pauseVideo() : player.playVideo(); item.paused = state.videoPaused; }
    if (state.seekToken && item.seekToken !== state.seekToken) { player.seekTo(state.seek, true); item.seekToken = state.seekToken; }
    return;
  }
  const [left, right] = item.players;
  left.setVolume(state.videoVolume); if (state.videoVolume > 0) left.unMute(); else left.mute(); right.mute();
  if (item.paused !== state.videoPaused) {
    item.players.forEach(player => state.videoPaused ? player.pauseVideo() : player.playVideo()); item.paused = state.videoPaused;
  }
  if (state.seekToken && item.seekToken !== state.seekToken) { item.players.forEach(player => player.seekTo(state.seek, true)); item.seekToken = state.seekToken; }
}
async function startVideo(request) {
  const videoId = request.id;
  const item = { token: request.token, players: [null, null], ready: 0, started: false, requestedAt: Date.now(), paused: undefined, seekToken: '', controlKey: '', interval: null, timeout: null, launch: null };
  movie = item;
  item.timeout = setTimeout(() => { if (movie === item && !item.started) report(item, 'video-error'); }, 20000);
  for (let index = 0; index < 2; index++) {
    if (movie !== item) return;
    const half = document.createElement('div'); half.className = 'half'; const target = document.createElement('div'); half.append(target); pair.append(half);
    try {
      const player = await window.createYouTube(target, videoId, {
        ready: player => {
          if (movie !== item) { player.destroy(); return; }
          item.players[index] = player; player.mute(); item.ready++;
          if (item.ready === 2) item.launch = setTimeout(() => {
            if (movie !== item) return;
            clearTimeout(item.timeout); item.started = true;
            item.players.forEach(player => { player.seekTo(0, true); player.playVideo(); }); applyControls(item);
          }, Math.max(0, state.fadeMs - (Date.now() - item.requestedAt)));
        },
        change: (code, player) => {
          if (movie !== item || !item.started || index !== 0) return;
          if (code === 0) report(item, 'ended');
          else if (code === 3) item.players[1]?.pauseVideo();
          else if (code === 1) { if (!state.videoPaused) item.players[1]?.playVideo(); report(item, 'playing'); }
        },
        error: code => { if (movie === item) report(item, 'video-error', { message: window.youtubeError(code) + ' 可改用「單一網頁／左右同畫面」方式。' }); },
      }, 0);
      if (movie !== item) { player.destroy(); return; } else item.players[index] = player;
    } catch { if (movie === item) report(item, 'video-error'); }
  }
  if (movie !== item) return;
  item.interval = setInterval(() => {
    if (!item.started || movie !== item) return;
    try {
      const [left, right] = item.players, time = left.getCurrentTime();
      if (left.getPlayerState() === 1 && right.getPlayerState() !== 3) {
        if (Math.abs(time - right.getCurrentTime()) > 0.15) right.seekTo(time, true);
        if (!state.videoPaused && right.getPlayerState() !== 1) right.playVideo();
      }
      report(item, 'tick', { time, duration: left.getDuration() || 0 });
    } catch {}
  }, 500);
}
function startWebVideo(request) {
  const item = { web: true, token: request.token, players: [null], started: false, paused: undefined, seekToken: '', controlKey: '', interval: null, timeout: null, launch: null, requestedAt: Date.now() };
  movie = item;
  const half = document.createElement('div'); half.className = 'half';
  const target = document.createElement('div'); half.append(target);
  const mirrored = document.createElement('div'); mirrored.className = 'half mirror';
  const mirror = document.createElement('img'); mirror.alt = '同步畫面'; mirrored.append(mirror); pair.append(half, mirrored); item.mirror = mirror;
  item.timeout = setTimeout(() => { if (movie === item) report(item, 'video-error', { message: 'YouTube 網頁影片載入逾時。請確認頁面中的播放、同意或登入提示。' }); }, 30000);
  void window.createMusicWeb(target, request.id, {
    ready: player => {
      if (movie !== item) { player.destroy().catch(() => {}); return; }
      item.players[0] = player; player.mute(); player.setVolume(0);
      window.playerApp.report({ event: 'video-guest-ready', token: item.token, id: half.querySelector('webview').getWebContentsId() });
      item.launch = setTimeout(() => {
        if (movie !== item) return;
        item.started = true; player.seekTo(0, true); applyControls(item);
      }, Math.max(0, state.fadeMs - (Date.now() - item.requestedAt)));
    },
    change: code => {
      if (movie !== item || !item.started) return;
      if (code === 1) { clearTimeout(item.timeout); report(item, 'playing'); }
      else if (code === 2 && !state.videoPaused) report(item, 'video-paused');
      else if (code === 0) report(item, 'ended');
    },
    error: message => { if (movie === item) report(item, 'video-error', { message: String(message) }); }
  }, { owner: 'output', fitPlayer: true }).then(player => {
    if (movie !== item) player.destroy().catch(() => {}); else item.players[0] = player;
  }).catch(error => { if (movie === item) report(item, 'video-error', { message: error.message }); });
  item.interval = setInterval(() => {
    if (movie !== item || !item.started || !item.players[0]) return;
    if (item.players[0].getPlayerState() === 1) clearTimeout(item.timeout);
    report(item, 'tick', { time: item.players[0].getCurrentTime(), duration: item.players[0].getDuration() });
  }, 300);
}
function queueVideo(request) {
  if (requestedVideo === request.token) return;
  requestedVideo = request.token;
  videoQueue = videoQueue.catch(() => {}).then(async () => {
    await stopVideo();
    if (!request.token || requestedVideo !== request.token) return;
    if (request.engine === 'web') startWebVideo(request); else void startVideo(request);
  }).catch(error => report({ token: request.token }, 'video-error', { message: error.message }));
}
function render(next) {
  state = next;
  const request = { enabled: state.websiteEnabled, url: state.websiteURL, token: state.websiteEnabled ? state.websiteToken : '' };
  if (websiteToken !== request.token || (!request.enabled && website)) siteQueue = siteQueue.catch(() => {}).then(() => replaceWebsite(request)).catch(error => {
    window.playerApp.report({ event: 'website-error', token: request.token, message: error.message });
  });
  site.style.visibility = state.mode === 'web' ? 'visible' : 'hidden';
  applyWebZoom();
  if (state.mode === 'video' && state.videoToken && state.videoId) {
    if (movie?.token !== state.videoToken) queueVideo({ token: state.videoToken, id: state.videoId, engine: state.videoEngine }); else applyControls(movie);
  } else queueVideo({ token: '' });
}
window.playerApp.onState(render); window.playerApp.state().then(render);
window.playerApp.onPreview(frame => { if (movie?.web && movie.mirror && typeof frame?.image === 'string' && frame.image.startsWith('data:image/png;base64,')) movie.mirror.src = frame.image; });
window.addEventListener('beforeunload', () => { stopVideo().catch(() => {}); });
