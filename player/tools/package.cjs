'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const asar = require('@electron/asar');

async function main() {
  const root = path.resolve(__dirname, '..');
  const repository = path.resolve(root, '..');
  const project = require(path.join(root, 'package.json'));
  const version = project.devDependencies.electron;
  const compiler = path.join(process.env.WINDIR, 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe');
  const native = path.join(root, 'native');
  const compile = spawnSync(compiler, ['/nologo', '/target:exe', '/platform:x64', '/optimize+', '/out:' + path.join(native, 'OmtVideoSender.exe'), path.join(native, 'OmtVideoSender.cs')], { stdio: 'inherit' });
  if (compile.status !== 0) throw Error('OMT helper compilation failed');
  for (const file of ['libomt.dll', 'libvmx.dll', 'libomtnet.dll']) fs.copyFileSync(path.join(repository, 'vendor', 'omt', 'Libraries', 'Winx64', file), path.join(native, file));
  fs.copyFileSync(path.join(repository, 'vendor', 'omt', 'LICENSE.txt'), path.join(native, 'OMT-LICENSE.txt'));
  const runtime = path.join(root, 'dist', `Web-YouTube-to-OMT-Windows-${project.version}`);
  const repack = process.argv.includes('--repack');
  if (fs.existsSync(runtime) && fs.readdirSync(runtime).length && !repack) throw Error('Output exists; choose a new version or inspect it before replacing.');
  fs.mkdirSync(runtime, { recursive: true });
  if (!repack) {
    const { downloadArtifact } = await import('@electron/get');
    // @electron/get verifies the official release checksums; do not disable that check.
    const zip = await downloadArtifact({ version, artifactName: 'electron', platform: 'win32', arch: 'x64' });
    const quote = value => "'" + value.replace(/'/g, "''") + "'";
    const extract = spawnSync('powershell.exe', ['-NoProfile', '-Command', `$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::ExtractToDirectory(${quote(zip)},${quote(runtime)})`], { stdio: 'inherit' });
    if (extract.status !== 0) throw Error('Electron archive extraction failed');
    fs.renameSync(path.join(runtime, 'electron.exe'), path.join(runtime, 'Web-YouTube-to-OMT.exe'));
  } else if (!fs.existsSync(path.join(runtime, 'Web-YouTube-to-OMT.exe'))) throw Error('No existing runtime to repack');
  fs.mkdirSync(path.join(runtime, 'resources'), { recursive: true });
  const stage = path.join(root, '.cache', 'app-' + Date.now()); fs.mkdirSync(stage, { recursive: true });
  for (const name of ['package.json', 'main.cjs', 'rules.cjs', 'preload.cjs', 'diagnostics.cjs', 'frame-compose.cjs', 'youtube.js', 'music-web.js', 'control.js', 'control.html', 'output.js', 'output.html', 'preview.js', 'preview.html', 'input-check.js', 'input-check.html', 'input-frame-check.js', 'input-frame-check.html', 'style.css', 'LICENSE', 'THIRD_PARTY.md']) fs.copyFileSync(path.join(root, name), path.join(stage, name));
  fs.cpSync(native, path.join(stage, 'native'), { recursive: true });
  await asar.createPackageWithOptions(stage, path.join(runtime, 'resources', 'app.asar'), { unpackDir: 'native' });
  fs.copyFileSync(path.join(root, 'README.md'), path.join(runtime, '使用說明.md'));
  fs.copyFileSync(path.join(root, 'LICENSE'), path.join(runtime, 'APP-LICENSE.txt'));
  fs.copyFileSync(path.join(native, 'OMT-LICENSE.txt'), path.join(runtime, 'OMT-LICENSE.txt'));
  const argumentsForBuild = project.version.includes('diagnostic') ? ' --diagnostic' : '';
  fs.writeFileSync(path.join(runtime, '啟動網址播放工具.cmd'), '@echo off\r\nstart "" "%~dp0Web-YouTube-to-OMT.exe"' + argumentsForBuild + '\r\n');
  fs.writeFileSync(path.join(runtime, 'Start-Diagnostics.cmd'), '@echo off\r\nstart "" "%~dp0Web-YouTube-to-OMT.exe" --diagnostic\r\n');
  console.log('Built portable Windows tool:', runtime);
}
main().catch(error => { console.error(error.message); process.exitCode = 1; });
