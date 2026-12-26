// Offline regression tests of the actual embedded script with a simulated receiver.
const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict'),{webcrypto}=require('node:crypto');
const html=fs.readFileSync(require('node:path').join(__dirname,'../web/index.html'),'utf8');
const code=html.split('<script>')[1].split('</script>')[0];
const tick=()=>new Promise(r=>setImmediate(r));
function setup(mode='lan'){
 const logs=[],paint=[],calls=[],events={};
 const art=new Proxy({createLinearGradient:()=>({addColorStop(){}}),fillText(...t){paint.push(t)},getImageData:()=>({data:new Uint8Array(240*240*4)})},{get:(o,k)=>o[k]||(()=>{})});
 function item(name){
  const o={name,style:{},children:[],elements:[],textContent:'',classList:{toggle(){},remove(){},add(){}},
    setAttribute(k,v){this[k]=String(v)},append(...el){this.children.push(...el)},replaceChildren(f){this.children=f?f.children:[]},click(){if(!this.disabled)return this.onclick()},getContext(){return art},before(){},focus(){},scrollIntoView(){}};
  let saved='';Object.defineProperty(o,'value',{get(){return saved},set(v){saved=String(v)}});
  return o;
 }
 const els=Object.fromEntries([...html.matchAll(/ id="([^"]+)"/g)].map(a=>[a[1],item(a[1])]));
 const $=id=>els[id];
 let state={face:1,palette:3,seconds:true,rotation:30,brightness:65,enabled:true,lat:49.42298,lon:26.98713,mode:'auto',time:mode==='ap'?0:1776740400,offset:10800,weather:false,stale:false,age:0,temp:11,feels:9,humidity:65,wind:7,low:3,high:12,code:1,sunrise:405,sunset:1230,sync:mode==='ap'?'waiting':'ntp',status:mode==='ap'?'waiting':'error',activeFace:1};

 function respond(status,data={}){return {ok:status===200,status,json:async()=>JSON.parse(JSON.stringify(data))}}
 const forecast={current:{time:1776740400,temperature_2m:15},daily:{temperature_2m_max:[20]}};
 let failed=false;
 async function mock(url,req){
  calls.push([url,req.body]);
  if(url.startsWith('https:')){
   logs.push({url,req});
   if(failed)throw new Error('unavailable');
   return respond(200,{...forecast,private:'not for the clock'})
  }
  if(url==='/api/info')return respond(200,{device:'MiniCast',side:240,sources:true,faces:true,version:'0.3.1',pinRequired:false,mode,saved:true,brightness:65});
  if(req.headers['X-MiniCast']!=='1'||req.headers['X-Pin']!==undefined||req.method!=='POST')return respond(403);
  if(url==='/api/sources'&&req.body==='1')return respond(200,{mode:state.mode,sources:[],active:''});
  if(url==='/api/dial'&&req.body==='1')return respond(200,state);
  if(url==='/api/style'){
   const [face,palette,seconds,rotation,brightness,enabled,lat,lon]=req.body.split(',').map(Number);
   Object.assign(state,{face,palette,seconds:!!seconds,rotation,brightness,enabled:!!enabled,lat:lat/1e5,lon:lon/1e5,mode:'pause'});
   return respond(200,state)
  }
  if(url==='/api/forecast'){
   if(req.body!==JSON.stringify(forecast))return respond(400);
   Object.assign(state,{temp:15,weather:true,status:'ok'});return respond(200,state)
  }
  if(url==='/api/time'&&/^\d{10}$/.test(req.body)){
   if(!state.time)Object.assign(state,{time:+req.body,sync:'phone'});
   return respond(200)
  }
  if(url==='/api/networks')return respond(200,{networks:[]});
  if(url==='/api/wifi')return respond(200);
  if(url==='/api/clock')return respond(200);
  return respond(400)
 }
 const ctx=vm.createContext({Option:function(){},crypto:webcrypto,window:{addEventListener(){}},location:{hostname:mode==='ap'?'192.168.4.1':'192.168.1.1',protocol:mode==='offline'?'file:':'http:'},navigator:{},document:{addEventListener(){},getElementById:$,createElement:item,createDocumentFragment:()=>item('fragment')},fetch:mock,confirm:()=>false,TextEncoder,AbortController,setTimeout,clearTimeout,clearInterval,setInterval(fn,ms){events[ms]=fn},performance});
 vm.runInContext(code,ctx);

 return {$,calls,logs,paint,state,events,fail(){failed=true}};
}
async function run(){
 {
  const {$,calls,paint,events}=setup('offline');await tick();
  for(let p=0;p<4;p++)for(let f=0;f<5;f++){
   paint.length=0;$('p'+p).click();$('f'+f).click();events[1000]();
   assert.equal($('f'+f)['aria-pressed'],'true');assert.equal($('p'+p)['aria-pressed'],'true');
   assert(paint.length>2);for(const t of paint)assert(!/NaN|undefined/.test(t[0]));
  }
  assert.equal(calls.length,0);
  assert.equal($('styleSave').disabled,true);
  console.log('Offline file preview: all 20 combinations draw, no network activity')
 }
 {
  const {$,calls,logs,state}=setup();await tick();
  assert.deepEqual(calls,[['/api/info',undefined],['/api/sources','1'],['/api/dial','1']]);
  assert.equal($('pin'),undefined);
  assert.equal($('f1')['aria-pressed'],'true');assert.equal($('p3')['aria-pressed'],'true');
  assert.equal($('city').value,'0');assert.equal($('rotation').value,'30');assert.equal(logs.length,0);
  assert.equal($('viaBrowser').hidden,false);
  await $('forecast').click();
  assert.equal(logs.length,1);assert.equal(state.weather,true);
  const r=logs[0].req;
  assert.equal(r.credentials,'omit'); assert.equal(r.referrerPolicy,'no-referrer');assert.equal(r.redirect,'error');
  assert.equal(r.headers,undefined);
  assert(logs[0].url.startsWith('https://api.open-meteo.com/v1/forecast?latitude=49.42298&longitude=26.98713&'));
  assert.equal($('viaBrowser').hidden,true);
  $('f4').click();$('p1').click();$('seconds').checked=false;$('seconds').onchange();$('brightness').value=77;$('brightness').oninput();
  $('rotation').value=300;$('rotation').onchange();$('city').value=1;$('city').onchange();
  assert.equal($('viaBrowser').hidden,true);assert.match($('wxLive').textContent,/Приклад/);
  await $('styleSave').click();await tick();
  assert.deepEqual(calls.find(([u])=>u==='/api/style'),['/api/style','4,1,0,300,77,1,5045010,3052340']);
  assert.equal(state.face,4);assert.equal(logs.length,1);assert.equal(state.seconds,false);
  $('city').value=$('city').children.length-1;$('city').onchange();assert.equal($('coords').hidden,false);
  $('lat').value='93';$('lon').value='0';await $('styleSave').click();assert.equal(calls.filter(([u])=>u==='/api/style').length,1);
  $('lat').value='−40'.replace('−','-');$('lon').value='-3,53214';await $('styleSave').click();await tick();
  assert.deepEqual(calls.filter(([u])=>u==='/api/style').at(-1),['/api/style','4,1,0,300,77,1,-4000000,-353214']);
  $('enabled').checked=false;$('enabled').onchange();assert.equal($('cityBox').hidden,true);await $('styleSave').click();await tick();
  assert.equal(state.enabled,false);assert.equal($('viaBrowser').hidden,true);
  await $('clock').click();await tick();assert(calls.some(([u])=>u==='/api/clock'));
  assert.equal(logs.length,1);
  console.log('LAN: automatic connection, fallback privacy, saved city, coordinates, settings, clock action, weather off passed')
 }
 {
  const {$,calls,logs,fail,state}=setup('ap');await tick();
  assert.equal($('wifiBox').open,true);
  $('f2').click();await $('connect').click();assert.equal(state.sync,'phone');assert.equal($('f2')['aria-pressed'],'true');
  assert.equal(calls.filter(([u])=>u==='/api/time').length,1);assert.equal(logs.length,0);
  assert.equal($('viaBrowser').hidden,false);
  fail();await $('forecast').click();assert.equal(logs.length,1);assert(!calls.some(([u])=>u==='/api/forecast'));assert.match($('saveMsg').textContent,/мобільні/);
  $('scan').click();await tick();
  assert(calls.some(([u])=>u==='/api/networks'));assert($('wifiBox').open);
  $('ssid').value='example';$('pwd').value='mock-only';$('wifi').onsubmit({preventDefault(){}});await tick();
  assert(calls.some(([u])=>u==='/api/wifi'));assert.equal($('pwd').value,'');
  assert.equal($('viaBrowser').hidden,true);
  console.log('Direct: Wi-Fi priority, fallback time, draft preservation, no automatic forecast upload and no Internet handling passed');
 }
}
run().catch(e=>{console.error(e);process.exitCode=1});
