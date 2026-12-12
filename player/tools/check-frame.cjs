'use strict';
const assert=require('node:assert/strict');
const {duplicateLeft}=require('../frame-compose.cjs');
const frame=Buffer.from([
  1,2,3,255, 4,5,6,255, 70,71,72,255, 80,81,82,255,
  11,12,13,255, 14,15,16,255, 90,91,92,255, 100,101,102,255
]);
assert.deepEqual([...duplicateLeft(frame,4,2)],[
  1,2,3,255, 4,5,6,255, 1,2,3,255, 4,5,6,255,
  11,12,13,255, 14,15,16,255, 11,12,13,255, 14,15,16,255
]);
assert.throws(()=>duplicateLeft(Buffer.alloc(12),3,1));
assert.throws(()=>duplicateLeft(Buffer.alloc(8),4,1));
console.log('PASS: single-frame BGRA duplication, row boundaries and invalid dimensions');
