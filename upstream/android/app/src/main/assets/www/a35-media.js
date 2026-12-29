
// Common, ordered command path for the player, spectrum and control pages.
// A captured target is never silently replaced by a newer playback session.
const controls={prev:'canPrev',next:'canNext',playpause:'canPlayPause'};
export function panelMedia({api,read,connected,acceptMedia,acceptAudio,cancelReads,clock}){
  let busy=false,tail=Promise.resolve(),serial=0;
  const pending=new Map();
  function forget(){
    pending.clear();serial++;
  }
  function accept(field,value){
    if(field==='media'&&Number.isFinite(value?.sampledAt)&&read()?.media?.sampledAt>value.sampledAt)return;
    pending.set(field,{value,ts:clock(),mono:performance.now()});
    if(field==='media'){cancelReads();acceptMedia(value);}
    else acceptAudio(value);
  }
  function forView(s){
    if(!s||!connected()){pending.clear();return s;}
    let result=s;
    for(const [field,a] of pending){
      // A snapshot already in flight at the time of the acknowledgement can
      // arrive later, particularly on the fallback connection.
      const rawTime=field==='media'?s.media?.sampledAt:null;
      const newTime=field==='media'?a.value?.sampledAt:null;
      const newer=Number.isFinite(rawTime)&&Number.isFinite(newTime)?rawTime>newTime:(!Number.isFinite(s.ts)||s.ts>a.ts);
      if(performance.now()-a.mono>1500||newer){
        pending.delete(field);continue;
      }
      if(s[field]!==a.value)result={...result,[field]:a.value};
    }
    return result;
  }
  async function refresh(epoch){
    try{
      const r=await api('/media','GET',2300);
      if(epoch===serial&&connected()&&r&&'media' in r)accept('media',r.media);
    }catch{/* A later state frame will resynchronise. */}
  }
  async function transport(key,expected){
    if(busy)throw Error('正在等待播放器响应');
    if(!connected())throw Error('电脑已断开');
    const source=forView(read())?.media,capability=controls[key];
    if(!source||!capability||source.readOnly===true||source[capability]===false)
      throw Error('当前播放器不支持这项操作');
    const id=typeof expected==='string'?expected:expected?.controlId;
    if(!id||id!==source.controlId)throw Error('音源已切换，请重新点按');
    if(key==='playpause'&&typeof expected?.playing==='boolean'&&source.playing!==expected.playing)
      throw Error('播放状态已改变，请重新点按');
    const epoch=serial;
    busy=true;cancelReads();
    try{
      const query='?target='+encodeURIComponent(id);
      const r=await api('/media/'+key+query,'POST',4000);
      if(epoch!==serial||!connected())throw Error('连接已变化，请核对播放状态');
      if(r?.pending===true)return r;
      if(read()?.media?.controlId!==id&&read()?.media?.controlId!==r?.media?.controlId){
        await refresh(epoch);throw Error('播放器已切换，请核对当前音源');
      }
      if(r&&'media' in r)accept('media',r.media);
      else await refresh(epoch);
      return r;
    }catch(e){
      if(e.status===409||e.status===400){
        await refresh(epoch);
        throw Error(e.status===409?'播放器已切换，已刷新当前音源':'播放器未接受操作，请检查播放状态');
      }
      if(e.status===403)throw Error('当前设备没有控制权限');
      if(e.status||e.name==='AbortError'||e instanceof TypeError)throw Error('请检查播放器和电脑连接');
      throw e;
    }finally{busy=false;}
  }
  function volume(key,value,stillVisible){
    // The two sliders and mute button operate the same Windows master device.
    // Complete an earlier write before dispatching the next one.
    const epoch=serial;
    const send=async()=>{
      if(epoch!==serial||!connected()||!stillVisible())throw Error('页面或连接已变化');
      const current=read()?.audio;
      if(current?.canControl===false||!Number.isFinite(current?.volume))throw Error('电脑主音量不可用');
      if(key!=='mute'&&!Number.isFinite(value))throw Error('音量数值不可用');
      const query=key==='mute'?'op=mute':'level='+Math.max(0,Math.min(100,Math.round(value)));
      let data;
      try{data=await api('/volume?'+query,'POST');}
      catch(e){throw Error(e.status===403?'当前设备没有控制权限':'电脑主音量没有更新');}
      if(epoch===serial&&connected()&&Number.isFinite(data?.volume))accept('audio',data);
      return data;
    };
    const job=tail.then(send,send);tail=job.catch(()=>{});return job;
  }
  return {forView,transport,volume,forget};
}
