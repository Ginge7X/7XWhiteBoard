chrome.runtime.sendMessage({target:"status"}).then(result=>{
  document.querySelector("p").textContent=(result.ok?"已连接 · ":"")+result.message;
}).catch(()=>document.querySelector("p").textContent="请重载插件后重试");
