// PresentMon sends the durations of individual frames in microseconds.
// Keep exact frequency counts instead of keeping a frame array for a long run.
function totals(){
  let count=0, duration=0;
  const bins=new Map();
  function push(us){
    for(const t of us){
      count++;duration+=t;
      const key=Math.floor(t/1024);
      let bin=bins.get(key);
      if(!bin){bin=new Map();bins.set(key,bin);}
      bin.set(t,(bin.get(t)||0)+1);
    }
  }
  function read(){
    // Walk the slow end once. Low FPS = reciprocal of mean interval, not
    // a percentile of FPS, nor an average of one-second FPS samples.
    const n1=Math.floor(count/100),n01=Math.floor(count/1000);
    let low1=null,low01=null,n=0,sum=0;
    const slowFirst=(a,b)=>b-a;
    if(n1)outer:for(const k of Array.from(bins.keys()).sort(slowFirst)){
      const bin=bins.get(k);
      for(const t of Array.from(bin.keys()).sort(slowFirst)){
        const take=Math.min(bin.get(t),n1-n);
        if(n<n01&&n+take>=n01)low01=n01*1e6/(sum+(n01-n)*t);
        sum+=take*t;n+=take;
        if(n===n1){low1=n*1e6/sum;break outer;}
      }
    }
    return {count,avg:duration?count*1e6/duration:null,low1,low01};
  }
  return {push,read};
}

export function frameMeter(){
  // A collector tick is about a second. One empty stdout read can be followed
  // by a single batch containing two seconds of real frame intervals.
  const liveMs=2500;
  let identity='',lastSeq=-1,lastAt=0,lastSeen=0,after=null,visible=false;
  let mode='idle',hist=[],total=totals(),stats=total.read();
  let ready=false,selected=false,breakNext=true,emptyRead=false;
  const retired=new Set();
  function reset(){
    mode='idle';total=totals();stats=total.read();after=null;
  }
  function leave(){
    visible=false;ready=false;after=null;breakNext=true;emptyRead=false;
  }
  function history(now){
    hist=hist.filter(b=>b.at>=now-60000).slice(-128);
    return {hist:hist.map(b=>b.fps),histAt:hist.map(b=>b.at)};
  }
  function command(action,now){
    if(action==='new'){reset();return;}
    if(mode==='measuring'){mode='paused';after=null;}
    else if(ready){mode='measuring';after=now;}
  }
  function read(raw,now){
    selected=true;
    const session=raw?.session, pid=raw?.pid;
    const app=typeof raw?.app==='string'?raw.app.trim():'';
    const stamp=raw?.updatedAt;
    const name=typeof session==='string'&&session&&Number.isSafeInteger(pid)&&pid>0&&app
      ?JSON.stringify([session,pid,app.toLowerCase()]):'';
    let status=raw?.status||'waiting';
    // A repeated packet can expire in transit while capture is continuous.
    // Reject it before switching sessions, without extending its timestamp.
    const late=status==='ok'&&Number.isFinite(stamp)&&now-stamp>liveMs&&now-stamp<=6000;
    if(status==='ok'&&(!Number.isFinite(now)||!Number.isFinite(stamp)||stamp<now-liveMs||stamp>now+1000))status='stale';
    if(name&&name!==identity&&retired.has(name))status='stale';
    if(name&&name!==identity&&status!=='stale'){
      if(identity)retired.add(identity);
      if(retired.size>8)retired.delete(retired.values().next().value);
      reset();leave();identity=name;lastSeq=-1;lastAt=0;hist=[];
    }
    if(status==='ok'&&!name)status='waiting';
    if(!Number.isFinite(now)||now<lastSeen-1000||now-lastSeen>6000)leave();
    lastSeen=now;
    if(status!=='ok'){
      // A genuinely idle source has no active session. Do not offer to pause
      // a finished measurement during the delay before the phone goes home.
      if(status==='waiting'&&!name&&identity){
        reset();identity='';lastSeq=-1;lastAt=0;hist=[];
      }
      const stalled=name&&name===identity&&(status==='no_frames'||status==='stale');
      if(stalled&&visible&&lastAt&&(late||status==='no_frames'&&now-lastAt<=liveMs)){
        ready=false;
        if(!late)emptyRead=true;
      }else leave();
      return {status,app,state:mode,...stats,ready:false,
        ...(stalled?history(now):{hist:[],histAt:[]})};
    }
    // The first visible response is a boundary. Previously delivered batches
    // can seed the live indicator but cannot contribute to the measurement.
    // Keep the previous minute across stalled output from a live swapchain.
    // A fresh session still clears history above. Break the line at a gap.
    if(!visible){
      visible=true;
      if(mode==='measuring')after=now;
    }
    const batches=(Array.isArray(raw.batches)?raw.batches:[]).slice(-4)
      .filter(b=>Number.isSafeInteger(b?.seq)&&b.seq>=0&&Number.isFinite(b.at))
      .sort((a,b)=>a.seq-b.seq);
    let changed=false;
    for(const {seq,at,us} of batches){
      if(seq<=lastSeq||at<=lastAt||at>now+1000||at<now-6000||!Array.isArray(us)||!us.length)continue;
      if(!us.every(t=>Number.isSafeInteger(t)&&t>0))continue;
      const duration=us.reduce((s,t)=>s+t,0);
      if(!Number.isSafeInteger(duration))continue;
      const elapsed=at-lastAt;
      // Sequence numbers only advance on actual frames. A repeated OK packet
      // is harmless. After an explicit empty read from an older collector,
      // bridge only if the next intervals cover the gap (allow timer jitter).
      const interrupted=emptyRead&&(seq!==lastSeq+1||duration/1000+150<elapsed);
      if(interrupted&&mode==='measuring')after=now;
      if(hist.length&&(breakNext||interrupted||elapsed>liveMs||seq!==lastSeq+1))
        hist.push({at:(lastAt+at)/2,fps:null});
      breakNext=false;emptyRead=false;
      hist.push({at,fps:us.length*1e6/duration});
      lastSeq=seq;lastAt=at;
      // at is the end of a batch. Drop the entire straddling batch rather
      // than admitting any frames from a hidden or paused interval.
      if(mode==='measuring'&&after!=null&&at-duration/1000>=after){
        total.push(us);changed=true;
      }
    }
    if(changed)stats=total.read();
    const points=history(now);
    const end=hist[hist.length-1];
    ready=!!end&&now-end.at<=liveMs;
    const fps=ready?end.fps:Number.isFinite(raw.fps)&&raw.fps>0?raw.fps:null;
    return {status:fps?'ok':'no_frames',app,state:mode,...stats,fps,
      frameTimeMs:fps?1000/fps:null,...points,ready};
  }
  return {read,command,leave,get selected(){return selected;},get identity(){return identity;}};
}
