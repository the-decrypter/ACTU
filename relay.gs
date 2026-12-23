// Google Apps Script web app. Set INBOX under Script properties. Deploy as owner.
// Never put the destination in the page or in the desktop installer.
function doGet() {
  return HtmlService.createHtmlOutput(`<!doctype html>
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <style>body{font:16px/1.5 system-ui;margin:48px auto;max-width:540px;padding:16px;color:#23201c}label{display:block;margin-top:18px}input,textarea,button{box-sizing:border-box;width:100%;padding:12px;font:inherit;border:1px solid #bbb}button{background:#963909;color:white;margin-top:20px}</style>
  <h1>Commercial use request</h1>
  <p>Free review by the LMT maintainer. Sending a request does not grant permission. Your reply address and description will be emailed for review. Leave out sensitive data and model weights.</p>
  <form id="request"><label>Reply email<input required type="email" maxlength="250" id="address"></label>
  <label>Model, base license and intended use<textarea required minlength="20" maxlength="2500" rows="7" id="details"></textarea></label>
  <button>Send request</button></form><p role="status" id="result"></p>
  <script>
  const form=document.querySelector('form'),button=document.querySelector('button'),statusLine=document.getElementById('result');
  form.onsubmit=function(event){
    event.preventDefault();button.disabled=true;statusLine.textContent="Sending…";
    function failed(){statusLine.textContent="Delivery could not be confirmed. Try again later.";button.disabled=false;}
    google.script.run.withFailureHandler(failed).withSuccessHandler(function(sent){
      if(!sent)return failed();
      form.hidden=true;statusLine.textContent="Request sent for review. Wait for written approval.";
    }).submitRequest(document.getElementById('address').value,document.getElementById('details').value);
  };
  </script>`).setTitle('LMT permission request');
}
function submitRequest(address,details) {
  if(typeof address!=="string" || typeof details!=="string" ||
     address.length>250 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(address) ||
     details.trim().length<20 || details.length>2500) return false;
  const lock=LockService.getScriptLock();
  if(!lock.tryLock(1500))return false;
  try{
    const inbox=PropertiesService.getScriptProperties().getProperty('INBOX');
    const cache=CacheService.getScriptCache();
    if(!inbox || cache.get("cooldown") || MailApp.getRemainingDailyQuota()<2)return false;
    MailApp.sendEmail(inbox,"LMT commercial use request","Unverified contact: "+address+"\n\n"+details);
    cache.put("cooldown","1",60);
    return true;
  }catch(e){return false;}finally{lock.releaseLock();}
}