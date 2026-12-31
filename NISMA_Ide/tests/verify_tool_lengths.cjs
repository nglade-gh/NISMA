const fs = require('fs'), vm = require('vm'), assert = require('node:assert/strict');
const path = require('path');
const app = fs.readFileSync(process.argv[2], 'utf8');
const range = (a,b) => app.slice(app.indexOf(a), app.indexOf(b,app.indexOf(a)));
const ctx = {revision:0,recordEvent:()=>{},assistantHistory:[],assistantStatus:null,appendAssistantBubble:(kind,text)=>{ctx.label=text}, executeAssistantTool:async()=>ctx.raw};
vm.runInNewContext(range('var assistantToolRoundLimit', 'function assistantJson') +
                   range('function assistantToolDisplay','function drainAssistantSteer'), ctx);
const build = async (raw,i) => {
  ctx.raw=raw;
  const call={id:'test'+i,name:'read_file',arguments:'{"name":"exemple.txt"}'};
  const [result]=await ctx.executeAssistantTools([call]);
  ctx.assistantHistory.push({role:'assistant',content:'',toolCalls:[call]}, {role:'tool',content:result.content,toolCallId:call.id,name:call.name});
  return result.content;
};
(async()=>{
  const question={role:'user',content:'test local'};
  function jsonOfLength(n){return JSON.stringify({content:'a'.repeat(n-14)})}
  for(const n of [19999,20000,20001,60000]){
    ctx.assistantHistory=[question];
    const raw=jsonOfLength(n);
    const out=await build(raw,1);
    console.log(n,'=>',out.length);
    assert.equal(raw.length,n);
    assert.equal(out.length,Math.min(n,20000));
    if(n<=20000)assert.equal(out,raw);
    else {assert(out.endsWith('\n[tronqué]')); assert(ctx.label.includes('résultat tronqué'))}
  }
  ctx.assistantHistory=[question];
  let unicode=await build('x'.repeat(19989)+'🚀'+'a'.repeat(200),0);
  assert(!/[\ud800-\udbff]$/.test(unicode.split('\n')[0]));
  for(let i=1;i<8;i++)await build(jsonOfLength(31500),i);
  const original=JSON.stringify(ctx.assistantHistory);
  const messages=ctx.assistantMessagesForRequest();
  const total=messages.reduce((n,m)=>n+m.content.length+(m.toolCalls?.[0].arguments.length||0),0);
  assert(total<=120000);
  assert.equal(messages.length,17);
  assert.equal(messages.at(-1).content.length,20000);
  assert.equal(original,JSON.stringify(ctx.assistantHistory));
  assert.equal(messages[2].content.trim(),'[tronqué]');
  console.log('8 outils, historique intact, UTF-16 OK, total',total);
  fs.writeFileSync(path.join(__dirname,'mock.json'),JSON.stringify({messages}));
})().catch(err=>{console.error(err);process.exit(1)});
