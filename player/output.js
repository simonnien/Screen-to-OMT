'use strict';
const site = document.getElementById('site'), pair = document.getElementById('pair');
let state, website, websiteSource = '', movie;
function report(item, event, data = {}) { window.playerApp.report({ token: item.token, event, ...data }); }
function stopVideo() {
  if (!movie) return;
  clearInterval(movie.interval); clearTimeout(movie.launch); clearTimeout(movie.timeout);
  movie.players.forEach(player => { try { player?.mute(); player?.pauseVideo(); player?.destroy(); } catch {} });
  movie = null; pair.replaceChildren();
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
  const [left, right] = item.players;
  left.setVolume(state.videoVolume); if (state.videoVolume > 0) left.unMute(); else left.mute(); right.mute();
  if (item.paused !== state.videoPaused) {
    item.players.forEach(player => state.videoPaused ? player.pauseVideo() : player.playVideo()); item.paused = state.videoPaused;
  }
  if (state.seekToken && item.seekToken !== state.seekToken) { item.players.forEach(player => player.seekTo(state.seek, true)); item.seekToken = state.seekToken; }
}
async function startVideo() {
  stopVideo();
  const videoId = state.videoId;
  const item = { token: state.videoToken, players: [null, null], ready: 0, started: false, requestedAt: Date.now(), paused: undefined, seekToken: '', controlKey: '', interval: null, timeout: null, launch: null };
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
        error: () => { if (movie === item) report(item, 'video-error'); },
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
function render(next) {
  state = next;
  if (state.websiteEnabled && state.websiteURL && websiteSource !== state.websiteURL) {
    websiteSource = state.websiteURL; website = document.createElement('webview');
    website.setAttribute('partition', 'persist:web-pages'); website.src = websiteSource;
    const view = website; view.addEventListener('dom-ready', () => { if (view === website) cleanArtifact(view); }); site.replaceChildren(view);
  }
  if (!state.websiteEnabled) { websiteSource = ''; website = null; site.replaceChildren(); }
  site.style.visibility = state.mode === 'web' ? 'visible' : 'hidden';
  if (state.mode === 'video' && state.videoToken && state.videoId) {
    if (movie?.token !== state.videoToken) startVideo(); else applyControls(movie);
  } else stopVideo();
}
window.playerApp.onState(render); window.playerApp.state().then(render);
window.addEventListener('beforeunload', stopVideo);
