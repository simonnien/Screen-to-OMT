'use strict';
const fs = require('node:fs');
const path = require('node:path');
module.exports = function createDiagnostics(profile) {
  const rows = []; let writes = Promise.resolve(), count = 0;
  const file = path.join(profile, 'diagnostics-current.jsonl');
  function clean(value) {
    return String(value ?? '').replace(/https?:\/\/[^\s"'<>]+/gi, '[URL]')
      .replace(/[A-Za-z]:[\\/][^\r\n"'<>)]*/g, '[PATH]')
      .replace(/\b(authorization|cookie|password|access_token|refresh_token)\s*[:=]\s*[^\s,;]+/gi, '$1=[REDACTED]')
      .replace(/[\x00-\x08\x0b\x0c\x0e-\x1f]/g, '').slice(0, 700);
  }
  function record(scope, stage, fields = {}) {
    const safe = {};
    for (const [key, value] of Object.entries(fields).slice(0, 12)) if (/^[a-zA-Z][a-zA-Z0-9]*$/.test(key)) {
      if (typeof value === 'boolean' || (typeof value === 'number' && Number.isFinite(value))) safe[key] = value;
      else if (typeof value === 'string') safe[key] = clean(value);
    }
    const row = { time: new Date().toISOString(), scope: clean(scope), stage: clean(stage), ...safe };
    rows.push(row); if (rows.length > 1000) rows.shift();
    if (count++ < 3000) writes = writes.catch(() => {}).then(() => fs.promises.appendFile(file, JSON.stringify(row) + '\n'));
    return row;
  }
  return { record, clean, rows, flush: () => writes.catch(() => {}), reset: () => { writes = fs.promises.writeFile(file, ''); } };
};
