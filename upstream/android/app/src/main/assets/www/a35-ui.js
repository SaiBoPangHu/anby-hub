// OPPO A96 / view. Plain DOM, shared by PhoneBox and the disconnected design preview.
export function mountDesk(box, page, io) {
  // Only static markup goes through innerHTML. State from a PC or a phone is text, never executable markup.
  const icons = {
    cpu: '<rect x="5" y="5" width="14" height="14" rx="3"/><rect x="9" y="9" width="6" height="6" rx="1"/><path d="M9 2v3m6-3v3M9 19v3m6-3v3M2 9h3m-3 6h3m14-6h3m-3 6h3"/>',
    temp: '<path d="M9 13.4V5a3 3 0 0 1 6 0v8.4a5 5 0 1 1-6 0ZM12 8v9M18 5h2m-2 4h1"/><circle cx="12" cy="17" r="1.3" fill="currentColor"/>',
    gpu: '<rect x="2" y="5" width="20" height="13" rx="2"/><circle cx="8.5" cy="11.5" r="3.5"/><path d="M16 10h2m-2 3h2M6 18v2h9v-2"/>',
    ram: '<rect x="2" y="6" width="20" height="12" rx="2"/><path d="M6 10v3m4-3v3m4-3v3m4-3v3M6 18v2m4-2v2m4-2v2m4-2v2"/>',
    settings: '<path d="M9 3.6 9.9 2h4.2l.9 1.6.5 1.4 2 .9 2-.2 2.2 3.8-1.4 1.6v2l1.4 1.5-2.2 3.8-2.2-.3-1.9 1-.8 2.5H9.4l-.8-2.5-1.9-1-2.2.3-2.2-3.8 1.4-1.5v-2L2.3 9.5l2.2-3.8 2 .2 2-.9Z"/><circle cx="12" cy="12" r="3.5"/>',
    home: '<path d="M2 11 12 2l10 9M4 10v11h5v-7h6v7h5V10"/>',
    game: '<path d="M5 5h14q2 1 3 6l1 6q0 5-4 3l-4-4H9l-4 4q-4 2-4-3l1-6q1-5 3-6ZM5 11h5M7.5 8.5v5m8-2h.2m2.4-2h.2"/>',
    control: '<rect x="2" y="2" width="8" height="8" rx="2"/><rect x="14" y="2" width="8" height="8" rx="2"/><rect x="2" y="14" width="8" height="8" rx="2"/><rect x="14" y="14" width="8" height="8" rx="2"/>',
    prev: '<path fill="currentColor" stroke="none" d="M19 4v16L7 12z"/><path d="M5 5v14" stroke-width="3"/>',
    next: '<path fill="currentColor" stroke="none" d="M5 4v16l12-8z"/><path d="M19 5v14" stroke-width="3"/>',
    pause: '<path d="M8 5v14m8-14v14" stroke-width="5"/>',
    play: '<path stroke="none" fill="currentColor" d="M6 3v18l15-9z"/>',
    speaker: '<path d="M2 9v6h4l5 5V4L6 9zM15 8q4 4 0 8m3-11q7 7 0 14"/>',
    mute: '<path d="M2 9v6h4l5 5V4L6 9zM16 9l6 6m-6 0 6-6"/>',
    equal: '<path d="M2 9v6m5-11v16m5-13v10m5-15v20m5-15v10" stroke-width="2.4"/>',
    sun: '<circle cx="12" cy="12" r="5"/><path d="M12 1v2m0 18v2M1 12h2m18 0h2M4 4l1.5 1.5m13 13L20 20M4 20l1.5-1.5m13-13L20 4"/>',
    clock: '<circle cx="12" cy="12" r="9.6"/><path d="M12 6v6l4 2.4"/><circle cx="12" cy="12" r=".7" fill="currentColor"/>',
    moon: '<path d="M20.6 14.3A9.2 9.2 0 0 1 9.7 3.4a9 9 0 1 0 10.9 10.9Z"/><path d="M17 2.5v6m-3-3h6M21 9v2m-1-1h2"/>',
    cloud: '<path d="M6 19h12a5 5 0 1 0 0-10 7 7 0 0 0-13 2 4 4 0 0 0 1 8Z"/>',
    partly: '<circle cx="8" cy="8" r="4"/><path d="M8 1v1M2 8H1m2-5 1 1m9-1-1 1M7 20h12a4 4 0 0 0 0-8 6 6 0 0 0-11 1 3.5 3.5 0 0 0-1 7Z"/>',
    partlyNight: '<path d="M9 2a6 6 0 0 0 6 7M9 2a7 7 0 0 0-5 12M7 20h12a4 4 0 0 0 0-8 6 6 0 0 0-11 1 3.5 3.5 0 0 0-1 7Z"/>',
    rain: '<path d="M5 15a4 4 0 0 1 0-8 6.5 6.5 0 0 1 13 0 4 4 0 1 1 1 8M9 13l-3 7m8-6-3 7m8-4-2 5"/>',
    snow: '<path d="M12 2v20M8 4l4 4 4-4M8 20l4-4 4 4M3 7l18 10M3 17 21 7M3 12l4-3-1-5M3 12l4 3-1 5m15-8-4 3 1 5m3-8-4-3 1-5"/>',
    fog: '<path d="M5 9a7 7 0 0 1 14 0M2 12h20M5 16h14M3 20h18"/>',
    storm: '<path d="M6 16a4 4 0 0 1-1-8 7 7 0 0 1 13 0 4 4 0 0 1 0 8M13 10l-5 7h5l-2 6 6-9h-5Z"/>',
    mic: '<rect x="8.5" y="1" width="7" height="13" rx="3.5"/><path d="M5 10a7 7 0 0 0 14 0M12 17v5m-4 0h8"/>',
    snip: '<path d="M2 8V2h6m8 0h6v6M2 16v6h6m8 0h6v-6"/><circle cx="12" cy="12" r="4"/>',
    desktop: '<rect x="2" y="3" width="20" height="13" rx="2"/><path d="M12 16v5m-5 0h10"/>',
    papers: '<path d="M2 5h7l3 3h10v12H2zM2 11h20"/>',
    browser: '<circle cx="12" cy="12" r="10"/><ellipse cx="12" cy="12" rx="4" ry="10"/><path d="M2 12h20"/>',
    codex: '<rect x="1" y="3" width="22" height="18" rx="3"/><path d="m5 8 4 4-4 4m7 0h6"/>',
    camera: '<rect x="1" y="5" width="15" height="14" rx="3"/><path d="m16 10 7-5v14l-7-5"/>',
    music: '<path d="M8 18V5l13-3v14M8 9l13-3"/><ellipse cx="5" cy="18" rx="3" ry="2.5" fill="currentColor"/><ellipse cx="18" cy="16" rx="3" ry="2.5" fill="currentColor"/>',
    arrow: '<path d="m9 6 6 6-6 6"/>'
  };
  const icon = n => `<svg class="a-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[n]}</svg>`;
  const btn = (id, name, html, klass = '') => `<button type="button" data-op="${id}" aria-label="${name}" class="${klass}">${html}</button>`;
  const tab = (id, name) => btn('go-'+id, name, icon(id)+`<span>${name}</span>`, page === id ? 'a-chosen' : '');
  const nav = `<nav class="a-nav">${tab('home','主页')}${tab('game','游戏')}${tab('control','控制')}
    ${btn('overview','页面总览与配对设置',icon('settings')+'<span class="a-power"><i class="a-batt"><i></i></i><span data-val="battery">设置</span></span>','a-settings')}</nav>`;
  const volume = `<div class="a-volume">${btn('mute','电脑静音',icon('speaker'))}
    <b data-val="volumeLabel">电脑音量</b><input type="range" aria-label="电脑音量" min="0" max="100" step="1" value="0" disabled>
    <strong data-val="level">—</strong></div>`;
  const graph = key => `<defs><linearGradient id="a35-shade-${key}" x2="0" y2="1">
    <stop offset="0%" stop-opacity=".27"/><stop offset="100%" stop-opacity=".015"/></linearGradient></defs>
    <path data-area="${key}" fill="url(#a35-shade-${key})"/><path data-path="${key}"/><circle r="2.7"/>`;
  const metric = (name, key, unit) => `<div class="a-kpi a-${key}"><b>${icon(key)}${name}</b><div><strong data-val="${key}">—</strong><small>${unit}</small></div>
    <svg class="a-spark" viewBox="0 0 112 24" preserveAspectRatio="none" aria-hidden="true">${graph(key)}</svg></div>`;
  const home = () => `<div class="a-portrait"><div class="a-halo"></div><i></i><i></i><i></i><i></i><img alt="安比" draggable="false" src="a35.png">
    <button type="button" class="a-badge" data-op="connect" aria-expanded="false" aria-label="USB 连接说明与备用 Wi-Fi"><i></i><b data-val="status">等待 USB</b><span data-val="link">连接说明</span></button></div>
    <div class="a-center">
    <div class="a-top"><time data-val="time"><span data-val="hours">--</span><i>:</i><span data-val="minutes">--</span><small>:<span data-val="seconds">--</span></small></time><div class="a-day"><b><span data-val="city"></span><span data-val="date"></span></b>
      <div class="a-day-tools">${btn('weather','天气详情','<span class="a-sky"></span><span data-val="weather"></span>')}${btn('aod','打开时钟、秒表和倒计时',icon('clock'),'a-clock-entry')}</div></div></div>
    <div class="a-metrics">${metric('CPU 占用','cpu','%')}${metric('GPU 温度','temp','°C')}${metric('内存占用','ram','%')}</div>
    <div class="a-player" role="group" aria-label="音乐中心 · 简洁模式"><div class="a-transport"><button type="button" class="ab-mode" data-ab="music-mode" aria-label="切换到频谱模式">${icon('equal')}<span>频谱</span></button><div class="a-song"><span data-val="source">电脑播放</span><b data-val="track">暂无播放</b></div>
    ${btn('prev','上一曲',icon('prev'))}${btn('playpause','播放或暂停',icon('play'))}${btn('next','下一曲',icon('next'))}</div>${volume}</div></div>
    <div class="a-wire" hidden>
      <header><b>USB 有线优先</b><span data-val="channel">等待连接</span></header>
      <ol><li>在电脑上运行「安比副屏助手」。</li>
        <li>手机开启 USB 调试，接上数据线。解锁手机，核对电脑后允许调试。</li>
        <li>电脑端核对设备后点「信任」，保持手机面板打开。</li></ol>
      <p>拔线后仍需连接时，可在电脑端启用备用 Wi-Fi。</p>
      <footer>${btn('wireless','备用 Wi-Fi 设置','备用 Wi-Fi 设置')}${btn('dismiss','返回面板','返回面板')}</footer>
    </div>`;
  const meter = (label,key) => `<div class="a-meter a-${key}"><header><b>${icon(key)}${label}</b><strong data-val="${key}">—</strong></header><div class="a-fill"><i></i></div>
      <footer><span data-val="${key}-desc"></span><span data-val="${key}-extra"></span></footer></div>`;
  const game = () => `<div class="a-game-main">
     <div class="a-gstate"><i></i><b data-val="rtss">正在连接</b>${btn('measure','开始测量','测量')}${btn('new','重新统计','重置')}</div>
     <div class="a-stats">
       <div><span>实时 FPS</span><strong data-val="fps">—</strong></div>
       <div><span>平均 FPS</span><b data-val="avg">—</b></div>
       <div><span>1% Low</span><b data-val="low">—</b></div>
       <div><span>0.1% Low</span><b data-val="low01">—</b></div>
     </div>
     <div class="a-frame-info"><span>帧时间 <b data-val="frame">—</b> ms</span><span data-val="measureInfo"></span></div>
     <div class="a-chart-label"><span data-val="range">过去 60 秒</span><span data-val="frameSource">PresentMon · FPS</span></div>
     <svg viewBox="0 0 400 125" class="a-chart" role="img" aria-label="实时帧率曲线">
     <g class="a-guides" stroke-width=".8"><path stroke-dasharray="3 4" d="M35 10h358M35 54h358"/><path d="M35 98h358"/></g>
     <g class="a-ticks" font-size="12"><text x="0" y="14" data-val="max"></text><text x="0" y="58" data-val="mid"></text>
     <text x="0" y="102">0</text><text x="34" y="120" data-val="xLeft">较早</text><text x="370" y="120" data-val="xRight">最近</text></g>${graph('fps')}</svg>
     <div class="a-missing" data-val="empty"></div></div>
     <div class="a-meters">${meter('GPU','gpu')}${meter('CPU','cpu')}${meter('内存','ram')}</div>`;
  const control = () => `<div class="a-pc"><h2>电脑操作</h2><div class="a-tiles">${[['mic','麦克风静音'],['snip','截取屏幕'],['desktop','显示桌面'],['papers','文件管理器'],['browser','浏览器'],['codex','Codex']].map(([id,title])=>btn(id,title,icon(id)+`<span>${title}</span>`)).join('')}</div></div>
    <div class="a-apps"><h2>手机应用</h2>${['camera','music'].map((id,i)=>btn(id,i?'打开播放器':'打开 iVCam',`${icon(id)}<div><b>${i?'打开播放器':'打开 iVCam'}</b><span>${i?'手机本地音乐':'手机摄像头'}</span></div>${icon('arrow')}`)).join('')}</div>${volume}`;
  box.innerHTML = `<div class="a35-stage a35-${page}">${({home,game,control})[page]()}${nav}</div>`;
  const stage=box.firstElementChild;
  const $=s=>stage.querySelector(s), values={}, ops={};
  for(const el of stage.querySelectorAll('[data-val]')) values[el.dataset.val]=el;
  // Local card controls (data-ab) have their own handler. Only data-op
  // buttons may dispatch a desktop action or page command.
  for(const el of stage.querySelectorAll('button[data-op]')) ops[el.dataset.op]=el;
  $('.a-chosen').setAttribute('aria-current','page');
  const text=(k,s)=>{const el=values[k]; if(el && el.textContent!==s) el.textContent=s;};
  // Android WebView invalidates attribute selectors and accessibility nodes
  // even when setting an existing attribute to exactly the same value.
  const attr=(el,name,value)=>{if(el.getAttribute(name)!==value)el.setAttribute(name,value);};
  const disable=(el,value)=>{if(el.disabled!==value)el.disabled=value;};
  const fit=()=>{
    const w=box.clientWidth,h=box.clientHeight;
    if(!w||!h)return;
    const tall=w<h*.95;
    stage.classList.toggle('a-tall',tall);
    // box already excludes the system safe area. Keep the full height when a
    // cutout narrows one edge, or when the display is a few pixels wider than 20:9.
    // PHA120: in landscape the OS reserves 118 x 150 physical px (DPR 3).
    // Older WebViews can expose zero CSS insets on *both* rotations. Only when
    // the whole 20:9 view is available, keep an extra 26 units at either side.
    const ratio=w/h;
    const full=io.avoidCutout && ratio>=2.18 && ratio<2.28;
    const width=tall?360:Math.min(828,Math.max(744,360*ratio-(full?52:0)));
    const delta=tall?0:width-800;
    stage.style.width=width+'px';
    stage.style.setProperty('--a-delta',delta+'px');
    const scale=Math.min(w/width,h/(tall?720:360));
    stage.style.transform=`translate(-50%, -50%) scale(${scale})`;
  };
  const watcher=window.ResizeObserver?new ResizeObserver(fit):null;
  watcher?.observe(box);
  window.addEventListener('resize',fit);
  const first=requestAnimationFrame(fit);
  const missing='—', num=Number.isFinite, fmt=(v,u='')=>num(v)?Math.round(v)+u:missing;
  const pct=n=>Math.max(0,Math.min(n,100));
  // Each run of samples has its own fill so a missing value never bridges a gap.
  const graphElements={};
  for(const path of stage.querySelectorAll('[data-path]')) graphElements[path.dataset.path]={path,area:path.previousElementSibling,dot:path.nextElementSibling};
  const drawGraph=(key,pts,left,top,w,h,max,at=null,now=0,showTip=true)=>{
    const graph=graphElements[key],{path,area,dot}=graph;
    // Both the wall tick and a state message can carry the same series.
    // Slide a stationary FPS plot once a second, but show new samples,
    // expired points, breaks and status changes on the very first event.
    const same=(a,b)=>a===b||(a&&b&&a.length===b.length&&a.every((v,i)=>v===b[i]));
    if(graph.max===max&&graph.tip===showTip&&(!at||(now>=graph.time&&now-graph.time<1000))&&
       same(pts,graph.values)&&same(at,graph.at))return;
    graph.max=max;graph.tip=showTip;graph.time=now;graph.values=pts;graph.at=at;
    let line='',shade='',run='',firstX,lastX,lastY;
    const close=()=>{
      if(!run)return;
      line+=firstX===lastX?run+'l0 .01':run;
      if(firstX!==lastX)shade+=run+'L'+lastX+' '+(top+h+1)+'H'+firstX+'Z';
      run='';
    };
    pts.forEach((v,i)=>{
      if(!num(v)||v<0){close();return;}
      if(at&&i&&(at[i]<=at[i-1]||at[i]-at[i-1]>2500))close();
      const u=at?Math.min(1,1-(now-at[i])/60000):pts.length===1?1:i/(pts.length-1);
      lastX=(left+w*u).toFixed(1);
      lastY=(top+h-v*h/max).toFixed(1);
      if(!run)firstX=lastX;
      run+=(run?'L':'M')+lastX+' '+lastY;
    });
    close();
    if(path.getAttribute('d')!==line)path.setAttribute('d',line);
    if(area.getAttribute('d')!==shade)area.setAttribute('d',shade);
    dot.style.display=showTip&&lastX&&num(pts[pts.length-1])&&pts[pts.length-1]>=0?'':'none';
    if(lastX){attr(dot,'cx',lastX);attr(dot,'cy',lastY);}
  };
  const history={cpu:[],temp:[],ram:[]};
  let lastSeq=null, lastRun=null, lastSample=0, lastBattery=0, lastMic=0, mic=null, micBusy=false;
  let dragging=false, sent=false, queued=null, audio=null, alive=true, connected=false, rtssAction='measure', resetDeadline=0;
  let present=false,gameInput=null,frameKey='';
  function leaveGame(){io.frames?.leave();resetDeadline=0;gameInput=null;}
  let weatherInfo=null, media=null, mediaBusy=false, pressed=null;
  const mediaOps={prev:'canPrev',playpause:'canPlayPause',next:'canNext'};
  const snapshot=m=>({controlId:m?.controlId,playing:m?.playing});
  const sourceKey=m=>m?.controlId||[m?.app,m?.playerIndex].join('|');
  function paintPlayer(raw){
    const m=media=raw && (raw.controlId||raw.title||raw.app||raw.artist||raw.players>0)?raw:null;
    const count=m?.players>1?(Number.isInteger(m.playerIndex)&&m.playerIndex>=0&&m.playerIndex<m.players?
      (m.playerIndex+1)+'/'+m.players:m.players+' 个音源'):'';
    const limited=m&&(m.readOnly===true||Object.values(mediaOps).every(key=>m[key]===false));
    const source=['电脑',limited?'只读':'',count,m?.app,m?.artist].filter(Boolean).join(' · ');
    const track=!connected?'等待连接':m?(m.title||'标题未知'):'暂无播放';
    text('source',m?source:'音乐中心');text('track',track);
    attr(values.track,'title',track);attr(values.source,'title',source);
    const playing=m?.playing===true;
    if(ops.playpause.dataset.playing!==String(playing)){
      ops.playpause.innerHTML=icon(playing?'pause':'play');
      ops.playpause.dataset.playing=String(playing);
    }
    for(const [op,key] of Object.entries(mediaOps)){
      const b=ops[op], supported=!!m&&!limited&&m[key]!==false;
      const label=op==='prev'?'上一曲':op==='next'?'下一曲':playing?'暂停':'播放';
      disable(b,!connected||!supported||mediaBusy);
      attr(b,'aria-label',label+(supported?'':'，不可用'));
    }
  }
  // The index is the physical button. Only the target may move, and only
  // among these five known actions. User labels never become HTML or URLs.
  const targets=['snip','desktop','papers','browser','codex'];
  const defaults=['麦克风静音','截取屏幕','显示桌面','文件管理器','浏览器','Codex'];
  const actions=new Map();
  let micLabel='', theme='', art=0, stars=true, lines=true;
  function applyPanel(panel){
    const next=panel?.theme==='mist'||panel?.theme==='amber'?panel.theme:'jade';
    if(theme!==next){
      theme=next;
      box.dataset.anbyTheme=theme;
    }
    if(page==='home'){
      const scale=num(panel?.art)?Math.max(76,Math.min(101,panel.art)):100;
      if(scale!==art){
        art=scale;
        stage.style.setProperty('--a-art',String(art/100));
      }
      if(stars!==(panel?.portrait!==false)){
        stars=!stars;
        stage.classList.toggle('a-no-stars',!stars);
      }
      if(lines!==(panel?.enabled!==false)){
        lines=!lines;
        stage.classList.toggle('a-no-lines',!lines);
      }
    }
    if(page!=='control')return;
    const label=(i,fallback=defaults[i])=>{
      const value=Array.isArray(panel?.shortcuts)?panel.shortcuts[i]:null;
      return typeof value==='string' && value.trim()?Array.from(value.trim()).slice(0,7).join(''):fallback;
    };
    const firstLabel=label(0);
    if(micLabel!==firstLabel){
      micLabel=firstLabel;
      micState(mic);
    }
    targets.forEach((slot,i)=>{
      const choice=Array.isArray(panel?.bindings)?panel.bindings[i]:null;
      const target=targets.find(id=>'a35-'+id===choice)||slot;
      const b=ops[slot], actual=defaults[targets.indexOf(target)+1], title=label(i+1,actual);
      if(actions.get(slot)!==target){
        actions.set(slot,target);
        b.dataset.binding='a35-'+target;
        b.title=actual;
        b.innerHTML=icon(target)+'<span></span>';
      }
      if(b.getAttribute('aria-label')!==title||b.lastElementChild.textContent!==title){
        b.lastElementChild.textContent=title;
        b.setAttribute('aria-label',title);
      }
    });
  }
  function setPanel(panel){io.panel=panel;applyPanel(panel);}
  applyPanel(io.panel);
  const slider=$('input');
  function paintVolume(v){
    text('level',fmt(v,'%'));
    const next=num(v)?pct(Math.round(v)):0;
    if(slider.valueAsNumber!==next)slider.value=next;
    slider.style.setProperty('--progress',slider.value+'%');
  }
  function paintAudio(vol){
    audio=vol;
    const known=num(vol?.volume)&&vol.volume>=0&&vol.volume<=100;
    const valid=known&&vol.canControl!==false&&connected;
    const muted=known&&vol.muted===true;
    if(!valid){queued=null;dragging=false;}
    disable(slider,!valid||io.preview===true);
    disable(ops.mute,!valid||typeof vol.muted!=='boolean'||sent||dragging);
    if(!valid||(!sent&&!dragging&&queued==null))paintVolume(known?vol.volume:null);
    text('volumeLabel',muted?'电脑静音':known&&!valid?'音量只读':'电脑音量');
    if(ops.mute.dataset.muted!==String(muted)){
      ops.mute.innerHTML=icon(muted?'mute':'speaker');
      ops.mute.setAttribute('aria-pressed',String(muted));
      ops.mute.dataset.muted=String(muted);
    }
    attr(ops.mute,'aria-label',!valid?'电脑静音不可用':muted?'取消电脑静音':'电脑静音');
  }
  async function drain(){
    if(sent || !alive || !connected || queued==null)return;
    sent=true;ops.mute.disabled=true;
    try{
      while(alive && connected && queued!=null){
        const v=queued, started=Date.now();queued=null;
        const result=await io.action('volume',v);
        if(!alive||!connected)return;
        if(num(result?.volume)&&queued==null)paintAudio(result);
        // Keep the thumb responsive, but coalesce a fast drag even on loopback.
        const remaining=80-(Date.now()-started);
        if(remaining>0)await new Promise(r=>setTimeout(r,remaining));
      }
    }catch(e){queued=null;dragging=false;if(alive)io.notify(e.message||'音量未更新');}
    finally{sent=false;if(alive)paintAudio(audio);}
  }
  if(slider){
    slider.addEventListener('input',()=>{
      if(!connected||slider.disabled)return;
      queued=pct(slider.valueAsNumber);paintVolume(queued);drain();
    });
    for(const name of ['touchstart','touchmove','pointerdown'])slider.addEventListener(name,e=>{
      e.stopPropagation();
      if(!slider.disabled&&name!=='touchmove'){dragging=true;ops.mute.disabled=true;}
    },{passive:true});
    for(const name of ['touchend','touchcancel','pointerup','pointercancel','lostpointercapture','change','blur']){
      slider.addEventListener(name,()=>{dragging=false;if(alive)paintAudio(audio);},{passive:true});
    }
  }
  function micState(input){
    mic=input;
    const state=input?(input.muted?'取消麦克风静音':'麦克风静音'):'麦克风不可用';
    const custom=micLabel!==defaults[0];
    ops.mic.querySelector('span').textContent=custom?micLabel:state;
    ops.mic.setAttribute('aria-label',custom?micLabel+'，'+state:state);
    ops.mic.setAttribute('aria-pressed',String(input?.muted===true));
    ops.mic.disabled=!input||!connected;
    ops.mic.classList.toggle('a-warn',input?.muted===true);
  }
  async function readMic(){
    if(micBusy)return;
    lastMic=Date.now();micBusy=true;
    try{const value=await io.readMic(); if(alive&&connected)micState(value);}
    catch(_){if(alive)micState(null);}
    finally{micBusy=false;}
  }
  function wireHelp(show){
    if(page!=='home')return;
    $('.a-wire').hidden=!show;
    $('.a-center').hidden=show;
    ops.connect.setAttribute('aria-expanded',String(show));
  }
  async function onClick(op){
    const b=ops[op];
    if(!alive || b.disabled || b.dataset.pending)return;
    if(op.startsWith('go-')){wireHelp(false);io.go(op.slice(3));return;}
    if(op==='overview'){io.overview();return;}
    if(op==='connect'){wireHelp($('.a-wire').hidden);return;}
    if(op==='dismiss'){wireHelp(false);return;}
    if(op==='wireless'){io.connect();return;}
    if(op==='aod'){io.nightClock?.();return;}
    if(op==='weather'){
      if(io.weather)io.weather();
      else io.notify(weatherInfo?.description||'在电脑端「安比副屏助手」中选择天气城市');
      return;
    }
    if(io.preview===true){io.notify?.('仅为预览，请在手机上操作');return;}
    const playerOp=Object.prototype.hasOwnProperty.call(mediaOps,op);
    let value=op==='mic'?mic:null;
    if(playerOp){
      if(mediaBusy||!media)return;
      const start=pressed;
      pressed=null;
      value=start?.op===op?start.value:snapshot(media);
      if(start?.op===op&&(sourceKey(media)!==start.key||op==='playpause'&&media.playing!==value.playing)){
        io.notify('播放状态或音源已变化，请重新点按');return;
      }
    }
    if(op==='new' && Date.now()>resetDeadline){
      resetDeadline=Date.now()+3000;io.notify('3 秒内再点一次，清空本次帧率统计');return;
    }
    resetDeadline=0;
    if(present&&(op==='measure'||op==='new')){
      if(!connected||!gameInput||!io.frames||io.gameVisible?.()===false)return;
      const nowMs=io.clock?.()??Date.now();
      io.haptic?.();
      io.frames.command(op,nowMs);
      draw({...gameInput,nowMs});
      if(op==='new')io.notify('本次帧率统计已重置');
      return;
    }
    b.dataset.pending='1';
    try{
      if(op==='mic'&&(!mic||micBusy))return;
      if(op==='mic')micBusy=true;
      if(playerOp){mediaBusy=true;paintPlayer(media);}
      const result=await io.action(op==='measure'?rtssAction:actions.get(op)||op,value);
      if(!alive||(!connected&&(playerOp||op==='mute')))return;
      if(op==='mute'&&num(result?.volume))paintAudio(result);
      if(playerOp&&result?.pending===true){io.notify('已发送，等待电脑播放器更新');return;}
      if(playerOp&&result&&'media' in result&&sourceKey(media)===sourceKey(value)&&
        (!num(media?.sampledAt)||!num(result.media?.sampledAt)||result.media.sampledAt>=media.sampledAt))paintPlayer(result.media);
      if(op==='mic'){micBusy=false;await readMic();}
      if(!alive)return;
      b.classList.add('a-ok');setTimeout(()=>b.classList.remove('a-ok'),480);
    }catch(e){if(op==='mic')micBusy=false;io.notify(e.message||'操作未完成');}
    finally{
      if(playerOp){mediaBusy=false;if(alive)paintPlayer(media);}
      delete b.dataset.pending;
    }
  }
  if(page==='home')for(const op of Object.keys(mediaOps)){
    ops[op].addEventListener('pointerdown',()=>{pressed={op,key:sourceKey(media),value:snapshot(media)};});
    ops[op].addEventListener('pointercancel',()=>{pressed=null;});
  }
  for(const [op,b] of Object.entries(ops)) b.addEventListener('click',()=>onClick(op));
  const valid=(v,upper=Infinity)=>num(v)&&v>=0&&v<=upper?v:null;
  const fresh=(at,now)=>!num(at)||(now-at<=6000&&at-now<=6000);
  function plot(k,v){
    text(k,fmt(v));
    values[k].closest('.a-kpi').classList.toggle('a-unknown',!num(v));
    if(!lines)return;
    const a=history[k];
    const hi=k==='temp'?Math.max(100,Math.ceil(Math.max(...a,0)/10)*10):100;
    drawGraph(k,Array(36-a.length).fill(null).concat(a),3,3,106,17,hi);
  }
  // A PC or layout preview can show recent live batches. Only the phone
  // records measurements, and a preview never starts a second measurement.
  function previewFrames(raw,now){
    const status=raw?.status==='ok'&&(!num(raw.updatedAt)||now-raw.updatedAt>2500||raw.updatedAt>now+1000)?'stale':raw?.status;
    const batches=Array.isArray(raw?.batches)?raw.batches.slice(-4):[];
    const hist=[],histAt=[];
    for(const b of batches){
      if(!num(b?.at)||!b.us?.length||!Array.isArray(b.us)||!b.us.every(t=>Number.isSafeInteger(t)&&t>0))continue;
      histAt.push(b.at);hist.push(b.us.length*1e6/b.us.reduce((a,t)=>a+t,0));
    }
    const fps=hist[hist.length-1]??raw?.fps;
    return {status,app:raw?.app,fps,frameTimeMs:fps>0?1000/fps:null,hist,histAt};
  }
  function paintGame(s,pc,gpu,ram,now){
    const data=s?.gameFrames;
    present=!!data||io.frames?.selected===true||!s?.rtss;
    const live=connected&&io.gameVisible?.()!==false;
    if(!live)leaveGame();
    let r=null;
    if(present){
      if(live&&data&&io.frames)r=io.frames.read(data,now);
      else {io.frames?.leave();if(live)r=previewFrames(data,now);}
    }else r=s.rtss;
    const key=present?io.frames?.identity:'rtss';
    if(frameKey!==key){frameKey=key;resetDeadline=0;}
    const current=fresh(r?.updatedAt,now);
    const ok=connected&&r?.status==='ok'&&current;
    const status=!connected?'电脑已断开':!current?'数据已过期':({
      waiting:'等待游戏启动',starting:'正在启动采集',no_frames:'等待游戏画面',
      permission:'采集权限不足',unavailable:'暂不支持采集',stale:'数据已过期',
      not_installed:'旧版采集未安装',not_running:'旧版采集未运行',no_game:'等待游戏启动',game_not_detected:'未检测到游戏'
    })[r?.status]||'等待帧率数据';
    const app=typeof r?.app==='string'?r.app.replace(/\.exe$/i,''):'';
    text('rtss',ok?(app||'游戏运行中'):app?app+' · '+status:status);
    $('.a-gstate').classList.toggle('a-ready',!!ok);
    const measuring=r?.state==='measuring', paused=r?.state==='paused';
    rtssAction=measuring?'pause':'measure';
    const label=measuring?'暂停统计':paused?'继续统计':'开始统计';
    if(ops.measure.textContent!==label){ops.measure.textContent=label;ops.measure.setAttribute('aria-label',label);}
    disable(ops.measure,!live||(!ok&&!measuring)||present&&(!io.frames||!r?.ready&&!measuring));
    disable(ops.new,!live||!r||(!measuring&&!paused&&!(r.measuredSec>0)&&!num(r.low1)));
    const fpsText=v=>ok&&num(v)&&v>0?(v<1?'<1':fmt(v)):missing;
    text('fps',fpsText(r?.fps));text('avg',fpsText(r?.avg));
    text('frame',ok&&num(r.frameTimeMs)&&r.frameTimeMs>0?r.frameTimeMs.toFixed(2):missing);
    text('low',fpsText(r?.low1));text('low01',fpsText(r?.low01));
    const count=r?.count||0;
    const progress=!ok?status:!present?(paused?'统计已暂停':measuring?'旧版统计中':'旧版数据'):
      !io.frames?'手机本地统计':paused?'已暂停 · '+count+' 帧':!measuring?'点开始统计测量 Low':
      count<100?'统计中 · '+count+'/100 帧':count<1000?'0.1% Low · '+count+'/1000 帧':'统计中 · '+count+' 帧';
    text('measureInfo',progress);
    $('.a-stats').classList.toggle('a-compact',ok&&[r.fps,r.avg,r.low1,r.low01].some(v=>v>=999.5));
    const limit=present?128:60;
    // Keep the last minute visible through a sampling stall, but never draw a
    // live dot or display an expired FPS. A disconnected phone clears the plot.
    const plotHistory=ok||live&&present&&io.frames&&(r?.status==='no_frames'||r?.status==='stale');
    const raw=plotHistory&&Array.isArray(r.hist)?r.hist.slice(-limit):[];
    const at=plotHistory&&Array.isArray(r.histAt)&&r.histAt.length===r.hist?.length?r.histAt.slice(-limit):null;
    text('frameSource',present?'PresentMon · FPS':'RTSS · FPS');
    text('range',at||present?'过去 60 秒':'最近 60 个采样');
    text('xLeft',at||present?'−60 s':'较早');text('xRight',at||present?'现在':'最近');
    const pts=raw.map((v,i)=>num(v)&&v>0&&(!at||num(at[i])&&now-at[i]<=60000&&at[i]-now<=1000)?v:null);
    const hist=at?pts:Array(60-pts.length).fill(null).concat(pts);
    const samples=pts.filter(num);
    const high=Math.max(60,Math.ceil(Math.max(...samples,0)*1.1/20)*20);
    text('max',String(high));text('mid',String(high/2));
    drawGraph('fps',hist,35,10,358,88,high,at,now,ok);
    text('empty',samples.length?'':!connected?'等待电脑重新连接':ok?'正在收集帧率样本':
      r?.status==='permission'?'请在电脑端检查采集权限':r?.status==='unavailable'?'请检查电脑端采集组件':status);
    function meterValue(k,n,desc,extra){
      text(k,fmt(n,'%'));text(k+'-desc',desc);text(k+'-extra',extra);
      $(`.a-${k} .a-fill i`).style.width=(num(n)?pct(n):0)+'%';
    }
    const card=(gpu?.name||'').replace(/^(?:NVIDIA\s+)?(?:GeForce\s+)?/i,'');
    const model=(pc?.cpuName||'').match(/i[3579]-\w+/i)?.[0] || pc?.cpuName;
    const extra=(temp,power)=>[fmt(valid(temp,200),'°C'),fmt(valid(power),' W')].filter(v=>v!==missing).join(' / ')||missing;
    meterValue('gpu',valid(gpu?.util,100),card||missing,extra(gpu?.temp,gpu?.power));
    meterValue('cpu',valid(pc?.cpu,100),model||missing,extra(pc?.cpuTemp,pc?.cpuPower));
    meterValue('ram',ram,'已用 / 总量',num(ram)?pc.ramUsedGb.toFixed(1)+' / '+Number(pc.ramTotalGb.toFixed(1))+' GB':missing);
  }
  function tickClock(now){
    if(!alive||page!=='home')return;
    const dd=now instanceof Date?now:new Date(num(now)?now:Date.now());
    const pad=v=>String(v).padStart(2,'0');
    text('hours',pad(dd.getHours()));text('minutes',pad(dd.getMinutes()));text('seconds',pad(dd.getSeconds()));
    text('date',`${dd.getMonth()+1}月${dd.getDate()}日  周${'日一二三四五六'[dd.getDay()]}`);
  }
  function draw(data){
    applyPanel(io.panel);
    const {online,now,weather,state,transport,nowMs=Date.now()}=data;
    connected=online===true;
    stage.classList.toggle('a-away',!connected);
    if(io.preview===true||Date.now()-lastBattery>=15000){
      lastBattery=Date.now();
      const b=io.battery?.(),has=num(valid(b?.level,100));
      text('battery',has?b.level+'%':'设置');
      ops.overview.classList.toggle('a-no-battery',!has);
      ops.overview.classList.toggle('a-charging',has&&b.plugged===true);
      ops.overview.setAttribute('aria-label',has?(b.plugged?'正在充电，':'')+'电量 '+b.level+'%，页面总览与设置':'页面总览与设置');
      $('.a-batt i').style.width=(has?pct(b.level):0)+'%';
    }
    if(data.board)return; // no microphone polls or control/graph updates behind AI
    const s=connected?state:null, pc=fresh(s?.pc?.sampledAt,nowMs)?s?.pc:null;
    const cards=[pc?.gpu,...(Array.isArray(pc?.gpus)?pc.gpus:[])];
    const gpu=cards.find(g=>g&&[g.temp,g.util,g.power].some(v=>num(v)&&v>=0))||cards.find(Boolean);
    const ram=num(pc?.ramTotalGb)&&pc.ramTotalGb>0&&num(pc.ramUsedGb)?valid(pc.ramUsedGb/pc.ramTotalGb*100,100):null;
    if(slider)paintAudio(s?.audio);
    if(page==='home'){
      tickClock(now);
      weatherInfo=deskWeather(weather,nowMs);
      const {label,icon:sky,description,stale}=weatherInfo;
      text('city',String(weather?.city||'').trim());text('weather',label);
      attr(ops.weather,'aria-label',description);
      attr(ops.weather,'data-stale',String(stale));
      attr(ops.weather,'title',description);
      ops.weather.classList.toggle('a-wx-long',label.length>=6);
      if($('.a-sky').dataset.sky!==sky){$('.a-sky').innerHTML=icon(sky);$('.a-sky').dataset.sky=sky;}
      text('status',connected?'电脑已连接':online===false?'等待 USB':'正在连接');
      text('link',connected?(transport||'确认中'):'连接说明');
      text('channel',connected?(transport||'确认中'):'等待连接');
      stage.classList.toggle('a-wireless',connected&&transport==='Wi-Fi 备用');
      const sample={cpu:valid(pc?.cpu,100),temp:valid(gpu?.temp,200),ram};
      const at=pc?.sampledAt??Math.floor(nowMs/1000)*1000;
      const seq=pc?.seq??at;
      if(!pc||lastRun!==pc.runId||at<lastSample||seq<lastSeq){
        for(const a of Object.values(history))a.length=0;
        lastSeq=null;lastSample=0;
      }
      if(pc&&seq!==lastSeq){
        const elapsed=lastSample?Math.round((at-lastSample)/1000):1;
        // Consecutive hardware readings can be two seconds apart on local
        // cards. Leave a gap only for missed readings or a stalled source.
        const sequenced=Number.isInteger(pc.seq)&&Number.isInteger(lastSeq);
        const skips=Math.min(35,Math.max(0,sequenced?pc.seq-lastSeq-1:elapsed-1,
          sequenced&&elapsed>3?Math.floor(elapsed/2)-1:0));
        lastRun=pc.runId;lastSeq=seq;lastSample=at;
        for(const [k,v] of Object.entries(sample)){
          const a=history[k];
          a.push(...Array(skips).fill(null),v);
          if(a.length>36)a.splice(0,a.length-36);
        }
      }
      for(const [k,v] of Object.entries(sample))plot(k,v);
      paintPlayer(s?.media);
    }else if(page==='game'){gameInput=data;paintGame(s,pc,gpu,ram,nowMs);}
    else{
      for(const k of targets)disable(ops[k],!connected);
      if(!connected){lastMic=0;micState(null);}
      else if(Date.now()-lastMic>2500){if(!mic)micState(null);readMic();}
    }
  }
  return {draw,tickClock,setPanel,leaveGame,weatherIcon:icon,destroy(){alive=false;queued=null;leaveGame();watcher?.disconnect();cancelAnimationFrame(first);window.removeEventListener('resize',fit);}};
}

// Format a UTC instant on the weather location's clock. Old cached readings use device time.
export function weatherTime(ms,offset){
  if(!Number.isFinite(ms))return '—';
  const local=Number.isFinite(offset)&&Math.abs(offset)<=50400;
  const date=new Date(ms+(local?offset*1000:0)),pad=n=>String(n).padStart(2,'0');
  return pad(local?date.getUTCHours():date.getHours())+':'+pad(local?date.getUTCMinutes():date.getMinutes());
}
// Shared by the panel, the manual clock and the PC preview. The raw payload
// comes from the paired agent. A cached reading is never presented as live.
export function deskWeather(raw, nowMs=Date.now()){
  const city=String(raw?.city||'').trim();
  const blank=(label,description)=>({label,icon:'temp',description,stale:false,available:false,condition:''});
  if(raw?.label && !Number.isFinite(raw.temperature)){
    return {label:String(raw.label),icon:raw.sun?'sun':'cloud',description:String(raw.label),stale:!!raw.stale};
  }
  if(!raw||raw.reason==='unconfigured'||(!city&&!raw.unavailable&&!raw.loading&&!Number.isFinite(raw.temperature)))
    return blank('设置天气','在电脑端「安比副屏助手」中选择天气城市');
  if(raw.loading)return blank('更新中',city+' · 天气更新中');
  const age=nowMs-raw.observedAt, fetchedAge=nowMs-raw.fetchedAt;
  if(raw.unavailable||!Number.isFinite(raw.temperature)||!Number.isFinite(raw.observedAt)
      ||age>=7200000||age< -60000||!Number.isFinite(raw.fetchedAt)||fetchedAge>=7200000||fetchedAge< -60000)
    return blank('天气暂缺',(city?city+' · ':'')+'暂时没有可用的天气数据');
  const code=raw.code, day=raw.isDay;
  const names={0:'晴',1:'晴间多云',2:'多云',3:'阴',4:'烟',5:'烟霾',45:'雾',48:'雾凇',51:'毛毛雨',53:'毛毛雨',55:'毛毛雨',
    56:'冻雨',57:'冻雨',61:'小雨',63:'中雨',65:'大雨',66:'冻雨',67:'冻雨',71:'小雪',73:'中雪',75:'大雪',
    77:'雪粒',80:'阵雨',81:'阵雨',82:'强阵雨',85:'阵雪',86:'强阵雪',95:'雷雨',96:'雷雨冰雹',99:'雷雨冰雹'};
  const condition=(typeof raw.condition==='string'&&raw.condition.trim().slice(0,8))||(Number.isInteger(code)?names[code]:null);
  const icon=!condition||!Number.isInteger(code)?'temp':code===0?(day===true?'sun':day===false?'moon':'temp')
    :code<3?(day===true?'partly':day===false?'partlyNight':'cloud'):code===3?'cloud'
    :code===38?'snow':code<=48?'fog':code>=95?'storm':(code>=68&&code<=79||code>=83)?'snow':'rain';
  const stale=!!raw.stale||fetchedAge>=900000||(raw.source!=='wttr.in'&&age>=2700000);
  const temp=Math.round(raw.temperature)+'°';
  const shortCondition=(condition||'气温').replace(/^局部|^强阵性|^阵性|^重度/,'').replace('冻毛雨','冻雨').replace('小雨夹雪','雨夹雪');
  const label=(stale?'缓存':code===1?'少云':code===96||code===99?'冰雹':shortCondition)+' '+temp;
  const description=[city,(condition||'气温')+' '+temp+'C',(raw.estimatedTime?'约':'')+weatherTime(raw.observedAt,raw.utcOffsetSec),stale?'缓存':'',raw.source].filter(Boolean).join(' · ');
  return {label,icon,description,stale,available:true,condition:condition||''};
}
