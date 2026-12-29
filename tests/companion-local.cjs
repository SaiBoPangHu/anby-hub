
const assert=require('node:assert/strict'),path=require('node:path'),{chromium}=require('playwright');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.A35_CHROME||'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true});
 try{
  const page=await b.newPage({viewport:{width:800,height:360},hasTouch:true});
  const dir=path.resolve('upstream/android/app/src/main/assets/www');
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  await page.route('**/*',route=>{
    const u=new URL(route.request().url());
    if(u.host!=='anby.invalid')return route.abort();
    if(u.pathname==='/')return route.fulfill({body:'<meta charset="utf-8"><link rel="stylesheet" href="/a35.css"><main class="w-a35" style="position:fixed;inset:0"></main>',contentType:'text/html'});
    if(!/^\/(?:companion(-art|-live)?\.js|a35-ui\.js|a35\.css|a35\.png)$/.test(u.pathname))return route.abort();
    return route.fulfill({path:path.join(dir,u.pathname)});
  });
  await page.goto('http://anby.invalid/');
  await page.evaluate(async()=>{
    const {mountDesk}=await import('./a35-ui.js'),{mountCompanion}=await import('./companion.js');
    const box=document.querySelector('main'),q=s=>box.querySelector(s);
    const check=(test,why)=>{if(!test)throw Error(why);};
    const ops=[],click=op=>q(`[data-ab="${op}"]`).click(),switchTo=k=>{click('picker');click('use-'+k);};
    const desk=mountDesk(box,'home',{avoidCutout:true});
    const io={office:async k=>ops.push(k),send:async k=>ops.push(k),onCard:k=>{window.currentCard=k;}};
    let comp=mountCompanion(box,io),time=Date.now(),network=false;
    const panel={card:'focus',focusMin:15,nick:'用户',phrase:'本机测试'};
    const pc={}; Date.now=()=>time;
    const tick=()=>comp.update(panel,{online:network,now:new Date(time),state:{anby:pc}});
    const row=()=>JSON.parse(localStorage.getItem('anby.phone.v1'));
    tick();click('reply');check(q('.ab-quote').textContent.includes('本机测试'),'personalized reply');
    const r=q('.ab-reply').getBoundingClientRect();check(r.width>200&&r.height>250,'full portrait target');
    click('toggle');time+=43000;tick();click('toggle');
    const remaining=q('.ab-time').textContent;
    check(remaining==='14:17','pause exact to second');
    switchTo('notes');click('check');click('edit-notes');
    q('.ab-sheet input').value='<b>';click('save-notes');click('check');
    check(!q('.ab-checked b')&&row().checks[0],'no HTML injection in notes');
    comp.destroy();comp=mountCompanion(box,io);time+=300000;tick();
    check(q('.ab-checked')&&row().selected==='notes','offline reload persisted');
    switchTo('focus');check(q('.ab-time').textContent===remaining,'paused timer preserved');
    for(let round=1;round<=4;round++){
      click('toggle');if(round===1){switchTo('player');comp.destroy();comp=mountCompanion(box,io);tick();}
      time+=900001;tick();tick();if(round===1)switchTo('focus');
      check(row().rounds===round&&row().until===0,'exactly one completion after expiry');
    }
    check(q('.ab-help').textContent.includes('15'),'rest after four rounds');
    time+=86400000;tick();check(row().checks[0],'offline phone clock must not reset notes');
    comp.syncNotesDay(21000);comp.syncNotesDay(21001);check(!row().checks[0]&&row().selected==='notes','reset on a new PC cycle');
    switchTo('player');comp.syncNotesDay(21001);comp.syncNotesDay(21000);
    check(row().selected==='player','duplicate or older PC day must not reopen notes');
    // Recreate pre-upgrade on-device settings, including a running user's daily progress.
    const remount=(selected,card)=>{
      comp.destroy();panel.card=card;
      localStorage.setItem('anby.phone.v1',JSON.stringify({...row(),selected,pref:{...row().pref,card},
        notes:['甲','乙'],checks:[true,false],remain:175,rounds:2,notesCycle:21001}));
      comp=mountCompanion(box,io);tick();
      const saved=row();
      check(saved.checks[0]&&!saved.checks[1]&&saved.notes.join('')==='甲乙'&&saved.notesCycle===21001,'lost note data');
      check(saved.remain===175&&saved.rounds===2,'lost focus progress');
    };
    for(const hidden of ['lab','office']){
      for(const [pref,expected] of [[hidden,'focus'],['notes','notes'],['iss','iss'],['player','player'],['spectrum','player']]){
        remount(hidden,pref);
        check(row().pref.card===expected&&row().selected===expected&&window.currentCard===expected,'legacy '+hidden+' with '+pref);
      }
      remount('notes',hidden);
      check(row().selected==='notes'&&window.currentCard==='notes','preserve active card with removed preference');
      click('picker');click('default');
      check(row().pref.card==='focus'&&row().selected==='focus','removed default must fall back to focus');
    }
    remount('notes','focus');
    network=true;pc.office='word';pc.experiment={status:'running',title:'已隐藏的实验',progress:63,updatedAt:time};tick();
    click('picker');
    for(const op of ['use-lab','use-office','detail','office']){
      const fake=document.createElement('button');fake.dataset.ab=op;fake.dataset.key='addComment';q('.ab-grid').append(fake);
      fake.click();fake.remove();tick();
      check(window.currentCard==='notes'&&row().selected==='notes'&&!q('[data-key]')&&!q('[data-ab=detail]'),'ignored hidden action '+op);
    }
    click('close');
    network=false;tick();
    window.localTest={row,ops,destroy(){comp.destroy();desk.destroy();}};
  });
  const tap=op=>page.locator(`[data-ab="${op}"]:visible`).tap({timeout:3000});
  const options=['focus','notes','player','iss'];
  const labels=['汉堡专注钟','六分街便签','音乐中心','空间站过境'];
  const checkPicker=async selected=>{
    const buttons=page.locator('.ab-grid [data-ab^="use-"]');
    const data=await buttons.evaluateAll(items=>items.map(el=>({id:el.dataset.ab.slice(4),
      label:el.textContent,chosen:el.classList.contains('ab-chosen'),pressed:el.getAttribute('aria-pressed')==='true'})));
    assert.deepEqual(data.map(v=>v.id),options);
    assert.deepEqual(data.filter(v=>v.chosen).map(v=>v.id),[selected]);
    assert.deepEqual(data.filter(v=>v.pressed).map(v=>v.id),[selected]);
    for(const [i,item] of data.entries())assert(item.label.includes(labels[i]));
    assert.match(await page.locator('.ab-sheet [data-ab=default]').innerText(),/跟随电脑默认/);
  };
  await tap('picker');await checkPicker('notes');
  assert.equal(await page.locator('[data-ab=use-notes] small').innerText(),'已完成 1 / 2');
  assert.equal(await page.locator('[data-ab=use-focus] small').innerText(),'已暂停');
  assert.equal(await page.locator('.ab-default span').innerText(),'汉堡专注钟');
  for(const [width,height] of [[800,360],[640,360],[360,800]]){
    await page.evaluate(theme=>document.querySelector('.w-a35').dataset.anbyTheme=theme,width===800?'jade':width===640?'mist':'amber');
    await page.setViewportSize({width,height});
    await page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
    const issues=await page.evaluate(()=>{
      const sheet=document.querySelector('.ab-sheet[data-kind=picker]'),bounds=sheet.getBoundingClientRect();
      const contains=(a,b)=>b.width>0&&b.height>0&&a.left<=b.left+1&&a.right>=b.right-1&&a.top<=b.top+1&&a.bottom>=b.bottom-1;
      const fail=[];
      if(!contains({top:0,left:0,bottom:innerHeight,right:innerWidth},bounds))fail.push('offscreen');
      const hit=[];
      for(const b of sheet.querySelectorAll('button')){
        const id=b.dataset.ab,r=b.getBoundingClientRect();
        if(!contains(bounds,r)||b.scrollWidth>b.clientWidth+1||b.scrollHeight>b.clientHeight+1)fail.push(id+' clipped');
        if(!b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)))fail.push(id+' covered');
        if(hit.some(a=>Math.min(a.right,r.right)>Math.max(a.left,r.left)+1&&Math.min(a.bottom,r.bottom)>Math.max(a.top,r.top)+1))fail.push(id+' overlaps');
        hit.push(r);
        const texts=document.createTreeWalker(b,NodeFilter.SHOW_TEXT);
        for(let n=texts.nextNode();n;n=texts.nextNode()){
          if(!n.nodeValue.trim()||n.parentElement.closest('svg'))continue;
          const range=document.createRange();range.selectNodeContents(n);
          for(const rect of range.getClientRects())if(!contains(r,rect))fail.push(id+' label clipped');
        }
      }
      return fail;
    });
    assert.deepEqual(issues,[],width+' x '+height+' picker '+issues.join(', '));
    if(process.env.ANBY_LIVE_SHOTS)await page.screenshot({path:path.join(process.env.ANBY_LIVE_SHOTS,`picker-${width}x${height}.png`)});
  }
  for(const id of options){
    await tap('use-'+id);
    assert.equal(await page.evaluate(()=>localTest.row().selected),id);
    assert.equal(await page.evaluate(()=>window.currentCard),id);
    await tap('picker');await checkPicker(id);
  }
  await tap('default');
  assert.equal(await page.evaluate(()=>localTest.row().selected),'focus');
  assert.deepEqual(await page.evaluate(()=>{localTest.destroy();return localTest.ops;}),[]);
  assert.deepEqual(errors,[]);
  console.log('PASS four offline cards, selected state and default, three picker sizes, hidden-card migration, ignored hidden selections, spectrum alias, offline focus, four rounds, PC day reset, escaped notes');
 }finally{await b.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
