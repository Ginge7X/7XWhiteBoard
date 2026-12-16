const host = "com.ginge7x.whiteboard";
const limit = 24 * 1024 * 1024;

async function readImage(src) {
  const url = new URL(src);
  if (!["http:", "https:", "data:"].includes(url.protocol)) throw Error("无法读取此图片地址");
  const response = await fetch(url, { credentials: "omit", signal: AbortSignal.timeout(18000) });
  if (!response.ok) throw Error("网站拒绝下载，请打开原图后重试");
  if (Number(response.headers.get("content-length")) > limit) throw Error("图片超过 24 MB");
  const reader = response.body.getReader();
  const chunks = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.length;
    if (size > limit) { await reader.cancel(); throw Error("图片超过 24 MB"); }
    chunks.push(value);
  }
  const bytes = new Uint8Array(await new Blob(chunks).arrayBuffer());
  const parts = [];
  // Multiples of three prevent padding within the base64 stream.
  for (let i = 0; i < size; i += 24576)
    parts.push(btoa(String.fromCharCode(...bytes.subarray(i, i + 24576))));
  return parts.join("");
}

async function collect(request, sender) {
  if (sender.id !== chrome.runtime.id) throw Error("来源不明");
  let message = { target: "status" };
  if (request.target !== "status") {
    if (!sender.tab || !["library","board"].includes(request.target)) throw Error("无效操作");
    const page = new URL(sender.url);
    if (!["https:","http:"].includes(page.protocol)) throw Error("请在普通网页上操作");
    message = { target: request.target, title: request.title, page: page.origin + page.pathname,
      data: await readImage(request.src) };
  }
  try { return await chrome.runtime.sendNativeMessage(host, message); }
  catch { throw Error("请打开 7X 桌面版，点击左下方「浏览器采集」连接"); }
}

chrome.runtime.onMessage.addListener((request,sender,reply)=>{
  collect(request,sender).then(reply, error=>reply({ok:false,message:error.message}));
  return true;
});
