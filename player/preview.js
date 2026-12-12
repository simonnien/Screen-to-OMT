'use strict';
window.addEventListener('error', event => { document.getElementById('feedback').textContent = '預覽介面錯誤：' + event.message; });
const image = document.getElementById('preview'), keyboard = document.getElementById('keyboard');
let token = '', lastMove = 0;
window.playerApp.onPreview(frame => {
  if (typeof frame?.image !== 'string' || !frame.image.startsWith('data:image/png;base64,')) return;
  image.src = frame.image; token = frame.token;
});
window.playerApp.onPreviewFeedback(value => { document.getElementById('feedback').textContent = (value.ok ? '已轉送：' : '未轉送：') + value.reason; });
function modifiers(event) {
  return [['shift', event.shiftKey], ['control', event.ctrlKey], ['alt', event.altKey], ['meta', event.metaKey], ['leftButtonDown', event.buttons & 1], ['rightButtonDown', event.buttons & 2]].filter(item => item[1]).map(item => item[0]);
}
function point(event, clamp = false) {
  const ratio = image.naturalWidth > 0 && image.naturalHeight > 0 ? image.naturalWidth / image.naturalHeight : 32 / 9;
  const rect = image.getBoundingClientRect(), width = Math.min(rect.width, rect.height * ratio), height = width / ratio;
  const x = (event.clientX - rect.left - (rect.width - width) / 2) / width, y = (event.clientY - rect.top - (rect.height - height) / 2) / height;
  if (!width || !height || !token || (!clamp && (x < 0 || x > 1 || y < 0 || y > 1))) return null;
  return { x: Math.max(0, Math.min(1, x)), y: Math.max(0, Math.min(1, y)) };
}
for (const [name, type] of [['pointerdown', 'mouseDown'], ['pointerup', 'mouseUp'], ['pointermove', 'mouseMove']]) image.addEventListener(name, event => {
  const location = point(event, image.hasPointerCapture(event.pointerId));
  if (!location) { if (type === 'mouseDown') document.getElementById('feedback').textContent = '尚未收到可操作畫面，或點到畫面外的黑邊。'; return; }
  if (type === 'mouseMove' && performance.now() - lastMove < 25) return;
  lastMove = performance.now();
  if (type === 'mouseDown') { image.setPointerCapture(event.pointerId); keyboard.focus({ preventScroll: true }); }
  if (type === 'mouseDown') document.getElementById('feedback').textContent = '已點擊，等待主程式回應…';
  window.playerApp.previewInput({ token, type, ...location, modifiers: modifiers(event), button: ['left', 'middle', 'right'][event.button] || 'left', clickCount: event.detail === 2 ? 2 : 1 });
  if (type === 'mouseUp' && image.hasPointerCapture(event.pointerId)) image.releasePointerCapture(event.pointerId);
  event.preventDefault();
});
image.addEventListener('wheel', event => {
  const location = point(event); if (!location) return;
  const factor = event.deltaMode === 1 ? 20 : event.deltaMode === 2 ? 300 : 1;
  window.playerApp.previewInput({ token, type: 'mouseWheel', ...location, modifiers: modifiers(event), deltaX: -event.deltaX * factor, deltaY: -event.deltaY * factor }); event.preventDefault();
}, { passive: false });
image.addEventListener('contextmenu', event => event.preventDefault()); image.ondragstart = () => false;
const special = { Enter: 'Return', Escape: 'Escape', Backspace: 'Backspace', Delete: 'Delete', Tab: 'Tab', ArrowLeft: 'Left', ArrowRight: 'Right', ArrowUp: 'Up', ArrowDown: 'Down', Home: 'Home', End: 'End', PageUp: 'PageUp', PageDown: 'PageDown' };
for (const [name, type] of [['keydown', 'keyDown'], ['keyup', 'keyUp']]) keyboard.addEventListener(name, event => {
  if (event.isComposing || (!special[event.key] && event.key.length !== 1)) return;
  window.playerApp.previewInput({ token, type, keyCode: special[event.key] || event.key, modifiers: modifiers(event) }); event.preventDefault();
});
keyboard.addEventListener('input', event => {
  if (event.isComposing) return;
  if (keyboard.value) window.playerApp.previewInput({ token, type: 'text', text: keyboard.value.slice(0, 4000) }); keyboard.value = '';
});
keyboard.addEventListener('compositionend', () => {
  if (keyboard.value) window.playerApp.previewInput({ token, type: 'text', text: keyboard.value.slice(0, 4000) }); keyboard.value = '';
});
