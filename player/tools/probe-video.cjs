'use strict';
const assert = require('node:assert/strict');
const {spawn}=require('node:child_process');
const { connect, targets, pause } = require('./repro-live.cjs');
const id=process.argv[3],qaPort=Number(process.argv[4]);assert(/^[A-Za-z0-9_-]{11}$/.test(id||''));
(async()=>{
  const control=await connect((await targets()).find(t=>t.url.endsWith('/control.html')));
  const preview=await connect((await targets()).find(t=>t.url.endsWith('/preview.html')));
  let video,receiver,received;
  const act=async(name,value)=>{const r=await control.eval(`window.playerApp.action(${JSON.stringify(name)},${JSON.stringify(value)})`);assert(r.ok,r.error);};
  const snap=()=>video.eval("(()=>{const v=document.querySelector('video'),r=document.getElementById('movie_player')?.getBoundingClientRect();return v&&{time:v.currentTime,paused:v.paused,volume:v.volume,logicalVolume:document.getElementById('movie_player')?.getVolume?.(),muted:v.muted,audioDecoded:v.webkitAudioDecodedByteCount||0,videoFrames:v.getVideoPlaybackQuality().totalVideoFrames,viewport:[innerWidth,innerHeight],player:r&&[r.x,r.y,r.width,r.height]}})()");
  try{
    await act('stop-all');await act('video-volume',100);await act('video-engine','web');await act('format',{name:'OMT isolated QA',quality:'540p',fps:30});await act('start-omt');await act('video','https://www.youtube.com/watch?v='+id);
    for(let tries=0;tries<80;tries++){
      if(!video){const t=(await targets()).find(t=>t.type==='webview'&&t.url.includes('youtube.com/watch'));if(t)video=await connect(t);}
      if(video){try{const s=await snap();if(s&&!s.paused&&!s.muted&&s.time>0.6)break;}catch{}}
      await pause(250);
    }
    assert(video,'Video page must exist');const first=await snap();await pause(1300);const second=await snap();console.log('Video playback:',first,second);
    assert(second.time>first.time+0.5&&!second.paused&&!second.muted&&second.videoFrames>0,'Actual video and audio must advance');
    assert(Math.abs(second.logicalVolume-100)<1&&second.volume>0,'Application video volume must reach player; YouTube may normalize actual track gain');
    await pause(700);
    const pixels=await preview.eval("(()=>{const img=document.getElementById('preview'),c=document.createElement('canvas');c.width=img.naturalWidth;c.height=img.naturalHeight;const ctx=c.getContext('2d');ctx.drawImage(img,0,0);const a=ctx.getImageData(0,0,c.width,c.height).data,half=c.width/2;let different=0,lit=0;for(let y=0;y<c.height;y++)for(let x=0;x<half;x++){const l=(y*c.width+x)*4,r=l+half*4;if(a[l]!==a[r]||a[l+1]!==a[r+1]||a[l+2]!==a[r+2])different++;if(a[l]+a[l+1]+a[l+2]>40)lit++;}return{width:c.width,height:c.height,different,lit}})()");
    console.log('Left/right pixels:',pixels);assert(pixels.width===1920&&pixels.height===540&&pixels.different===0&&pixels.lit>1000,'All left/right pixels must match and show content');
    if(process.env.OMT_QA_RECEIVER){receiver=spawn(process.env.OMT_QA_RECEIVER,[],{windowsHide:true,stdio:['ignore','pipe','pipe']});let output='';receiver.stdout.on('data',b=>output+=b);receiver.stderr.on('data',b=>output+=b);received=new Promise((resolve,reject)=>{receiver.once('error',reject);receiver.once('exit',code=>code===0?resolve(output):reject(Error(output||'OMT receive failed')));});received.catch(()=>{});}
    if(qaPort){const qa=await(await fetch('http://127.0.0.1:'+qaPort+'/status')).json();console.log('Audio sources:',qa.guests);assert(qa.guests.filter(g=>g.audible).length===1,'Only one audio source');}
    await act('pause-video');await pause(800);assert((await snap()).paused,'Pause must reach single video');
    await act('seek',20);await pause(700);assert(Math.abs((await snap()).time-20)<1,'Seek must reach source');
    await act('pause-video');await pause(1000);assert(!(await snap()).paused,'Resume must reach source');
    console.log('PASS: real OMT sender, single video, exact mirrored pixels, one audio source, pause, seek, resume');
    if(received)console.log(await received);
  }finally{
    await act('stop-all').catch(()=>{});await act('stop-omt').catch(()=>{});if(receiver&&receiver.exitCode===null)receiver.kill();
    video?.close();preview.close();control.close();
  }
})().catch(error=>{console.error(error.message);process.exitCode=1;});
