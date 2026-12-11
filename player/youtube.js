'use strict';
window.loadYouTube = (() => {
  let pending;
  return () => pending ||= new Promise((resolve, reject) => {
    if (window.YT?.Player) return resolve(window.YT);
    const timeout = setTimeout(() => { pending = null; reject(Error('YouTube 播放器載入逾時，請確認網路。')); }, 20000);
    window.onYouTubeIframeAPIReady = () => { clearTimeout(timeout); resolve(window.YT); };
    const script = document.createElement('script'); script.src = 'https://www.youtube.com/iframe_api';
    script.onerror = () => { clearTimeout(timeout); pending = null; reject(Error('無法載入 YouTube，請確認網路。')); };
    document.head.append(script);
  });
})();
window.createYouTube = async (element, id, handlers = {}, controls = 1) => {
  const YT = await window.loadYouTube();
  if (!element.isConnected) throw Error('播放要求已取消。');
  return new YT.Player(element, { width: '100%', height: '100%', videoId: id,
    playerVars: { autoplay: 0, controls, rel: 0, playsinline: 1, origin: location.origin },
    events: { onReady: event => handlers.ready?.(event.target), onStateChange: event => handlers.change?.(event.data, event.target),
      onError: event => handlers.error?.(event.data), onAutoplayBlocked: () => handlers.error?.('autoplay') } });
};
window.youtubeError = code => code === 101 || code === 150 ? `此影片不允許嵌入（${code}），請換另一支影片。`
  : code === 2 ? 'YouTube 網址或影片識別碼無效（2）。'
  : code === 5 ? 'YouTube HTML5 播放器無法播放（5）。'
  : code === 100 ? 'YouTube 影片不存在、已刪除或為私人影片（100）。'
  : code === 153 ? 'YouTube 無法辨識播放器來源（153）。'
  : code === 'autoplay' ? 'YouTube 阻擋自動播放，請在播放器按播放。'
  : `YouTube 無法播放（${code}），請確認網路、影片可見性或登入限制。`;
