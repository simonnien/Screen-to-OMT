'use strict';
// Normal YouTube watch page; no media downloads, extracted URLs or account data.
window.createMusicWeb = async (target, id, handlers = {}, options = {}) => {
  const diagnostic = (stage, message = '', code = -1) => window.playerApp.report({ event: 'diagnostic', stage, message, code });
  diagnostic('music-web-create', 'targetConnected=' + target.isConnected);
  const view = document.createElement('webview');
  view.setAttribute('partition', 'persist:youtube-account');
  view.src = 'https://www.youtube.com/watch?v=' + encodeURIComponent(id);
  target.replaceWith(view);
  let destroyed = false, timer, loading = false, ready = false, lastState = -1, lastEndSequence = 0, seenError = '';
  let snapshot = { state: -1, time: 0, duration: 0, volume: 0, muted: true }, commands = { volume: 0, play: false };
  let wantedVolume = 0, wantedMuted = true;
  const player = {
    getPlayerState: () => snapshot.state, getCurrentTime: () => snapshot.time, getDuration: () => snapshot.duration,
    getVolume: () => snapshot.volume, isMuted: () => snapshot.muted,
    setVolume: value => { wantedVolume = Math.max(0, Math.min(100, Number(value) || 0)); commands.volume = wantedVolume; },
    mute: () => { wantedMuted = true; commands.muted = true; snapshot.muted = true; try { view.setAudioMuted(true); } catch {} },
    unMute: () => { wantedMuted = false; commands.muted = false; snapshot.muted = false; try { view.setAudioMuted(false); } catch {} },
    playVideo: () => { commands.play = true; }, pauseVideo: () => { commands.play = false; },
    seekTo: value => { commands.seek = Math.max(0, Number(value) || 0); },
    destroy: async () => {
      if (destroyed) return; destroyed = true; clearInterval(timer);
      try { view.setAudioMuted(true); view.stop(); } catch {}
      view.remove();
      await (options.owner === 'output' ? window.playerApp.releaseVideoWeb() : window.playerApp.releaseMusicWeb());
    }
  };
  async function poll() {
    if (destroyed || loading) return; loading = true;
    const pending = commands; commands = {};
    pending.volume = wantedVolume; pending.muted = wantedMuted;
    try {
      const result = await view.executeJavaScript(`(async () => {
        const video = document.querySelector('video');
        const error = document.querySelector('yt-playability-error-supported-renderers .reason, .ytp-error-content-wrap-reason');
        if (!video) return { found: false, error: error?.textContent?.trim().slice(0, 160) || '' };
        if (!video.dataset.screenToOmtObserved) {
          video.dataset.screenToOmtObserved = '1';
          globalThis.__screenToOmtEnds = globalThis.__screenToOmtEnds || 0;
          video.addEventListener('ended', () => { if (video.dataset.screenToOmtAd !== '1') globalThis.__screenToOmtEnds++; });
        }
        const next = ${JSON.stringify(pending)};
        const player = document.getElementById('movie_player');
        const logicalVolume = typeof player?.getVolume === 'function' ? player.getVolume() : video.volume * 100;
        if (typeof next.volume === 'number' && Math.abs(logicalVolume - next.volume) > 0.01) {
          if (typeof player?.setVolume === 'function') player.setVolume(next.volume); else video.volume = next.volume / 100;
        }
        if (typeof next.muted === 'boolean' && video.muted !== next.muted) {
          if (next.muted && typeof player?.mute === 'function') player.mute();
          else if (!next.muted && typeof player?.unMute === 'function') player.unMute();
          else video.muted = next.muted;
        }
        if (typeof next.seek === 'number' && Number.isFinite(video.duration)) {
          if (typeof player?.seekTo === 'function') player.seekTo(Math.min(next.seek, video.duration), true);
          else video.currentTime = Math.min(next.seek, video.duration);
        }
        if (next.play === true) {
          delete video.dataset.omtPlayError;
          if (typeof player?.playVideo === 'function') player.playVideo();
          else video.play().catch(error => { if (error.name !== 'AbortError') video.dataset.omtPlayError = error.name; });
        } else if (next.play === false) { if (typeof player?.pauseVideo === 'function') player.pauseVideo(); else video.pause(); }
        const advertisement = player?.classList.contains('ad-showing');
        video.dataset.screenToOmtAd = advertisement ? '1' : '0';
        if (${Boolean(options.fitPlayer)} && !video.paused && video.readyState >= 3) {
          const host = document.getElementById('movie_player');
          if (host) {
            host.style.position = 'fixed'; host.style.inset = '0'; host.style.width = '100vw'; host.style.height = '100vh'; host.style.zIndex = '9999';
            document.documentElement.style.overflow = 'hidden'; document.body.style.overflow = 'hidden';
          }
        }
        return { found: true, state: typeof player?.getPlayerState === 'function' ? player.getPlayerState() : video.paused ? 2 : video.readyState < 3 ? 3 : 1, ended: globalThis.__screenToOmtEnds || 0,
          time: video.currentTime || 0, duration: Number.isFinite(video.duration) ? video.duration : 0, volume: typeof player?.getVolume === 'function' ? player.getVolume() : Math.round(video.volume * 100),
          error: error?.textContent?.trim().slice(0, 160) || video.dataset.omtPlayError || '' };
      })()`, pending.play === true);
      if (destroyed) return;
      if (!result.found) { commands = { ...pending, ...commands }; if (result.error && result.error !== seenError) { seenError = result.error; handlers.error?.(result.error); } return; }
      snapshot = { ...snapshot, ...result };
      if (!ready) { ready = true; handlers.ready?.(player); }
      const endedEvent = result.ended > lastEndSequence;
      if (endedEvent) { lastEndSequence = result.ended; handlers.change?.(0, player); }
      if (result.error && result.error !== seenError) { seenError = result.error; handlers.error?.(result.error); }
      if (lastState !== result.state) { lastState = result.state; if (!(endedEvent && result.state === 0)) handlers.change?.(result.state, player); }
    } catch (error) { if (!destroyed) handlers.error?.('網頁播放器控制失敗：' + String(error.message).slice(0, 100)); }
    finally { loading = false; }
  }
  view.addEventListener('did-attach', () => diagnostic('music-web-attached'));
  view.addEventListener('dom-ready', () => { if (destroyed) return; lastEndSequence = 0; diagnostic('music-web-dom-ready', `width=${view.offsetWidth} height=${view.offsetHeight}`); view.setAudioMuted(true); clearInterval(timer); timer = setInterval(poll, 200); poll(); });
  view.addEventListener('did-fail-load', event => { diagnostic('music-web-load-failed', 'mainFrame=' + event.isMainFrame, event.errorCode); if (!destroyed && event.isMainFrame && event.errorCode !== -3) handlers.error?.(`YouTube 網頁載入失敗（${event.errorCode}）`); });
  return player;
};
