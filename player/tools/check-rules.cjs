'use strict';
// Optional source checks for the user/developer to run; packaging does not execute them.
const assert = require('node:assert/strict');
const { formats, videoID, webURL, sourceName, level, accountURL } = require('../rules.cjs');
for (const [width, height] of Object.values(formats)) assert.equal(width * 9, height * 32);
for (const value of ['https://youtu.be/M7lc1UVf-VE?t=3', 'https://www.youtube.com/watch?v=M7lc1UVf-VE', 'https://www.youtube.com/shorts/M7lc1UVf-VE']) assert.equal(videoID(value), 'M7lc1UVf-VE');
for (const value of ['https://youtube.com.example.org/watch?v=M7lc1UVf-VE', 'https://youtube.com/playlist?list=abc', 'javascript:alert(1)']) assert.throws(() => videoID(value));
assert.equal(webURL('https://example.org/board'), 'https://example.org/board');
assert.throws(() => webURL('file:///example.txt')); assert.throws(() => level(Infinity));
assert.throws(() => sourceName('')); assert.throws(() => sourceName('name\nargument'));
assert.equal(level(110), 100); assert.equal(level(-1), 0);
assert.equal(accountURL('https://accounts.google.com/'), true);
assert.equal(accountURL('https://www.youtube.com/'), true);
for (const value of ['https://accounts.google.com.example.org/', 'https://docs.google.com/', 'https://example.googleusercontent.com/', 'http://accounts.google.com/', 'https://user:password@accounts.google.com/']) assert.equal(accountURL(value), false);
console.log('URL, app-account navigation, format and numeric rules passed.');
