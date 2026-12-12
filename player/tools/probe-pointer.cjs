'use strict';
const assert = require('node:assert/strict');
const { connect, targets, pause } = require('./repro-live.cjs');
(async () => {
  const list = await targets();
  const control = await connect(list.find(item => item.url.endsWith('/control.html')));
  const preview = await connect(list.find(item => item.url.endsWith('/preview.html')));
  let fixture;
  try {
    if(process.argv.includes('--omt')) {
      console.log('OMT start:',await control.eval("(async()=>{await window.playerApp.action('format',{name:'OMT isolated QA',quality:'540p',fps:30});return window.playerApp.action('start-omt')})()"));
    }
    await control.eval("window.playerApp.action('stop-music')");
    const zoom=Number((process.argv.find(a=>a.startsWith('--zoom='))||'--zoom=100').split('=')[1]);
    await control.eval(`window.playerApp.action('web-zoom',${zoom})`);
    const previous = new Set((await targets()).filter(item=>item.url.endsWith('/input-check.html')).map(item=>item.id));
    await control.eval(`window.playerApp.action('${process.argv.includes('--iframe')?'input-frame-check':'input-check'}')`);
    for(let tries=0;tries<30;tries++){const match=(await targets()).find(item=>item.url.endsWith('/input-check.html')&&!previous.has(item.id));if(match){fixture=await connect(match);break;}await pause(200);}
    assert(fixture,'fixture created');
    for(let tries=0;tries<30;tries++){if(await fixture.eval("!!document.getElementById('count')"))break;await pause(100);}
    await fixture.eval("(()=>{const b=document.createElement('button');b.id='edge';b.style.cssText='position:absolute;left:80%;top:85%;width:16px;height:16px;padding:0;margin:0;background:lime';b.onclick=()=>document.getElementById('count').click();document.body.append(b)})()");
    await pause(1200);
    const point = await fixture.eval("(()=>{const r=document.getElementById('edge').getBoundingClientRect();return {x:(r.x+r.width/2)/innerWidth,y:(r.y+r.height/2)/innerHeight}})()");
    const actual = await preview.eval(`(()=>{const img=document.getElementById('preview'),r=img.getBoundingClientRect(),ratio=img.naturalWidth/img.naturalHeight,w=Math.min(r.width,r.height*ratio),h=w/ratio;return {x:r.x+(r.width-w)/2+w*${point.x},y:r.y+(r.height-h)/2+h*${point.y},naturalWidth:img.naturalWidth,naturalHeight:img.naturalHeight}})()`);
    console.log('Preview raster:', actual.naturalWidth, actual.naturalHeight);
    await preview.send('Input.dispatchMouseEvent',{type:'mouseMoved',x:actual.x,y:actual.y,button:'none',buttons:0});
    await preview.send('Input.dispatchMouseEvent',{type:'mousePressed',x:actual.x,y:actual.y,button:'left',buttons:1,clickCount:1});
    await preview.send('Input.dispatchMouseEvent',{type:'mouseReleased',x:actual.x,y:actual.y,button:'left',buttons:0,clickCount:1});
    await pause(600);
    const result=await fixture.eval("document.getElementById('count').textContent");
    console.log('Full preview pointer pipeline:',result);
    console.log('Feedback:',await preview.eval("document.getElementById('feedback').textContent"));
    if(process.argv.includes('--router-check')){
      const guest=await connect((await targets()).find(t=>t.type==='webview'&&t.url.endsWith('/input-frame-check.html')));
      try{const size=await fixture.eval('({width:innerWidth,height:innerHeight})');
        for(const scale of [1,zoom/100]){
          await guest.send('Input.dispatchMouseEvent',{type:'mousePressed',x:point.x*size.width*scale,y:point.y*size.height*scale,button:'left',buttons:1,clickCount:1});
          await guest.send('Input.dispatchMouseEvent',{type:'mouseReleased',x:point.x*size.width*scale,y:point.y*size.height*scale,button:'left',buttons:0,clickCount:1});await pause(200);
          console.log('Direct CDP routing, factor',scale,await fixture.eval("document.getElementById('count').textContent"));
        }
      }finally{guest.close();}
    }
    assert(result.endsWith('1'),'Preview pointer must increment fixture');
    if(process.argv.includes('--typing')){
      const pos=await fixture.eval("(()=>{const r=document.querySelector('input').getBoundingClientRect();return{x:(r.x+r.width/2)/innerWidth,y:(r.y+r.height/2)/innerHeight}})()");
      const screen=await preview.eval(`(()=>{const img=document.getElementById('preview'),r=img.getBoundingClientRect(),ratio=img.naturalWidth/img.naturalHeight,w=Math.min(r.width,r.height*ratio),h=w/ratio;return{x:r.x+(r.width-w)/2+w*${pos.x},y:r.y+(r.height-h)/2+h*${pos.y}}})()`);
      await preview.send('Input.dispatchMouseEvent',{type:'mousePressed',x:screen.x,y:screen.y,button:'left',buttons:1,clickCount:1});await preview.send('Input.dispatchMouseEvent',{type:'mouseReleased',x:screen.x,y:screen.y,button:'left',buttons:0,clickCount:1});await pause(100);
      await preview.send('Input.dispatchKeyEvent',{type:'keyDown',key:'x',text:'x',windowsVirtualKeyCode:88});await preview.send('Input.dispatchKeyEvent',{type:'keyUp',key:'x',windowsVirtualKeyCode:88});
      await preview.eval("window.playerApp.previewInput({token,type:'text',text:'測試'})");await pause(300);
      const text=await fixture.eval("document.querySelector('input').value");assert.equal(text,'x測試','Keyboard and committed text must reach focused frame');console.log('PASS: cross-frame keyboard and text input');
    }
  } finally { await control.eval("window.playerApp.action('stop-all')").catch(()=>{}); await control.eval("window.playerApp.action('stop-omt')").catch(()=>{}); fixture?.close(); preview.close(); control.close(); }
})().catch(error=>{console.error(error.message);process.exitCode=1;});
