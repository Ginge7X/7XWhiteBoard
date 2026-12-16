(() => {
  let gesture, panel, buttons, closeTimer, suppressUntil = 0;
  const listen = (type,fn) => window.addEventListener(type,fn,true);
  const inside = (x,y,r) => x>=r.left && x<=r.right && y>=r.top && y<=r.bottom;
  function imageAt(x,y) {
    const layers = document.elementsFromPoint(x,y);
    const image = layers.find(el=>el instanceof HTMLImageElement && (el.currentSrc || el.src));
    if (image) return {src:image.currentSrc || image.src, title:image.alt || document.title};
    for (const el of layers.slice(0,6)) {
      const bg = getComputedStyle(el).backgroundImage.match(/^url\(["']?(.+?)["']?\)$/);
      if (bg) return {src:bg[1],title:document.title};
    }
  }
  function dismiss() {
    clearTimeout(closeTimer);
    panel?.remove();
    panel = buttons = gesture = null;
  }
  function surface(x,y) {
    dismissPanel();
    panel = document.createElement("div");
    const left=Math.max(4, Math.min(innerWidth-266,x-130));
    const top=Math.max(4, y+106<innerHeight ? y+14 : y-104);
    panel.style.cssText = "all:initial!important;position:fixed!important;z-index:2147483647!important;left:"+left+"px!important;top:"+top+"px!important;pointer-events:auto!important";
    const root=panel.attachShadow({mode:"closed"});
    root.innerHTML=`<style>
      section{width:238px;padding:11px;border-radius:14px;background:#202329;color:#f5f8ff;
        box-shadow:0 10px 36px #0007,0 0 0 1px #ffffff30;font:13px/1.4 "Microsoft YaHei UI",sans-serif;user-select:none}
      b{color:#77deea;margin-right:8px} small{color:#bdc6d6} div{display:flex;gap:7px;margin-top:9px}
      button{border:1px solid #ffffff20;background:#303641;color:inherit;border-radius:8px;flex:1;cursor:pointer;
        font:600 13px/36px "Microsoft YaHei UI",sans-serif;padding:0}
      button.hot,button:hover{background:#306ec6;border-color:#89caff}
      </style><section><b>7X</b><small>滑到目标松开 · Esc 取消</small><div>
      <button>＋ 存到素材库</button><button>▦ 当前白板</button></div></section>`;
    document.documentElement.append(panel);
    panel.rootView = root;
    return root;
  }
  function dismissPanel(){ clearTimeout(closeTimer); panel?.remove(); panel=buttons=null; }
  function show(g,x,y){
    const root=surface(x,y);
    buttons=[...root.querySelectorAll("button")];
    buttons.forEach((button,i)=>button.onclick=e=>{if(e.isTrusted) save(g,i);});
  }
  function hit(x,y) {
    return buttons?.findIndex(b=>inside(x,y,b.getBoundingClientRect())) ?? -1;
  }
  async function save(g,index) {
    if (!buttons) return;
    const current=panel;
    gesture=buttons=null;
    const box=current.rootView.querySelector("section");
    box.textContent="7X　正在采集…";
    try {
      let src=g.src;
      if(src.startsWith("blob:")){
        const blob=await (await fetch(src)).blob();
        if(blob.size>24*1024*1024) throw Error("图片超过 24 MB");
        src=await new Promise((resolve,reject)=>{
          const reader=new FileReader();
          reader.onload=()=>resolve(reader.result); reader.onerror=()=>reject(Error("无法读取图片"));
          reader.readAsDataURL(blob);
        });
      }
      const result=await chrome.runtime.sendMessage({target:index?"board":"library",src,title:g.title.slice(0,120)});
      box.textContent=(result.ok?"✓ ":"! ")+result.message;
    } catch(e){box.textContent=e.message || "采集失败，请刷新网页后重试";}
    if(panel===current) closeTimer=setTimeout(dismiss,3200);
  }
  listen("pointerdown",e=>{
    if(panel && e.composedPath().includes(panel)) return;
    dismiss();
    if(!e.isTrusted || e.pointerType!=="mouse" || e.button!==0 || e.altKey || e.ctrlKey || e.shiftKey) return;
    const data=imageAt(e.clientX,e.clientY);
    if(data) gesture={...data,x:e.clientX,y:e.clientY,time:performance.now(),id:e.pointerId};
  });
  listen("dragstart",e=>{
    if(!gesture) return;
    if(performance.now()-gesture.time<260 && !buttons){gesture=null;return;}
    e.preventDefault(); e.stopImmediatePropagation();
  });
  listen("pointermove",e=>{
    const g=gesture;
    if(!g || !e.isTrusted || g.id!==e.pointerId) return;
    if(!(e.buttons&1)){dismiss();return;}
    const x=e.clientX,y=e.clientY;
    if(!buttons){
      if(Math.hypot(x-g.x,y-g.y)<9) return;
      if(performance.now()-g.time<260){gesture=null;return;}
      show(g,x,y);
    }
    const index=hit(x,y);
    buttons.forEach((b,i)=>b.classList.toggle("hot",i===index));
    e.stopImmediatePropagation();
  });
  listen("pointerup",e=>{
    if(!gesture || !e.isTrusted || e.pointerId!==gesture.id) return;
    const g=gesture; gesture=null;
    if(!buttons) return;
    e.preventDefault(); e.stopImmediatePropagation();
    suppressUntil=performance.now()+450;
    const index=hit(e.clientX,e.clientY);
    if(index>=0) save(g,index);
    else closeTimer=setTimeout(dismiss,5000);
  });
  listen("click",e=>{
    if(e.isTrusted && performance.now()<suppressUntil && !e.composedPath().includes(panel)){
      e.preventDefault();e.stopImmediatePropagation();
    }
  });
  listen("keydown",e=>{if(e.key==="Escape") dismiss();});
  listen("pointercancel",dismiss);
  listen("blur",dismiss);
})();
