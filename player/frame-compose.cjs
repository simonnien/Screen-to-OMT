'use strict';
function duplicateLeft(bytes, width, height) {
  if (!Buffer.isBuffer(bytes) || !Number.isInteger(width) || !Number.isInteger(height) || width < 2 || width % 2 || height < 1 || bytes.length !== width * height * 4) throw Error('Invalid BGRA frame');
  const stride = width * 4, half = stride / 2;
  for (let row = 0; row < height; row++) bytes.copy(bytes, row * stride + half, row * stride, row * stride + half);
  return bytes;
}
module.exports = { duplicateLeft };
