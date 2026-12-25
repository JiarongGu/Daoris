/*
  预览页里的一小段脚本，负责把页面里发生的事告诉外面：报错、控制台、选中的文字、点中的元素、批注跟踪的位置。
  页面放在没有同源权限的沙箱里，外面读不到它，只能靠消息往来；token 用来认出是自己那一页。
  写成纯字符串，是因为它要原样放进别的文档里，不能经过打包改写。
*/
const script = String.raw`(function(){
  var T=__TOKEN__, D=document, W=window, H=__HOST__, picking=false, marks={}, accent="#ae4f2c", box=null, last="";
  function send(type,data){ data=data||{}; data.daoris=T; data.type=type; H.postMessage(data,"*"); }
  function cut(s,n){ s=String(s); return s.length>n?s.slice(0,n)+"…":s; }
  function show(v){ if(typeof v==="string")return v; if(v instanceof Error)return v.stack||v.message; try{ var j=JSON.stringify(v); return j===undefined?String(v):j; }catch(e){ return String(v); } }
  ["log","info","warn","error","debug"].forEach(function(level){
    var own=console[level]; console[level]=function(){ send("console",{level:level==="debug"?"log":level,text:cut([].map.call(arguments,show).join(" "),4000)}); return own.apply(console,arguments); };
  });
  W.addEventListener("error",function(e){ if(e.message) send("error",{message:cut(e.message,600),line:e.lineno||0,stack:e.error&&e.error.stack?cut(e.error.stack,4000):""}); });
  W.addEventListener("unhandledrejection",function(e){ var r=e.reason; send("error",{message:cut(r&&r.message||show(r),600),stack:r&&r.stack?cut(r.stack,4000):""}); });
  D.addEventListener("securitypolicyviolation",function(e){ send("blocked",{address:cut(e.blockedURI||"",300),rule:e.effectiveDirective||""}); });
  var calls={}, turn=0;
  W.hostApp={call:function(name,input){ return new Promise(function(ok,no){ var id=++turn; calls[id]=[ok,no]; try{ send("call",{id:id,name:String(name),input:input}); }catch(e){ delete calls[id]; no(e); } }); }};
  function path(el){
    var parts=[];
    while(el&&el.nodeType===1&&el!==D.documentElement){
      if(el.id){ parts.unshift("#"+CSS.escape(el.id)); break; }
      var tag=el.localName; if(tag==="body"){ parts.unshift("body"); break; }
      var n=1, s=el; while((s=s.previousElementSibling)) if(s.localName===tag) n++;
      parts.unshift(tag+":nth-of-type("+n+")"); el=el.parentElement;
    }
    return parts.join(" > ");
  }
  function rect(r){ return {left:r.left,top:r.top,width:r.width,height:r.height}; }
  var names=__NAMES__;
  function name(el){ return el.getAttribute("data-name")||el.getAttribute("aria-label")||names[el.localName]||el.localName; }
  function facts(el){
    var c=getComputedStyle(el), r=el.getBoundingClientRect(), up=[], p=el;
    while(p&&p!==D.documentElement&&up.length<6){ up.unshift({label:name(p),locator:path(p)}); p=p.parentElement; }
    var styles={}; ["color","background-color","font-size","font-weight","line-height","padding","margin","border-radius","display","gap"].forEach(function(k){ styles[k]=c.getPropertyValue(k); });
    return {tag:el.localName,id:el.id||"",classes:[].slice.call(el.classList,0,8),width:Math.round(r.width),height:Math.round(r.height),role:el.getAttribute("role")||"",styles:styles,path:up};
  }
  function describe(el){ return {label:name(el),locator:path(el),text:cut((el.innerText||el.alt||"").trim().replace(/\s+/g," "),400),rect:rect(el.getBoundingClientRect()),facts:facts(el)}; }
  function outline(el){
    if(!box){ box=D.createElement("div"); box.setAttribute("data-daoris-outline",""); box.style.cssText="position:fixed;z-index:2147483647;pointer-events:none;border-radius:4px;transition:all 90ms ease-out"; D.documentElement.appendChild(box); }
    if(!el){ box.style.display="none"; return; }
    var r=el.getBoundingClientRect(); box.style.display="block"; box.style.outline="2px solid "+accent; box.style.background="color-mix(in srgb, "+accent+" 10%, transparent)";
    box.style.left=r.left+"px"; box.style.top=r.top+"px"; box.style.width=r.width+"px"; box.style.height=r.height+"px";
  }
  function real(e){ var el=e.target; return el&&el.nodeType===1&&el!==D.documentElement?el:null; }
  D.addEventListener("pointermove",function(e){ if(picking) outline(real(e)); },true);
  D.addEventListener("pointerleave",function(){ if(picking) outline(null); });
  ["pointerdown","mousedown","pointerup","mouseup"].forEach(function(k){ D.addEventListener(k,function(e){ if(picking){ e.preventDefault(); e.stopImmediatePropagation(); } },true); });
  D.addEventListener("click",function(e){
    var el=real(e);
    if(picking){ e.preventDefault(); e.stopImmediatePropagation(); if(el) send("pick",describe(el)); return; }
    var a=el&&el.closest("a[href]"); if(!a) return; var h=a.getAttribute("href");
    if(h.charAt(0)==="#") return;
    e.preventDefault(); send("link",{address:cut(a.href,2000)});
  },true);
  D.addEventListener("keydown",function(e){ if(e.key==="Escape"){ if(picking) e.preventDefault(); send("escape"); } },true);
  function selection(){
    var s=D.getSelection(), t=s?s.toString().trim():""; if(!s||s.isCollapsed||!t||!s.rangeCount){ if(last){ last=""; send("select",{}); } return; }
    var g=s.getRangeAt(0), n=g.commonAncestorContainer, el=n.nodeType===1?n:n.parentElement; last=t;
    send("select",{text:cut(t,4000),rect:rect(g.getBoundingClientRect()),label:name(el),locator:path(el)});
  }
  D.addEventListener("pointerup",function(){ if(!picking) setTimeout(selection); });
  D.addEventListener("keyup",function(e){ if(e.shiftKey||e.key==="Shift") selection(); });
  D.addEventListener("selectionchange",function(){ var s=D.getSelection(); if(last&&(!s||s.isCollapsed)){ last=""; send("select",{}); } });
  var due=0;
  function report(){ due=0; var out={}, any=false; for(var id in marks){ any=true; var el=null; try{ el=D.querySelector(marks[id]); }catch(e){} out[id]=el?rect(el.getBoundingClientRect()):null; } if(any) send("rects",{rects:out,width:W.innerWidth,height:W.innerHeight}); }
  function later(){ if(!due) due=requestAnimationFrame(report); }
  W.addEventListener("scroll",function(){ later(); if(picking) outline(null); if(last){ last=""; send("select",{}); } },true); W.addEventListener("resize",later);
  W.addEventListener("message",function(e){
    var m=e.data; if(e.source!==H||!m||m.daoris!==T) return;
    if(m.type==="pick"){ picking=!!m.on; D.documentElement.style.cursor=picking?"crosshair":""; if(m.accent) accent=m.accent; if(!picking) outline(null); }
    else if(m.type==="track"){ marks=m.marks||{}; later(); }
    else if(m.type==="vars"){ for(var k in m.values) D.documentElement.style.setProperty(k,m.values[k]); later(); }
    else if(m.type==="reveal"){ var el=null; try{ el=D.querySelector(m.locator); }catch(x){} if(el){ el.scrollIntoView({block:"center",behavior:m.calm?"auto":"smooth"}); outline(el); setTimeout(function(){ if(!picking) outline(null); },1400); } }
    else if(m.type==="answer"){ var c=calls[m.id]; if(c){ delete calls[m.id]; if(m.problem) c[1](new Error(m.problem)); else c[0](m.value); } }
    else if(m.type==="deselect"){ var s=D.getSelection(); if(s) s.removeAllRanges(); last=""; }
  });
  function ready(){ send("ready",{title:cut(D.title,200)}); if(W.ResizeObserver) new ResizeObserver(function(){ later(); send("height",{height:D.documentElement.scrollHeight}); }).observe(D.documentElement); new MutationObserver(later).observe(D.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:["class","style","hidden","open"]}); }
  if(D.readyState==="loading") D.addEventListener("DOMContentLoaded",ready); else ready();
})();`;

const inline = (value: unknown) => JSON.stringify(value).replace(/</gu, "\\u003c");
/* 并成一行，页面自己的行号才不会被推后。 */
const compact = script.replace(/\n\s*/gu, " ");

const fill = (token: string, names: Readonly<Record<string, string>>, host: string) =>
  compact.replace("__TOKEN__", () => inline(token)).replace("__NAMES__", () => inline(names)).replace("__HOST__", () => host);

/**
 * 自己起的预览服务可以把它放进页面，得到和 html 预览一样的点选、报错与批注跟踪。
 * names 是标签名对应的叫法，例如 { h1: "大标题" }。
 * 页面里由此多出 window.hostApp.call(name, input)，向应用要一件事，得到 Promise。
 */
export const previewBridge = (token: string, names: Readonly<Record<string, string>> = {}): string => fill(token, names, "W.parent");

/** 默认策略：只许页面自带的脚本和样式，图片字体只收内嵌的，不许对外请求，也不许自己跳去别处。 */
export const localOnlyPolicy = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data: blob:; media-src data: blob:; font-src data:; form-action 'none'; base-uri 'none'";

const attribute = (text: string) => text.replace(/&/gu, "&amp;").replace(/"/gu, "&quot;");
const escaped = (text: string) => attribute(text).replace(/</gu, "&lt;");
const meta = (policy: string) => `<meta http-equiv="Content-Security-Policy" content="${attribute(policy)}">`;

/** 策略里某一项的取值；自己没写就依次看后面几项。 */
function rule(policy: string, ...names: string[]): string | undefined {
  const all = new Map<string, string>();
  for (const part of policy.split(";")) {
    const [name = "", ...values] = part.trim().split(/\s+/u);
    if (name && !all.has(name.toLowerCase())) all.set(name.toLowerCase(), values.join(" ") || "'none'");
  }
  return names.map((name) => all.get(name)).find((value) => value !== undefined);
}

/** 壳自己要说的话。 */
export interface ShellWords {
  strayed: string;
  back: string;
}

export interface PreviewPage {
  html: string;
  /** 外面套了一层壳，真正的页面是壳里的那个框。 */
  nested: boolean;
}

/**
 * 把策略和脚本放到页面最前面，早于页面自己的任何脚本，又不把文档推进怪异模式。
 *
 * 页面自己的策略管得住请求，管不住它把自己跳去别处，而地址里是可以带上数据的。
 * 一个框能跳去哪里由外层文档的 frame-src 说了算，所以外面再套一层只有这条规则的壳；壳在页面够不着的地方，它改不掉。
 */
export function assemblePreview(html: string, token: string, policy: string | false, sandbox: string, title: string, words: ShellWords, names: Readonly<Record<string, string>> = {}): PreviewPage {
  const frames = policy ? rule(policy, "frame-src", "child-src", "default-src") : undefined;
  const nested = frames !== undefined;
  // 点对点连接不归策略管。既然一处都不许连，就把它也拿走。
  const alone = policy && rule(policy, "connect-src", "default-src") === "'none'" ? `["RTCPeerConnection","webkitRTCPeerConnection"].forEach(function(k){ delete window[k]; });` : "";
  // 表单一处都不许交，又没有自己处理提交的，就地拦住；放它走的话，整页会换成浏览器的错误页。
  const still = policy && rule(policy, "form-action") === "'none'" ? `window.addEventListener("submit",function(e){ if(e.defaultPrevented) return; e.preventDefault(); __H__.postMessage({daoris:${inline(token)},type:"blocked",address:String(e.target.action||"").slice(0,300),rule:"form-action"},"*"); });`.replace("__H__", nested ? "parent.parent" : "parent") : "";
  const extra = `${policy ? meta(policy) : ""}<script>${alone}${still}${fill(token, names, nested ? "W.parent.parent" : "W.parent")}</script>`;
  const head = /<head(?:\s[^>]*)?>/iu.exec(html) ?? /^\s*<!doctype[^>]*>/iu.exec(html);
  const at = head ? head.index + head[0].length : 0;
  const page = head ? html.slice(0, at) + extra + html.slice(at) : `<!doctype html>${extra}${html}`;
  if (!nested) return { html: page, nested };
  const report = `document.addEventListener("securitypolicyviolation",function(e){
    var address=String(e.blockedURI||"").slice(0,300); parent.postMessage({daoris:${inline(token)},type:"blocked",address:address,rule:e.effectiveDirective||""},"*");
    var frame=document.querySelector("iframe"), note=document.querySelector("main"); if(!frame||!note) return;
    note.querySelector("small").textContent=address; note.hidden=false; frame.hidden=true;
    note.querySelector("button").onclick=function(){ var again=frame.cloneNode(true); again.hidden=false; frame.replaceWith(again); note.hidden=true; again.focus(); };
  });`.replace(/\n\s*/gu, " ");
  const look = "html,body{height:100%;margin:0;overflow:hidden}iframe{display:block;width:100%;height:100%;border:0}[hidden]{display:none!important}"
    + "main{display:grid;place-content:center;justify-items:center;gap:8px;height:100%;padding:24px;box-sizing:border-box;color:#2b2a26;font:14px/1.6 system-ui,'Microsoft YaHei UI','PingFang SC',sans-serif;text-align:center}"
    + "p{margin:0}small{max-width:100%;color:#6c685e;overflow-wrap:anywhere}small:empty{display:none}button{margin-top:8px;padding:6px 14px;border:1px solid #d9d5ca;border-radius:8px;background:#fff;color:inherit;cursor:pointer;font:inherit}button:hover{background:#f5f3ee}button:focus-visible{outline:2px solid #ae4f2c;outline-offset:2px}";
  return {
    nested,
    html: `<!doctype html><html><head><meta charset="utf-8">${meta(`frame-src ${frames}`)}<style>${look}</style><script>${report}</script></head>`
      + `<body><main role="alert" hidden><p>${escaped(words.strayed)}</p><small></small><button type="button">${escaped(words.back)}</button></main>`
      + `<iframe title="${attribute(title)}" sandbox="${attribute(sandbox)}" referrerpolicy="no-referrer" srcdoc="${attribute(page)}"></iframe></body></html>`,
  };
}
