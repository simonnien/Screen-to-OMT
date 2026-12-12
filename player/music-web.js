'use strict';
// Normal YouTube watch page; no media downloads, extracted URLs or account data.
window.createMusicWeb = async (target, id, handlers = {}) => {
  const diagnostic = (stage, message = '', code = -1) => window.playerApp.report({ event: 'diagnostic', stage, message, code });
  diagnostic('music-web-create', 'targetConnected=' + target.isConnected);
  const view = document.createElement('webview');
  view.setAttribute('partition', 'persist:youtube-account');
  view.src = 'https://www.youtube.com/watch?v=' + encodeURIComponent(id);
  target.replaceWith(view);
  let destroyed = false, timer, loading = false, ready = false, lastState = -1, seenError = '';
  let snapshot = { state: -1, time: 0, duration: 0, volume: 0, muted: true }, commands = { volume: 0, play: false };
  const player = {
    getPlayerState: () => snapshot.state, getCurrentTime: () => snapshot.time, getDuration: () => snapshot.duration,
    getVolume: () => snapshot.volume, isMuted: () => snapshot.muted,
    setVolume: value => { commands.volume = Math.max(0, Math.min(100, Number(value) || 0)); },
    mute: () => { commands.muted = true; snapshot.muted = true; try { view.setAudioMuted(true); } catch {} },
    unMute: () => { commands.muted = false; snapshot.muted = false; try { view.setAudioMuted(false); } catch {} },
    playVideo: () => { commands.play = true; }, pauseVideo: () => { commands.play = false; },
    seekTo: value => { commands.seek = Math.max(0, Number(value) || 0); },
    destroy: async () => {
      if (destroyed) return; destroyed = true; clearInterval(timer);
      try { view.setAudioMuted(true); view.stop(); } catch {}
      view.remove();
      await window.playerApp.releaseMusicWeb();
    }
  };
  async function poll() {
    if (destroyed || loading) return; loading = true;
    const pending = commands; commands = {};
    try {
      const result = await view.executeJavaScript(`(async () => {
        const video = document.querySelector('video');
        const error = document.querySelector('yt-playability-error-supported-renderers .reason, .ytp-error-content-wrap-reason');
        if (!video) return { found: false, error: error?.textContent?.trim().slice(0, 160) || '' };
        const next = ${JSON.stringify(pending)};
        if (typeof next.volume === 'number') video.volume = next.volume / 100;
        if (typeof next.muted === 'boolean') video.muted = next.muted;
        if (typeof next.seek === 'number' && Number.isFinite(video.duration)) video.currentTime = Math.min(next.seek, video.duration);
        if (next.play === true) { delete video.dataset.omtPlayError; video.play().catch(error => { if (error.name !== 'AbortError') video.dataset.omtPlayError = error.name; }); }
        else if (next.play === false) video.pause();
        const advertisement = document.getElementById('movie_player')?.classList.contains('ad-showing');
        return { found: true, state: video.ended ? (advertisement ? 3 : 0) : video.paused ? 2 : video.readyState < 3 ? 3 : 1,
          time: video.currentTime || 0, duration: Number.isFinite(video.duration) ? video.duration : 0, volume: Math.round(video.volume * 100),
          error: error?.textContent?.trim().slice(0, 160) || video.dataset.omtPlayError || '' };
      })()`, pending.play === true);
      if (destroyed) return;
      if (!result.found) { commands = { ...pending, ...commands }; if (result.error && result.error !== seenError) { seenError = result.error; handlers.error?.(result.error); } return; }
      snapshot = { ...snapshot, ...result };
      if (!ready) { ready = true; handlers.ready?.(player); }
      if (result.error && result.error !== seenError) { seenError = result.error; handlers.error?.(result.error); }
      if (lastState !== result.state) { lastState = result.state; handlers.change?.(result.state, player); }
    } catch (error) { if (!destroyed) handlers.error?.('網頁播放器控制失敗：' + String(error.message).slice(0, 100)); }
    finally { loading = false; }
  }
  view.addEventListener('did-attach', () => diagnostic('music-web-attached'));
  view.addEventListener('dom-ready', () => { if (destroyed) return; diagnostic('music-web-dom-ready', `width=${view.offsetWidth} height=${view.offsetHeight}`); view.setAudioMuted(true); clearInterval(timer); timer = setInterval(poll, 200); poll(); });
  view.addEventListener('did-fail-load', event => { diagnostic('music-web-load-failed', 'mainFrame=' + event.isMainFrame, event.errorCode); if (!destroyed && event.isMainFrame && event.errorCode !== -3) handlers.error?.(`YouTube 網頁載入失敗（${event.errorCode}）`); });
  return player;
};
