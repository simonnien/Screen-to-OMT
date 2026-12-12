'use strict';
let count = 0;
document.getElementById('count').onclick = () => {
  document.getElementById('count').textContent = '點擊次數：' + (++count);
  fetch('/input-check-click?count=' + count).catch(() => {});
};
