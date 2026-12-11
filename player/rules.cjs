'use strict';
const formats = Object.freeze({ '540p': [1920, 540], '720p': [2560, 720], '1080p': [3840, 1080] });
function webURL(value) {
  const url = new URL(String(value || '').trim());
  if (!['https:', 'http:'].includes(url.protocol) || url.username || url.password) throw Error('請使用 http 或 https 網址。');
  return url.href;
}
function videoID(value) {
  const text = String(value || '').trim();
  if (/^[A-Za-z0-9_-]{11}$/.test(text)) return text;
  const url = new URL(webURL(text)); let id = '';
  if (url.hostname === 'youtu.be') id = url.pathname.slice(1).split('/')[0];
  else if (['youtube.com', 'www.youtube.com', 'm.youtube.com', 'www.youtube-nocookie.com'].includes(url.hostname)) {
    const parts = url.pathname.split('/'); id = ['embed', 'shorts', 'live'].includes(parts[1]) ? parts[2] : url.searchParams.get('v');
  }
  if (!/^[A-Za-z0-9_-]{11}$/.test(id || '')) throw Error('請貼上單支 YouTube 影片網址，不是播放清單。');
  return id;
}
function level(value, max = 100) {
  const number = Number(value); if (!Number.isFinite(number)) throw Error('數值無效。');
  return Math.max(0, Math.min(max, number));
}
function sourceName(value) {
  const name = String(value || '').trim();
  if (!name || name.length > 40 || /[\x00-\x1f\x7f"\\]/.test(name)) throw Error('OMT 名稱請使用 1–40 個字，不含換行、引號或反斜線。');
  return name;
}
function accountURL(value) {
  try {
    const u = new URL(value);
    return u.protocol === 'https:' && !u.username && !u.password &&
      (u.hostname === 'youtube.com' || u.hostname.endsWith('.youtube.com') || ['accounts.google.com', 'myaccount.google.com', 'www.google.com'].includes(u.hostname));
  }
  catch { return false; }
}
function mediaItem(value) {
  if (!value || typeof value !== 'object') throw Error('清單項目無效。');
  const name = String(value.name || '').trim();
  const url = String(value.url || '').trim();
  if (!name || name.length > 100 || /[\x00-\x1f\x7f]/.test(name)) throw Error('請填寫 1–100 字的名稱。');
  if (url.length > 2048) throw Error('網址過長。');
  videoID(url);
  return { name, url };
}
function mediaLibrary(value) {
  if (!Array.isArray(value)) return [];
  const result = [], seen = new Set();
  for (const entry of value.slice(0, 200)) {
    try {
      if (typeof entry.id !== 'string' || !/^[A-Za-z0-9_-]{1,80}$/.test(entry.id) || seen.has(entry.id)) continue;
      result.push({ id: entry.id, ...mediaItem(entry) }); seen.add(entry.id);
    } catch {}
  }
  return result;
}
module.exports = { formats, webURL, videoID, level, sourceName, accountURL, mediaItem, mediaLibrary };
