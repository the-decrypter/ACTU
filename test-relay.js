const vm=require("vm"),assert=require("assert");
let sent=[],recent=false;
const ctx={LockService:{getScriptLock:()=>({tryLock:()=>true,releaseLock(){}})},PropertiesService:{getScriptProperties:()=>({getProperty:()=>"private@example.org"})},CacheService:{getScriptCache:()=>({get:()=>recent,put(){recent=true}})},MailApp:{getRemainingDailyQuota:()=>5,sendEmail(...args){sent.push(args)}},HtmlService:{createHtmlOutput:html=>({setTitle:()=>html})}};
vm.runInNewContext(require('fs').readFileSync('relay.gs','utf8'),ctx);
assert(!ctx.doGet().includes("private@example.org"));
const msg="Evaluation request for a paid desktop tool";
assert(!ctx.submitRequest("bad",msg));assert(ctx.submitRequest("reply@example.org",msg));assert(!ctx.submitRequest("reply@example.org",msg));
assert.equal(sent.length,1);assert.equal(sent[0][0],"private@example.org"); console.log('Mock mail, destination privacy and cooldown OK');