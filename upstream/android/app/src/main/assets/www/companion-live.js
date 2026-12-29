import {sky} from './companion-art.js';

function soundPanel({slot,preview,send,mediaAction,canSee,notify,open,sheet}){
  let enabled=false,online=false,manual=false,requesting=false,media=null,level=null,volumeAllowed=false,soundKey='';
  let current=false,allowed=false,lease=false,muted=false,reason='',skipUntil=0,until=0;
  let lastPaint=0,raf=0,watch=0,renew=0,lastFrame=0,seq=0,previousPlay=null;
  const count=36,goal=new Float32Array(count),height=new Float32Array(count);
  const find=s=>slot.querySelector(s),write=(s,value)=>{const n=find(s);if(n&&n.textContent!==value)n.textContent=value;};
  const live=()=>current&&!preview&&online&&enabled&&allowed&&canSee()&&sheet.hidden&&!document.hidden;
  function render(){
    if(!current)return;
    write('.ab-now',!online?'电脑已断开':media?.title||'电脑系统声音');
    write('.ab-band-info',preview?'频谱仅在手机上运行':!online?'等待连接':!enabled?'在电脑开启频谱权限':
      !allowed?media?.playing===false?'已暂停 · 采集已停止':manual?'点击继续':'轻点此处开始分析':
      reason==='paused'?'播放器已暂停':reason==='disabled'?'电脑端未允许采集':reason==='unavailable'?'输出设备暂不可用':
      reason==='denied'?'请检查设备授权':reason==='error'?'等待电脑响应':!lease?'正在连接…':muted?'暂时没有声音':media?.artist||'系统输出 · 实时频谱');
    const pause=media?.playing===true;
    const caps={playpause:'canPlayPause',prev:'canPrev',next:'canNext'};
    for(const b of slot.querySelectorAll('[data-sound]')){
      b.disabled=preview||!online||!media||media.readOnly===true||media[caps[b.dataset.sound]]===false||requesting;
      if(b.dataset.sound!=='playpause')b.title=b.disabled?'当前播放源不支持此操作':'';
      if(b.dataset.sound==='playpause'&&b.dataset.play!==String(pause)){
        b.dataset.play=String(pause);b.setAttribute('aria-label',pause?'暂停':'播放');
        b.innerHTML=`<svg viewBox="0 0 24 24" fill="currentColor"><path d="${pause?'M5 4h5v16H5zm9 0h5v16h-5z':'M6 3L21 12 6 21Z'}"/></svg>`;
      }
    }
  }
  function prepare(){
    slot.innerHTML=`<div class="ab-trackline" role="group" aria-label="音乐中心 · 频谱模式"><button type="button" class="ab-mode" data-ab="music-mode" aria-label="切换到简洁模式"><svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M3 7h4m4 0h10M3 17h10m4 0h4"/><circle cx="9" cy="7" r="2.4"/><circle cx="15" cy="17" r="2.4"/></svg><span>简洁</span></button><button data-ab="sound-info" class="ab-trackname" aria-label="频谱状态和音量">
      <span><b class="ab-now"></b><small class="ab-band-info"></small></span></button>
      <button data-ab="song" data-sound="prev" aria-label="上一首"><svg viewBox="0 0 24 24" fill="currentColor"><path d="M18 4v16L6 12zM3 4h3v16H3z"/></svg></button>
      <button data-ab="song" data-sound="playpause" class="ab-disc"></button>
      <button data-ab="song" data-sound="next" aria-label="下一首"><svg viewBox="0 0 24 24" fill="currentColor"><path d="M6 4v16l12-8zM18 4h3v16h-3z"/></svg></button></div>
      <button data-ab="sound-info" class="ab-wave" aria-label="电脑播放频谱和采集状态"><canvas width="720" height="78"></canvas></button>`;
    for(const button of slot.querySelectorAll('[data-sound]')){
      button.addEventListener('pointerdown',()=>{button.pressedSource={controlId:media?.controlId,playing:media?.playing};});
      button.addEventListener('pointercancel',()=>{button.pressedSource=null;});
    }
    paint();
  }
  function paint(){
    const canvas=find('canvas');if(!canvas)return;
    const ctx=canvas.getContext('2d');if(!ctx)return;
    ctx.clearRect(0,0,720,78);
    for(let i=0;i<count;i++){
      const px=Math.max(5,Math.round(height[i]*.75));
      ctx.strokeStyle=i<13?'#d6fc91':i<27?'#88ead6':'#ffca8b';
      ctx.globalAlpha=px<6 ? .43 : 1;
      ctx.beginPath();ctx.lineWidth=13;ctx.lineCap='round';
      const x=i*20+10;ctx.moveTo(x,71);ctx.lineTo(x,Math.min(70,Math.max(7,78-px)));ctx.stroke();
    }
    ctx.globalAlpha=1;
  }
  // Interpolate only on the phone. Stop requesting frames when the bars settle.
  function step(t){
    raf=0;
    if(!live()||!lease)return;
    const dt=t-lastPaint;if(dt<32){raf=requestAnimationFrame(step);return;}
    lastPaint=t;
    let moving=false;
    for(let i=0;i<count;i++){
      const d=goal[i]-height[i];
      if(Math.abs(d)<.45)height[i]=goal[i];
      else{height[i]+=d*(d>0 ? .68 : .35);moving=true;}
    }
    paint();if(moving)raf=requestAnimationFrame(step);
  }
  function frame(ev){
    if(!live()||!lease)return;
    const raw=ev.detail?.b;if(!Array.isArray(raw)||raw.length!==48)return;
    let silent=true;lastFrame=performance.now();
    for(let i=0;i<count;i++){
      let v=0;for(let j=Math.floor(i*48/count);j<Math.floor((i+1)*48/count);j++)
        v=Math.max(v,Math.min(100,Number(raw[j])||0));
      goal[i]=v;if(v>0)silent=false;
    }
    if(!silent)until=lastFrame+1000;
    const quiet=silent&&lastFrame>until;
    if(muted!==quiet){muted=quiet;render();}
    if(!raf&&(!quiet||height.some(x=>x>0)))raf=requestAnimationFrame(step);
  }
  function reset(){
    cancelAnimationFrame(raf);raf=0;goal.fill(0);height.fill(0);if(current)paint();
  }
  function release(){
    clearInterval(watch);watch=0;clearTimeout(renew);renew=0;
    if(!lease&&!issued)return;
    const hadRequest=issued;lease=issued=false;seq++;reset();reason='';
    if(hadRequest&&send)void send(false).catch(()=>{});
  }
  let issued=false;
  async function request(){
    clearTimeout(renew);renew=0;
    if(!live()||!send||Date.now()<skipUntil){release();return;}
    const version=++seq;issued=true;
    try{
      const result=await send(true);
      if(version!==seq)return;
      if(!live()){release();return;}
      lease=!!result?.active;reason=result?.reason||'error';
    }catch(e){
      if(version!==seq)return;
      lease=false;reason=e.status===403?'denied':'error';
    }
    if(!lease)reset();render();
    if(live())renew=setTimeout(request,lease?1950:reason==='unavailable'?12000:5000);
  }
  function check(){
    if(!live()||Date.now()<skipUntil){release();return;}
    if(!watch){
      window.addEventListener('phonebox-spectrum',frame);
      watch=setInterval(check,350);lastFrame=performance.now();muted=false;
      void request();
    }else if(lease&&performance.now()-lastFrame>1550&&!muted){muted=true;reset();render();}
  }
  function hiding(){if(!live())release();}
  const statusKey=()=>[online,enabled,media?.playing,allowed,volumeAllowed,Number.isFinite(level)].join('|');
  function details(){
    soundKey=statusKey();
    const volume=Number.isFinite(level)?`<label>电脑主音量 <input type="range" min="0" max="100" step="1" value="${Math.round(level)}" aria-label="电脑主音量"><output>${Math.round(level)}%</output></label>`:'';
    open('sound','音乐中心 · 频谱模式',`<p>${!enabled?'请在电脑的「陪伴与互动 → 音乐中心」中允许分析电脑播放声音。':media?.playing===false?'播放器已暂停。请恢复播放后再看频谱。':'仅分析电脑默认输出，手机接收频段强度。暂停播放、切回简洁或离开卡片时停止分析。'}</p>${volume}
      <div class="ab-line"><button class="ab-primary" data-ab="listen" ${preview||!enabled||!online||media?.playing===false?'disabled':''}>${allowed?'停止分析':'开始分析'}</button><button data-ab="use-player">切回简洁</button></div>`);
    const range=sheet.querySelector('input');
    if(range){
      range.disabled=!online||!volumeAllowed||preview;
      for(const event of ['touchstart','touchmove','pointerdown'])range.addEventListener(event,e=>e.stopPropagation(),{passive:true});
      range.oninput=()=>{sheet.querySelector('output').textContent=range.value+'%';};
      range.onchange=async()=>{
        if(preview||!online||!volumeAllowed||!mediaAction)return;
        range.disabled=true;
        try{
          const ack=await mediaAction('volume',Number(range.value));
          if(Number.isFinite(ack?.volume))level=ack.volume;
        }catch(e){notify(e.message);}
        finally{
          if(range.isConnected){
            range.disabled=!online||!volumeAllowed;
            if(Number.isFinite(level))range.value=String(Math.round(level));
            range.oninput();
          }
        }
      };
    }
    release();
  }
  const liveUI=()=>current&&canSee()&&sheet.hidden;
  async function command(op,b,close){
    if(op==='sound-info'){details();return;}
    if(preview){notify('预览不采集或控制电脑声音');return;}
    if(op==='listen'){
      if(!enabled||!online||media?.playing===false)return;
      manual=!allowed;blocked=allowed;close();updateStatus();return;
    }
    if(op!=='song'||!online||requesting||!mediaAction||!liveUI()||!media||b.disabled)return;
    const code=b.dataset.sound;if(!['playpause','prev','next'].includes(code))return;
    const expected=b.pressedSource||{controlId:media.controlId,playing:media.playing};
    b.pressedSource=null;
    if(expected.controlId!==media.controlId||(code==='playpause'&&expected.playing!==media.playing))
      return notify('播放源或状态已变化，请重新点按');
    requesting=true;render();
    if(code==='playpause'&&media?.playing===true){skipUntil=Date.now()+1900;release();}
    try{await mediaAction(code,expected);}catch(e){skipUntil=0;notify(e.message);}
    finally{requesting=false;render();}
  }
  let blocked=false;
  function updateStatus(){
    allowed=enabled&&!blocked&&media?.playing!==false&&(media?.playing===true||manual);
    check();render();
  }
  function update(k,prefs,view){
    if(k!=='spectrum'){
      if(current){release();current=false;window.removeEventListener('phonebox-spectrum',frame);document.removeEventListener('visibilitychange',hiding);manual=false;blocked=false;previousPlay=null;}
      return;
    }
    if(!current){current=true;prepare();document.addEventListener('visibilitychange',hiding);}
    enabled=prefs.spectrumEnabled===true;online=view.online===true;
    media=online?view.state?.media:null;
    level=online?view.state?.audio?.volume:null;
    volumeAllowed=view.state?.audio?.canControl!==false&&Number.isFinite(level);
    if(!enabled||!online||media?.playing===false)manual=false;
    if(previousPlay===false&&media?.playing===true)skipUntil=0;
    previousPlay=media?.playing;
    updateStatus();
    if(sheet.dataset.kind==='sound'){
      if(soundKey!==statusKey()){details();return;}
      const input=sheet.querySelector('input');
      if(input&&!input.matches(':active')&&!input.disabled&&Number.isFinite(level)){
        input.value=String(Math.round(level));input.oninput();
      }
    }
  }
  return {update,command,hiding,stop:release,destroy(){update('');}};
}

function passPanel({slot,preview,fetchOrbit,canSee,speak,open,sheet,notify}){
  const limit=7*86400000,storeName='anby.iss.tle.v1',HOUR=3600000;
  const two=n=>String(n).padStart(2,'0');
  const clock=(ms,seconds=false)=>{const d=new Date(ms);return `${two(d.getHours())}:${two(d.getMinutes())}`+(seconds?':'+two(d.getSeconds()):'');};
  const date=ms=>{const d=new Date(ms);return `${d.getMonth()+1}/${d.getDate()}`;};
  const when=(time,ref)=>{
    const d=new Date(ref);if(date(time)===date(d))return '今天';
    d.setDate(d.getDate()+1);return date(time)===date(d)?'明天':date(time);
  };
  const dir=a=>['北','东北','东','东南','南','西南','西','西北'][Math.round(a/45)%8];
  const esc=s=>String(s??'').replace(/[&<>]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;'}[c]));
  let city='',lat=0,lon=0,here=false,web=false,now=0,data=null,cache=null,stored=false,computing=false;
  let forecast=null,forecastAt=0,location='',last='',retryAt=0,busy=false,failure='',alive=true,alerted=0,failedKey='';
  function valid(x){
    return x&&Number.isFinite(x.epoch)&&x.epoch<=now+6*HOUR&&Number.isFinite(x.fetchedAt)
      && x.fetchedAt<=now+60000&&/^1 25544U .{60}$/.test(x.line1)&&/^2 25544 .{61}$/.test(x.line2);
  }
  const late=()=>!!data&&now>=data.epoch+limit;
  const reading=()=>forecast&&forecast.expires>now&&forecast.until>now&&forecast.epoch>0;
  const passes=visible=>reading()?forecast.passes.filter(p=>visible?p.visible&&p.visibleEnd>now:p.end>now):[];
  function present(pass,visible){
    if(!pass)return null;
    const p=pass;
    const [a,b,x,y,el]=visible?[p.visibleStart,p.visibleEnd,p.visibleAzStart,p.visibleAzEnd,p.visibleMaxEl]:
      [p.start,p.end,p.azStart,p.azEnd,p.maxEl];
    return {a,b,x,y,el:Math.round(el),span:Math.max(1,Math.round((b-a)/1000))};
  }
  function description(){
    if(!city)return ['空间站过境','请先选城市','在控制中心设置观测地'];
    if(preview)return ['国际空间站 · '+city,'手机端预报','打开手机卡片计算过境'];
    if(late())return ['国际空间站 · '+city,'轨道已过期','预报与提醒已暂停'];
    if(!reading())return ['国际空间站 · '+city,computing?'计算中…':busy?'同步轨道…':failure||(!web?'等待连接':'等待更新'), 
      !web?'首次使用请连接电脑':'点按查看轨道状态'];
    const p=present(passes(true)[0],true);
    if(!p)return [city+' · 国际空间站','暂无目视窗口','点按查看普通过境'];
    if(p.a-now<=600000&&p.a>now&&Math.abs(alerted-p.a)>30000&&canSee()&&sheet.hidden){
      alerted=p.a;
      speak('空间站可能从'+dir(p.x)+'方出现。');
    }
    const label=now>=p.a?'可能目视中':when(p.a,now)+' · 可能目视';
    return [city+' · '+label,clock(p.a),`${dir(p.x)} → ${dir(p.y)}  ·  最高 ${p.el}°  ·  ${p.span} 秒`];
  }
  function paint(){
    if(!here||!alive)return;
    const text=description(),key=text.join('|')+web+busy;
    if(key===last)return;last=key;
    const suffix=!preview&&!web?'离线缓存':'ISS';
    slot.innerHTML=`<button class="ab-orbitcard" data-ab="passes" aria-label="国际空间站过境详情">${sky()}
      <span class="ab-skytop">${esc(text[0])}</span><strong class="${/^\d\d:/.test(text[1])?'':'ab-word'}">${esc(text[1])}</strong>
      <span class="ab-skydir">${esc(text[2])}</span><small>${suffix}  ›</small></button>`;
  }
  let detailKey='';
  const detailState=()=>[location,late(),web,passes(false).length,passes(true).length,data?.fetchedAt,forecast?.until].join('/');
  function detail(all=false){
    detailKey=detailState();
    const lines=passes(!all).map(event=>{
      const p=present(event,!all);
      return `<div class="ab-window"><b>${date(p.a)} ${clock(p.a,true)} – ${date(p.a)!==date(p.b)?'次日 ':''}${clock(p.b,true)}</b>
      <small>${dir(p.x)} ${Math.round(p.x)}° → ${dir(p.y)} ${Math.round(p.y)}°　最高 ${p.el}° · ${p.span} 秒</small></div>`;
    }).join('');
    const head=city?`${esc(city)} · ${all?'普通过境':'可能目视'}`:'国际空间站';
    const footer=data?`轨道 ${date(data.epoch)} ${clock(data.epoch)} · ${date(data.epoch+limit)} ${clock(data.epoch+limit)} 到期`:'轨道来源 · CelesTrak 25544';
    const explain=all?'仰角达到 10° 的过境，包含白天和无法目视的时段。':'仰角 ≥ 10°、当地太阳低于 −6° 且空间站有阳照。云层、雾和遮挡仍可能影响观测。';
    const until=reading()?`${passes(!all).length} 次 · 至 ${date(forecast.until)} ${clock(forecast.until)} · 手机当地时间`:'';
    open(all?'all-iss':'visible-iss',head,`<div class="ab-passbody">
      <small>${until}</small>${lines||`<p>${!city?'请在电脑「陪伴与互动」设置观测城市。':preview?'预测在手机进行，电脑预览不请求轨道。':late()?'轨道已过期，请重新连接电脑更新。':reading()?(all?'预报期内没有达到 10° 的过境。':'预报期内暂无符合条件的目视时段。'):failure||(!web?'等待电脑同步轨道':busy?'正在更新轨道…':'正在计算…')}</p>`}
      <p>${explain}</p></div>
      <small>${footer}</small><div class="ab-line"><button data-ab="${all?'passes':'all-iss'}">${all?'可能目视':'普通过境'}</button>
      <button class="ab-primary" data-ab="sync-iss" ${preview||!city||!web?'disabled':''}>更新轨道</button></div>`);
  }
  function repaint(){
    paint();
    if(alive&&here&&['all-iss','visible-iss'].includes(sheet.dataset.kind))detail(sheet.dataset.kind==='all-iss');
  }
  async function compute(){
    if(!alive||!here||preview||computing||!data||late()||!city||!canSee())return;
    if(reading()&&now-forecastAt<3*HOUR&&now>=forecastAt-60000)return;
    const id=location,sample=data,at=now;
    const key=id+sample.epoch;
    if(failedKey===key)return;
    computing=true;paint();
    try{
      const {predict}=await import('./iss.js');
      if(!alive||!here||sample!==data||id!==location)return;
      const result=await predict({line1:sample.line1,line2:sample.line2,lat,lon,now:at});
      if(Math.abs(result.epoch-sample.epoch)>2)throw Error('轨道历元不一致');
      if(alive&&id===location&&sample===data){
        forecast=result;forecastAt=at;failure='';failedKey='';
      }
    }catch(e){
      failure=e.code==='EXPIRED'?'轨道已过期':'暂无法计算';
      failedKey=key;
    }finally{computing=false;repaint();}
  }
  async function sync(force){
    if(preview||!web||busy||!here||!alive||!fetchOrbit||!canSee())return;
    const after=data?Math.min(data.fetchedAt+6*HOUR,Number(data.refreshAfter)||Infinity):0;
    if(!force&&(now<retryAt||now<after))return;
    busy=true;paint();
    try{
      const payload=await fetchOrbit();
      if(!alive)return;
      if(!valid(payload))throw Error('轨道格式不正确');
      if(!data||payload.epoch>=data.epoch){
        if(payload.line1!==data?.line1||payload.line2!==data?.line2)forecast=null;
        data=payload;failedKey='';failure='';
        try{localStorage.setItem(storeName,JSON.stringify(data));}catch{}
      }
      retryAt=Math.max(now+60_000,Math.min(now+6*HOUR,Number(payload.refreshAfter)||0));
      if(force)notify(late()?'当前轨道已过期':now-data.fetchedAt>=6*HOUR?'暂用上次有效轨道':'已同步电脑缓存的轨道');
    }catch{
      failure='轨道更新失败';retryAt=now+15*60_000;
      if(force&&alive)notify(data&&!late()?'更新失败，暂用缓存':'暂未获取到有效轨道');
    }finally{busy=false;repaint();void compute();}
  }
  function update(k,prefs,view){
    here=k==='iss';if(!here){last='';return;}
    now=view.now?.getTime?.()||Date.now();web=view.online===true;
    const name=String(prefs.issCity||'').trim().slice(0,16);
    lat=prefs.issLat;lon=prefs.issLon;
    city=Number.isFinite(lat)&&Number.isFinite(lon)&&Math.abs(lat)<=90&&Math.abs(lon)<=180?name:'';
    const id=JSON.stringify([city,lat,lon]);
    if(id!==location){location=id;forecast=null;last='';alerted=0;failedKey='';}
    if(!preview&&city&&canSee()){
      if(!stored){
        stored=true;
        try{cache=JSON.parse(localStorage.getItem(storeName));if(valid(cache))data=cache;}catch{}
      }
      void sync(false);void compute();
    }
    paint();
    if(['all-iss','visible-iss'].includes(sheet.dataset.kind)&&detailKey!==detailState())detail(sheet.dataset.kind==='all-iss');
  }
  return {update,command(op){if(op==='sync-iss')void sync(true);else detail(op==='all-iss');},destroy(){alive=false;}};
}
export function mountLive(io){
  const sound=soundPanel(io),pass=passPanel(io);
  return {
    update(k,prefs,view){sound.update(k,prefs,view);pass.update(k,prefs,view);},
    hiding:sound.hiding,stop:sound.stop,
    action(op,b,close){
      if(['listen','sound-info','song'].includes(op)){void sound.command(op,b,close);return true;}
      if(['passes','sync-iss','all-iss'].includes(op)){pass.command(op);return true;}
      return false;
    },
    destroy(){sound.destroy();pass.destroy();}
  };
}
