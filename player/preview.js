'use strict';
window.playerApp.onPreview(image => {
  if (typeof image === 'string' && image.startsWith('data:image/jpeg;base64,')) document.getElementById('preview').src = image;
});
