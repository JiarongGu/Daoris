/* 示例浏览器里能去的几个页面，全部写在这里。地址只是名字，不会真的连出去。 */

const shell = (title: string, body: string, script = "") => `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width">
<title>${title}</title>
<style>
  * { box-sizing: border-box; }
  body { margin: 0; background: #fbfaf6; color: #2b2a26; font: 15px/1.6 system-ui, "Microsoft YaHei", sans-serif; }
  header { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 20px; padding: 16px 28px; border-bottom: 1px solid #e8e3d6; background: #fff; }
  header strong { margin-right: auto; font-size: 1.1em; } header a { color: #6c685e; text-decoration: none; } header a:hover { color: #2b2a26; }
  main { max-width: 860px; margin: 0 auto; padding: 32px 28px 60px; }
  h1 { margin: 0 0 8px; font-size: 1.9em; line-height: 1.25; } .lead { margin: 0 0 26px; color: #6c685e; }
  .goods { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 16px; }
  article { overflow: hidden; border: 1px solid #ebe6da; border-radius: 14px; background: #fff; }
  article i { display: block; height: 96px; background: linear-gradient(140deg, var(--a), var(--b)); }
  article div { padding: 12px 15px 15px; } article h2 { margin: 0; font-size: 1em; } article p { margin: 2px 0 10px; color: #7d796e; font-size: .9em; }
  button { padding: 8px 15px; border: 0; border-radius: 9px; background: #4f7a5b; color: #fff; font: inherit; cursor: pointer; } button.plain { background: #ece8dd; color: #2b2a26; }
  form { display: grid; gap: 12px; max-width: 420px; margin-top: 26px; padding: 20px; border: 1px solid #ebe6da; border-radius: 14px; background: #fff; }
  label { display: grid; gap: 4px; color: #6c685e; font-size: .9em; } input { padding: 9px 12px; border: 1px solid #ddd8cb; border-radius: 9px; font: inherit; }
  table { width: 100%; border-collapse: collapse; background: #fff; } td, th { padding: 11px 14px; border-bottom: 1px solid #ebe6da; text-align: start; } th { color: #7d796e; font-weight: 500; }
  .row { display: flex; flex-wrap: wrap; gap: 10px; margin-top: 26px; } .note { padding: 13px 16px; border-radius: 11px; background: #e7f0e7; }
</style>
</head>
<body>
${body}
${script ? `<script>\n${script}\n</script>\n` : ""}</body>
</html>
`;

export const home = "http://localhost:5173/";
export const orders = "http://localhost:5173/orders";
export const supplies = "https://supplies.example/tea";

export interface Basket { added: boolean; name: string; sent: boolean; paid: boolean }
export const emptyBasket: Basket = { added: false, name: "", sent: false, paid: false };

const nav = `<header><strong>山下小店</strong><a href="/">首页</a><a href="/orders">订单</a><a href="https://supplies.example/tea">进货</a></header>`;

const pages: Readonly<Record<string, (basket: Basket) => string>> = {
  [home]: () => shell("山下小店", `${nav}
<main>
  <h1>今天有新茶</h1>
  <p class="lead">上午十点开门，下雨天也开。</p>
  <div class="goods">
    <article aria-label="龙井茶"><i style="--a:#a9c19a;--b:#5e8a63"></i><div><h2>龙井茶</h2><p>明前，五十克</p><button type="button">放进篮子</button></div></article>
    <article aria-label="桂花糕"><i style="--a:#f0d9a2;--b:#d29a45"></i><div><h2>桂花糕</h2><p>当天现做，六块</p><button type="button">放进篮子</button></div></article>
    <article aria-label="竹编杯垫"><i style="--a:#e0cfae;--b:#a98455"></i><div><h2>竹编杯垫</h2><p>四只一套</p><button type="button">放进篮子</button></div></article>
  </div>
  <div class="row"><button class="plain" type="button" id="stock">查库存</button><button class="plain" type="button" id="crash">算运费</button></div>
</main>`, `let count = 0;
document.querySelectorAll("article button").forEach((button) => button.addEventListener("click", () => { count += 1; button.textContent = "已放进"; console.log("篮子里有", count, "件"); }));
document.querySelector("#stock").addEventListener("click", () => { console.warn("库存接口没有接上，用的是写在页面里的数字", { tea: 12, cake: 0 }); });
document.querySelector("#crash").addEventListener("click", () => { const city = undefined; console.log(city.distance); });
console.info("页面准备好了");`),
  [orders]: () => shell("订单 · 山下小店", `${nav}
<main>
  <h1>最近的订单</h1>
  <p class="lead">三单，都已经送到。</p>
  <table><thead><tr><th>单号</th><th>东西</th><th>送到</th></tr></thead><tbody>
    <tr><td>0312</td><td>龙井茶 两包</td><td>周二</td></tr><tr><td>0311</td><td>桂花糕 一盒</td><td>周一</td></tr><tr><td>0308</td><td>竹编杯垫 一套</td><td>上周六</td></tr>
  </tbody></table>
</main>`),
  [supplies]: (basket) => shell("茶叶进货", `<header><strong>茶叶进货</strong><a href="http://localhost:5173/">回小店</a></header>
<main>
  <h1>龙井茶，五百克</h1>
  <p class="lead">一次五百克起，三天内送到。每份 86 元。</p>
  <button type="button" id="add" aria-label="加入按钮">${basket.added ? "已加入一份" : "加入一份"}</button>
  <form aria-label="收货信息">
    <label>收货人<input id="name" value="${basket.name}" placeholder="名字"></label>
    <label>地址<input value="${basket.name ? "山下路 12 号" : ""}" placeholder="送到哪里"></label>
    <button type="submit" id="submit" aria-label="提交按钮">提交订单</button>
  </form>
  ${basket.paid ? '<p class="note" id="result">付好了，三天内送到。</p>' : basket.sent ? '<p class="note" id="result">订单收到了，等待付款 86 元。</p>' : ""}
</main>`, `document.querySelector("form").addEventListener("submit", (event) => event.preventDefault());`),
};

const plain = (title: string, text: string) => shell(title, `<main><h1>${title}</h1><p class="lead">${text}</p></main>`);

export function pageAt(address: string, serving: boolean, basket: Basket): { html: string; found: boolean } {
  if (address === "about:blank") return { html: plain("新标签页", "在上面的地址栏里挑一个页面。"), found: true };
  if (address.startsWith("http://localhost:5173") && !serving) return { html: plain("连不上本机的预览", "预览服务没有开。到下面的“服务”里启动它。"), found: false };
  const page = pages[address];
  return page ? { html: page(basket), found: true } : { html: plain("示例里没有这个页面", "这里只有几个写好的本地页面，不会连到外面。"), found: false };
}

export const known = [
  { id: "home", title: "山下小店", address: home }, { id: "orders", title: "订单 · 山下小店", address: orders }, { id: "supplies", title: "茶叶进货（本地假页面）", address: supplies },
] as const;
