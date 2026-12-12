'use strict';
// Developer-only integration probe of our isolated app. Never connects to a user's browser.
const assert = require('node:assert/strict');
const port = Number(process.argv[2]);
if (!Number.isInteger(port) || port < 1024 || port > 65535) throw Error('Pass the isolated app CDP port');
const pause = ms => new Promise(resolve => setTimeout(resolve, ms));
async function targets() { return (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); }
async function connect(target) {
  const socket = new WebSocket(target.webSocketDebuggerUrl); let sequence = 0; const pending = new Map(), events = new Map();
  await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
  socket.onmessage = event => { const message = JSON.parse(event.data); if (!message.id) { events.get(message.method)?.(message.params); return; } const item = pending.get(message.id); if (!item) return; pending.delete(message.id); clearTimeout(item.timer); message.error ? item.reject(Error(message.error.message)) : item.resolve(message.result); };
  const send = (method, params = {}) => new Promise((resolve, reject) => { const id = ++sequence; const timer = setTimeout(() => { pending.delete(id); reject(Error('CDP timeout')); }, 12000); pending.set(id, { resolve, reject, timer }); socket.send(JSON.stringify({ id, method, params })); });
  return { close: () => socket.close(), send, on: (name, callback) => events.set(name, callback), eval: async expression => {
    const result = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
    return result.result.value;
  } };
}
async function main() {
  const list = await targets(), controller = list.find(item => new URL(item.url).pathname === '/control.html'), preview = list.find(item => new URL(item.url).pathname === '/preview.html');
  assert(controller && preview, 'Isolated player windows must exist');
  const control = await connect(controller), view = await connect(preview); const failures = [];
  try {
    console.log('fixture action:', await control.eval("window.playerApp.action('input-check')"));
    let fixture;
    for (let tries = 0; tries < 30; tries++) { fixture = (await targets()).find(item => item.url.endsWith('/input-check.html')); if (fixture) break; await pause(200); }
    if (!fixture) { console.log('FAIL preview: fixture guest was not created'); failures.push('preview'); }
    else {
      const page = await connect(fixture);
      try {
        await pause(800);
        const point = await page.eval("(()=>{const r=document.getElementById('count').getBoundingClientRect();return {x:(r.x+r.width/2)/innerWidth,y:(r.y+r.height/2)/innerHeight}})()");
        await view.eval(`(()=>{for(const type of ['mouseDown','mouseUp']) window.playerApp.previewInput({token,type,x:${point.x},y:${point.y},button:'left',clickCount:1,modifiers:[]});return true})()`);
        await pause(600);
        const counter = await page.eval("document.getElementById('count').textContent");
        console.log('native forwarded click:', counter);
        if (!counter.endsWith('1')) failures.push('preview');
        await page.eval("document.getElementById('count').click()");
        console.log('direct fixture click:', await page.eval("document.getElementById('count').textContent"));
        console.log('preview feedback:', await view.eval("document.getElementById('feedback').textContent"));
      } finally { page.close(); }
    }
    if (process.argv[3]) {
      const id = process.argv[3]; assert(/^[A-Za-z0-9_-]{11}$/.test(id), 'Use a single video ID');
      console.log('music action:', await control.eval(`window.playerApp.action('music',${JSON.stringify('https://www.youtube.com/watch?v=' + id)})`));
      await pause(8000);
      console.log('music view:', await control.eval("({status:document.getElementById('music-status').textContent,views:document.querySelectorAll('#music-decks webview').length,trace:document.getElementById('music-diagnostics').value.replace(/[A-Za-z0-9_-]{11}/g,'[ID]')})"));
      if (!(await targets()).some(item => { try { return new URL(item.url).hostname.endsWith('youtube.com'); } catch { return false; } })) failures.push('music');
    }
    if (failures.length) throw Error('REPRODUCED: ' + failures.join(', '));
  } finally { await control.eval("window.playerApp.action('stop-music')").catch(() => {}); control.close(); view.close(); }
}
module.exports = { connect, targets, pause };
if (require.main === module) main().catch(error => { console.error(error.message); process.exitCode = 1; });
