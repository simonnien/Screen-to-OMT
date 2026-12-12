'use strict';
const assert = require('node:assert/strict');
const { connect, targets, pause } = require('./repro-live.cjs');
const id = process.argv[3], qaPort = Number(process.argv[4]);
assert(/^[A-Za-z0-9_-]{11}$/.test(id || ''), 'Pass video ID');
async function main() {
  const control = await connect((await targets()).find(t=>t.url.endsWith('/control.html')));
  let page;
  const act = async (name, value) => { const result = await control.eval(`window.playerApp.action(${JSON.stringify(name)},${JSON.stringify(value)})`); assert(result.ok,result.error); };
  const snapshot = () => page.eval("(()=>{const v=document.querySelector('video');return v&&{time:v.currentTime,duration:v.duration,paused:v.paused,muted:v.muted,volume:v.volume,logicalVolume:document.getElementById('movie_player')?.getVolume?.(),readyState:v.readyState,audioDecoded:v.webkitAudioDecodedByteCount||0,error:v.error?.code||0}})()");
  try {
    await act('stop-all'); await act('music-volume',60); await act('music-engine','web');
    await act('music','https://www.youtube.com/watch?v='+id);
    for(let tries=0;tries<60;tries++) {
      const t=(await targets()).find(t=>t.type==='webview'&&t.url.includes('youtube.com/watch'));
      if(t&&!page)page=await connect(t);
      if(page){try{const s=await snapshot();if(s&&!s.paused&&!s.muted&&s.logicalVolume>50&&s.volume>0&&s.time>0.3)break;}catch{}}
      await pause(300);
    }
    assert(page,'YouTube webview created');
    const first=await snapshot();await pause(1600);const second=await snapshot();
    console.log('Playback:',first,second);
    assert(second.time>first.time+0.7,'Media time must advance');assert(!second.muted&&second.volume>0&&Math.abs(second.logicalVolume-60)<1,'Media must be unmuted at selected player volume');
    if(qaPort){const qa=await(await fetch('http://127.0.0.1:'+qaPort+'/status')).json();console.log('Audio engine:',qa.guests);assert(qa.guests.some(g=>g.audible&&!g.muted),'Chromium must report audible output');}
    await act('pause-music');await pause(1400);const held=await snapshot();assert(held.paused,'Pause must reach real media');
    await pause(650);assert(Math.abs((await snapshot()).time-held.time)<0.15,'Paused time must stay fixed');
    await act('pause-music');await pause(1600);assert(!(await snapshot()).paused,'Resume must reach real media');
    await act('music-volume',30);await pause(1400);assert(Math.abs((await snapshot()).logicalVolume-30)<1,'Volume must reach real player');
    await act('video','https://www.youtube.com/watch?v='+id);await pause(1500);assert((await snapshot()).paused,'Foreground video must pause music');
    await act('stop-video');await pause(1600);assert(!(await snapshot()).paused,'Stopping video must resume music');
    console.log('PASS: playback, audio engine, pause, resume, volume, foreground duck and restore');
    await act('video','https://www.youtube.com/watch?v='+id);
    let duration=0;
    for(let n=0;n<50;n++){duration=await control.eval("window.playerApp.state().then(s=>s.duration)");if(duration>2)break;await pause(250);}
    assert(duration>2,'Foreground duration available');await act('seek',duration-0.5);
    let ended=false;for(let n=0;n<30;n++){const mode=await control.eval("window.playerApp.state().then(s=>s.mode)");if(mode!=='video'){ended=true;break;}await pause(200);}
    if(!ended){console.log('End diagnostics:',await control.eval("window.playerApp.state().then(s=>({mode:s.mode,paused:s.videoPaused,time:s.time,duration:s.duration,status:s.status}))"));const candidates=(await targets()).filter(t=>t.type==='webview'&&t.url.includes('youtube.com'));for(const target of candidates){const probe=await connect(target);try{console.log('Media at end:',await probe.eval("(()=>{const v=document.querySelector('video');return v&&{time:v.currentTime,duration:v.duration,paused:v.paused,ended:v.ended,endSequence:globalThis.__screenToOmtEnds,readyState:v.readyState}})()"));}finally{probe.close();}}}
    assert(ended,'Natural media end must leave foreground video');await pause(1500);assert(!(await snapshot()).paused,'Natural end must resume music');console.log('PASS: natural video end restores background music');
    page.close();page=null;
    const oldIds=new Set((await targets()).filter(t=>t.type==='webview'&&t.url.includes('youtube.com')).map(t=>t.id));
    await act('music','https://www.youtube.com/watch?v=M7lc1UVf-VE');
    let switched=false;
    for(let tries=0;tries<60;tries++){
      const current=(await targets()).filter(t=>t.type==='webview'&&t.url.includes('youtube.com'));
      assert(current.length<=1,'Sequential mode must keep at most one music webview');
      const next=current.find(t=>!oldIds.has(t.id));
      if(next&&!page)page=await connect(next);
      if(page){try{const s=await snapshot();if(s&&!s.paused&&!s.muted&&s.time>0.2){switched=true;break;}}catch{}}
      await pause(300);
    }
    assert(switched,'Second song must play after old webview closes');console.log('PASS: sequential song switch without overlapping webviews');
  } finally {await act('stop-all').catch(()=>{});page?.close();control.close();}
}
main().catch(error=>{console.error(error.message);process.exitCode=1;});
