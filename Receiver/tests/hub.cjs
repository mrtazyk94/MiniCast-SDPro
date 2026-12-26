const fs=require('fs'),vm=require('vm'),assert=require('assert/strict'),{webcrypto}=require('crypto');
const html=fs.readFileSync(__dirname+'/../web/index.html','utf8'),code=html.split('<script>')[1].split('</script>')[0];
const art=new Proxy({createLinearGradient:()=>({addColorStop(){}}),getImageData:()=>({data:new Uint8Array(240*240*4)})},{get:(o,k)=>o[k]||(()=>{})});
function element(tag){
 return {tag,style:{},value:'',children:[],elements:[],textContent:'',classList:{toggle(){},remove(){},add(){}},
 setAttribute(k,v){this[k]=String(v)},append(...el){this.children.push(...el)},replaceChildren(f){this.children=f?f.children:[]},click(){if(!this.disabled)return this.onclick()},getContext(){return art},before(){},scrollIntoView(){}}
}
const els=Object.fromEntries([...html.matchAll(/ id="([^"]+)"/g)].map(a=>[a[1],element(a[1])]));
const $=id=>els[id],calls=[];
let deny=false;
let pcLayouts=false,pcReply={layout:-1,game:-1},invalid=false,pcScrolls=0;
$('pcPanel').scrollIntoView=()=>pcScrolls++;
let state={mode:'auto',active:'0123456789abcdef',sources:[{id:'0123456789abcdef',kind:'pc',name:'Комп’ютер'},{id:'abc123abc123abcd',kind:'android',name:'Тестовий телефон'}]},ack=false;
function respond(status,data={}){return {ok:status===200,status,json:async()=>JSON.parse(JSON.stringify(data))}}
async function mock(url,req){
 calls.push([url,req.body]);
 if(url==='/api/info')return respond(200,{device:'MiniCast',side:240,sources:true,version:pcLayouts?'0.3.2':'0.3.1',pinRequired:false,mode:'lan',saved:true,brightness:65,...(pcLayouts?{pcLayouts:true}:{})});
 if(req.headers['X-MiniCast']!=='1'||req.headers['X-Pin']!==undefined||deny)return respond(403);
 if(url==='/api/pc'){
   assert.equal(req.method,'POST');assert(pcLayouts);
   if(invalid)return respond(200,{layout:-1,game:false});
   if(req.body!=='get'){
    assert.match(req.body,/^(-1|[0-4]),(-1|[01])$/);
    const [layout,game]=req.body.split(',').map(Number);pcReply={layout,game}
   }
   return respond(200,pcReply)
 }
 if(url==='/api/sources'&&req.body==='1')return respond(200,state);
 if(url==='/api/select'){
   if(req.body==='pause'){state.mode='pause';state.active=''}
   else if(req.body==='auto'){state.mode='auto';state.active=state.sources[0]?.id||''}
   else if(state.sources.find(s=>s.id===req.body)){state.mode='manual';state.active=req.body}
   else return respond(409);
   return respond(200,state)
 }
 if(url==='/api/source'){
   const [id,kind,name]=req.body.split('\n');
   if(!state.sources.find(s=>s.id===id))state.sources.push({id,kind,name});
   return respond(200,{allowed:state.active===id,mode:state.mode,active:state.active})
 }
 if(url==='/api/frame'){
   assert.equal(req.headers['X-Source'],state.active);assert.equal(req.body.length,115200);return respond(200)
 }
 throw Error(url)
}
const env=vm.createContext({crypto:webcrypto,window:{addEventListener(){}},location:{hostname:'192.168.4.1',protocol:'http:'},navigator:{},document:{addEventListener(){},getElementById:$,createElement:element,createDocumentFragment:()=>element('fragment')},fetch:mock,confirm:()=>ack,TextEncoder,AbortController,setTimeout,clearTimeout,clearInterval,setInterval(){},performance});
const tick=()=>new Promise(r=>setImmediate(r));
async function test(){
 vm.runInContext(code,env);await tick();
 assert.deepEqual(calls,[['/api/info',undefined],['/api/sources','1']]);assert.equal($('hub').hidden,false);
 assert.equal($('pin'),undefined);
 deny=true;await $('connect').click();assert($('hubModes').hidden);assert.equal($('pickList').children.length,0);
 deny=false;await $('connect').click();assert.equal($('hubModes').hidden,false);
 assert.equal($('pickList').children.length,2);
 const second=$('pickList').children[1];assert.equal(second.children[1].children[0].textContent,'Тестовий телефон');
 await second.click();assert.equal(state.mode,'manual');assert.equal(state.active,'abc123abc123abcd');assert.equal($('pickList').children[1]['aria-pressed'],'true');
 console.log('Automatic connection, HTTP rejection, refresh and manual selection passed');
 state.sources.pop();await $('reloadHub').click();assert.match($('hubMsg').textContent,/від’єдналося/);
 await $('stopPick').click();assert.equal(state.mode,'pause');await $('autoPick').click();assert.equal(state.mode,'auto');
 await $('send').click();assert(!calls.some(c=>c[0]==='/api/frame'));
 ack=true;await $('send').click();assert.equal(calls.filter(c=>c[0]==='/api/frame').length,1);
 console.log('Manual offline, pause, auto, cancel/accept single-shot passed');
 assert.equal($('pcPanel').hidden,true);assert.equal($('pcJump').hidden,true);
 assert(!calls.some(c=>c[0]==='/api/pc'));
 await tick();$('ip').oninput();pcLayouts=true;env.location.hash='#pcPanel';state.mode='pause';
 const start=calls.length;
 await $('connect').click();assert.equal(pcScrolls,1);assert.equal($('pcJump').hidden,false);
 assert.equal($('pcPanel').hidden,false);assert.equal($('pc0')['aria-pressed'],'true');
 assert.equal($('pcGame').value,'-1');assert.equal($('pcSave').disabled,true);
 const pcCalls=()=>calls.slice(start).filter(([path])=>path==='/api/pc').map(([,body])=>body);
 assert.deepEqual(pcCalls(),['get']);
 $('pc5').click();$('pcGame').value='0';$('pcGame').onchange();
 await $('reloadHub').click();await $('connect').click();
 assert.equal($('pc5')['aria-pressed'],'true');assert.equal($('pcGame').value,'0');
 assert.equal($('pcSave').disabled,false);assert.deepEqual(pcCalls(),['get']);
 await $('pcReload').click();assert.equal($('pc0')['aria-pressed'],'true');
 assert.equal($('pcGame').value,'-1');assert.equal($('pcSave').disabled,true);
 $('pc3').click();invalid=true;await $('pcSave').click();invalid=false;
 assert.equal($('pcSave').disabled,false);assert.equal($('pc3')['aria-pressed'],'true');
 assert.match($('pcMsg').textContent,/не підтвердив/);
 deny=true;await $('pcSave').click();deny=false;assert.equal($('pcSave').disabled,false);
 for(const layout of [0,1,2,3,4,-1])for(const game of [1,0,-1]){
   $('pc'+(layout+1)).click();$('pcGame').value=String(game);$('pcGame').onchange();
   assert.equal($('pcSave').disabled,false);await $('pcSave').click();
   assert.equal($('pcSave').disabled,true);assert.deepEqual(pcReply,{layout,game});
   assert.equal(pcCalls().at(-1),layout+','+game);
 }
 pcReply={layout:4,game:0};await $('pcReload').click();assert.equal($('pc5')['aria-pressed'],'true');
 assert.equal($('pcGame').value,'0');assert.equal(state.mode,'pause');
 assert(!calls.slice(start).some(([p])=>p!=='/api/info'&&p!=='/api/sources'&&p!=='/api/pc'));
 $('ip').oninput();assert.equal($('pcPanel').hidden,true);assert.equal($('pcJump').hidden,true);
 console.log('PC presets: capability gating, deep link, 18 combinations, refresh, reset, rejection, no side effects passed');
}
test().catch(e=>{console.error(e);process.exitCode=1});
