import { diffText, type FileChange } from "../../developer/index.ts";
import type { Artifact, ArtifactVersion, ContentTarget, Control, ControlValues, RevisionRequest } from "../index.ts";

/* 示例里的产物。全部是写在这里的本地内容，页面不请求任何网络资源。 */

const hour = 3_600_000;
export const today = Date.now();
export const ago = (hours: number) => today - hours * hour;

export const me = { name: "林夏", kind: "person" } as const;
export const helper = { name: "助手", kind: "agent" } as const;

export interface Block { role: "title" | "heading" | "text"; text: string }
export interface Content { html?: string; blocks?: readonly Block[] }
export interface Stored {
  artifact: Artifact;
  contents: Readonly<Record<string, Content>>;
  controls?: readonly Control[];
}

/* ---- 徒步计划：能点能算的小网页 ---- */

const stops = [["龙井村", 0, "集合，补水"], ["十里琅珰", 3.2, "一路石阶，慢慢走"], ["五云山", 2.6, "山顶有几棵老银杏"], ["云栖竹径", 3.4, "午饭，歇四十分钟"], ["梅家坞", 2.1, "喝茶，坐车回城"]] as const;

function hike(level: 1 | 2 | 3): string {
  const rows = stops.map(([name, far, note], at) => `      <li>
        <label><input type="checkbox" data-far="${far}"><span class="dot">${at + 1}</span>
          <span class="what"><b>${name}</b><small>${note}</small></span>
          <span class="far">${at === 0 ? "起点" : `${far} 公里`}</span></label>
      </li>`).join("\n");
  return `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>周末徒步计划</title>
<style>
  :root { --accent: ${level === 1 ? "#5b7a8c" : "#4f7a5b"}; --text: 16px; --round: 14px; --gap: 12px; }
  * { box-sizing: border-box; }
  body { margin: 0; background: #f7f5ef; color: #2b2a26; font: var(--text)/1.6 system-ui, "Microsoft YaHei", sans-serif; }
  main { max-width: 680px; margin: 0 auto; padding: 40px 28px 72px; }
  h1 { margin: 0 0 6px; font-size: 2.1em; line-height: 1.2; letter-spacing: -.01em; }
  .lead { margin: 0 0 28px; color: #6c685e; }
  .facts { display: flex; flex-wrap: wrap; gap: var(--gap); margin: 0 0 28px; padding: 0; list-style: none; }
  .facts li { flex: 1 1 130px; padding: 14px 16px; border-radius: var(--round); background: #fff; }
  .facts b { display: block; color: var(--accent); font-size: 1.5em; line-height: 1.3; }
  .facts small { color: #7d796e; }
  h2 { margin: 0 0 12px; font-size: 1.15em; }
  ol { display: grid; gap: var(--gap); margin: 0; padding: 0; list-style: none; }
  ol label { display: flex; align-items: center; gap: 14px; padding: 13px 16px; border-radius: var(--round); background: #fff; cursor: pointer; }
  ol input { position: absolute; opacity: 0; }
  .dot { display: grid; place-items: center; flex: none; width: 28px; height: 28px; border: 2px solid var(--accent); border-radius: 50%; color: var(--accent); font-size: .82em; font-weight: 650; }
  input:checked + .dot { background: var(--accent); color: #fff; }
  input:focus-visible + .dot { outline: 3px solid color-mix(in srgb, var(--accent) 35%, transparent); }
  input:checked ~ .what b { text-decoration: line-through; opacity: .55; }
  .what { flex: 1; } .what small { display: block; color: #7d796e; }
  .far { color: #7d796e; font-variant-numeric: tabular-nums; }
  .bar { height: 8px; margin: 26px 0 8px; overflow: hidden; border-radius: 9px; background: #e6e2d7; }
  .bar i { display: block; width: 0; height: 100%; border-radius: 9px; background: var(--accent); transition: width .3s; }
  .foot { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; margin-top: 22px; }
  button { padding: 10px 18px; border: 0; border-radius: var(--round); background: var(--accent); color: #fff; font: inherit; cursor: pointer; }
  a { color: var(--accent); }
</style>
</head>
<body>
<main>
  <h1 data-name="大标题">周末徒步计划</h1>
  <p class="lead">周六早上八点在龙井村集合，走到梅家坞喝茶。全程不赶时间，带够水就行。</p>
${level > 1 ? `  <ul class="facts" data-name="概况">
    <li><b>11.3 公里</b><small>全程</small></li>
    <li><b>5 小时</b><small>含午饭</small></li>
    <li><b>420 米</b><small>累计爬升</small></li>
  </ul>
` : ""}  <h2>路线</h2>
  <ol data-name="路线">
${rows}
  </ol>
${level > 1 ? `  <div class="bar" data-name="进度条"><i></i></div>
  <p class="done">还没出发</p>
` : ""}  <div class="foot">
${level > 2 ? `    <button type="button" data-name="计算按钮">算一算还剩多少</button>
` : ""}    <a href="https://trail.example/longjing">查看这条路线的地图</a>
  </div>
</main>
<script>
  const boxes = [...document.querySelectorAll("input")];
${level > 1 ? `  const total = boxes.reduce((sum, box) => sum + Number(box.dataset.far), 0);
  const walked = () => boxes.filter((box) => box.checked).reduce((sum, box) => sum + Number(box.dataset.far), 0);
  document.addEventListener("change", () => {
    document.querySelector(".bar i").style.width = walked() / total * 100 + "%";
    document.querySelector(".done").textContent = "走了 " + walked().toFixed(1) + " 公里";
    console.log("走到第", boxes.filter((box) => box.checked).length, "站");
  });
` : ""}${level > 2 ? `  document.querySelector("button").addEventListener("click", () => {
    const left = total - countWalked();
    document.querySelector(".done").textContent = "还剩 " + left.toFixed(1) + " 公里";
  });
` : ""}</script>
</body>
</html>
`;
}

/* ---- 海拔剖面：一张图 ---- */

function profile(labelled: boolean): string {
  const heights = [60, 118, 190, 240, 268, 300, 334, 310, 238, 160, 92, 70, 104, 86, 48];
  const points = heights.map((height, at) => `${40 + at * 48},${300 - height * 0.72}`);
  const names = [[40, "龙井村"], [232, "十里琅珰"], [328, "五云山"], [520, "云栖竹径"], [712, "梅家坞"]] as const;
  return `<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>海拔剖面</title>
<style>
  :root { --accent: #4f7a5b; }
  body { display: grid; place-items: center; min-height: 100vh; margin: 0; background: #fbfaf6; font: 14px/1.5 system-ui, "Microsoft YaHei", sans-serif; }
  svg { width: min(100%, 860px); height: auto; }
  text { fill: #6c685e; font-size: 13px; }
</style>
</head>
<body>
<svg viewBox="0 0 760 360" role="img" aria-label="从龙井村到梅家坞的海拔变化">
  <g stroke="#e4e0d5">
    <path d="M40 300H712M40 228H712M40 156H712M40 84H712" />
  </g>
  <path d="M${points.join(" L")} L712,300 L40,300 Z" fill="var(--accent)" fill-opacity=".16" />
  <path d="M${points.join(" L")}" fill="none" stroke="var(--accent)" stroke-width="3" stroke-linejoin="round" />
${labelled ? `  <circle cx="328" cy="59.5" r="6" fill="var(--accent)" />
  <text x="342" y="52" data-name="最高点">最高点 334 米</text>
` : ""}${names.map(([x, name]) => `  <text x="${x}" y="326" text-anchor="middle">${name}</text>`).join("\n")}
</svg>
</body>
</html>
`;
}

/* ---- 行前说明：一篇文档，由应用自己的文档组件画 ---- */

const guide: readonly Block[] = [
  { role: "title", text: "行前说明" },
  { role: "text", text: "这条路线对第一次走山路的人也合适。台阶多，坡不算陡，慢慢走大约五个小时，中间在云栖竹径吃午饭。" },
  { role: "heading", text: "带什么" },
  { role: "text", text: "每人至少一升水，一双底子不滑的鞋，一件薄外套。山上风大，出汗之后容易着凉。登山杖可带可不带，膝盖不好的朋友建议带上。" },
  { role: "heading", text: "天气不好怎么办" },
  { role: "text", text: "小雨照常出发，石阶会滑，速度放慢一些。如果前一天晚上发布了暴雨预警，就改到下个周末，群里会在晚上九点前通知。" },
  { role: "heading", text: "怎么回来" },
  { role: "text", text: "梅家坞有公交到市区，最后一班是傍晚六点半。走散了不要着急，沿着指示牌往梅家坞方向走，到了在茶馆门口等。" },
];

const versionsOf = (list: readonly ArtifactVersion[]) => [...list];

export const kinds = ["hike", "guide", "profile"] as const;

export const firstArtifacts: Readonly<Record<string, Stored>> = {
  hike: {
    artifact: {
      id: "hike", title: "周末徒步计划", kind: "app", format: "HTML", status: "ready", updatedAt: ago(0.4),
      versions: versionsOf([
        { id: "hike-1", number: 1, at: ago(26), by: helper, summary: "列出五站路线，可以逐站打勾", request: "做一个周末徒步的计划页" },
        { id: "hike-2", number: 2, at: ago(3), by: helper, name: "给大家看的", summary: "加上里程、用时和进度条，主色换成绿色", request: "加上里程和进度，颜色像山一点", changes: { added: 18, removed: 1 } },
        { id: "hike-3", number: 3, at: ago(0.4), by: helper, summary: "加了一个按钮，算还剩多少公里", request: "能不能告诉我还剩多少路", changes: { added: 5, removed: 0 } },
      ]),
    },
    contents: { "hike-1": { html: hike(1) }, "hike-2": { html: hike(2) }, "hike-3": { html: hike(3) } },
    controls: [
      { id: "accent", type: "color", label: "主色", group: "颜色", swatches: ["#4f7a5b", "#ae4f2c", "#5b7a8c", "#8a6a2f", "#6f5b8c"] },
      { id: "text", type: "range", label: "字号", group: "排版", min: 13, max: 21, step: 1, unit: "px" },
      { id: "round", type: "range", label: "圆角", group: "排版", min: 0, max: 28, step: 1, unit: "px" },
      { id: "gap", type: "range", label: "间距", group: "排版", min: 4, max: 28, step: 1, unit: "px" },
    ],
  },
  guide: {
    artifact: {
      id: "guide", title: "行前说明", kind: "document", format: "文稿", status: "ready", updatedAt: ago(2),
      versions: versionsOf([{ id: "guide-1", number: 1, at: ago(2), by: helper, summary: "带什么、天气、怎么回来", request: "再写一份发给大家的说明" }]),
    },
    contents: { "guide-1": { blocks: guide } },
  },
  profile: {
    artifact: {
      id: "profile", title: "海拔剖面", kind: "diagram", format: "SVG", status: "ready", updatedAt: ago(1),
      versions: versionsOf([
        { id: "profile-1", number: 1, at: ago(1.4), by: helper, summary: "沿途海拔的折线图", request: "画一张海拔图" },
        { id: "profile-2", number: 2, at: ago(1), by: helper, summary: "标出最高点", request: "最高的地方标一下", changes: { added: 2, removed: 0 } },
      ]),
    },
    contents: { "profile-1": { html: profile(false) }, "profile-2": { html: profile(true) } },
  },
};

export const sourceOf = (content: Content | undefined): string => content?.html ?? content?.blocks?.map((block) => block.text).join("\n\n") ?? "";
export const withSource = (content: Content | undefined, text: string): Content => {
  if (content?.html !== undefined) return { html: text };
  const old = content?.blocks ?? [];
  return { blocks: text.split(/\n{2,}/u).map((part) => part.trim()).filter(Boolean).map((part, at) => ({ role: old[at]?.role ?? "text", text: part })) };
};

/* ---- 微调：读写页面根上的变量 ---- */

export function readTweaks(html: string | undefined, controls: readonly Control[] = []): ControlValues {
  return Object.fromEntries(controls.map((control) => {
    const found = new RegExp(`--${control.id}:\\s*([^;]+);`, "u").exec(html ?? "")?.[1]?.trim() ?? "";
    return [control.id, control.type === "range" ? Number.parseFloat(found) || control.min : found];
  }));
}
export const tweakVars = (values: ControlValues): Record<string, string> =>
  Object.fromEntries(Object.entries(values).map(([key, value]) => [`--${key}`, typeof value === "number" ? `${value}px` : String(value)]));
export const writeTweaks = (html: string, values: ControlValues): string =>
  Object.entries(tweakVars(values)).reduce((text, [key, value]) => text.replace(new RegExp(`${key}:\\s*[^;]+;`, "u"), `${key}: ${value};`), html);

/* ---- 本地的“助手”：几条固定规则，不是模型 ---- */

export interface Outcome { content: Content; summary: string; reply: string }

const firstSentence = (text: string) => /^.*?[。！？.!?]/u.exec(text)?.[0] ?? text.slice(0, Math.ceil(text.length / 2));
const rewrite = (text: string, wish: string): string => {
  const exact = /[“"「]([^”"」]+)[”"」]/u.exec(wish)?.[1];
  if (exact) return exact;
  if (/短|精简|删/u.test(wish)) return firstSentence(text);
  if (/正式|书面/u.test(wish)) return text.replace(/怎么办/gu, "的安排").replace(/大家/gu, "各位").replace(/不要着急/gu, "请勿慌张").replace(/就行/gu, "即可");
  if (/长|详细|展开/u.test(wish)) return `${text}（这里按你的要求展开，真实的内容由接入的助手来写。）`;
  return text;
};
const colours: readonly [RegExp, string][] = [[/陶土|橙|暖/u, "#ae4f2c"], [/蓝/u, "#3f6f93"], [/绿/u, "#4f7a5b"], [/紫/u, "#6f5b8c"], [/黑|深/u, "#33312c"]];

export function revise(content: Content, request: RevisionRequest): Outcome {
  const wish = request.text;
  if (/做不到|失败/u.test(wish)) throw new Error("本地规则按你说的演示了一次失败，原来的版本没有动。");
  if (content.blocks) {
    const spots = new Set(request.targets.map((target) => Number(target.locator)));
    let touched = 0;
    const blocks = content.blocks.map((block, at) => {
      if (spots.size && !spots.has(at)) return block;
      const picked = request.targets.find((target) => Number(target.locator) === at)?.text;
      const text = picked && block.text.includes(picked) ? block.text.replace(picked, rewrite(picked, wish)) : block.role === "text" ? rewrite(block.text, wish) : block.text;
      if (text !== block.text) touched += 1;
      return { ...block, text };
    });
    return touched
      ? { content: { blocks }, summary: `按“${wish}”改了 ${touched} 处`, reply: `改了 ${touched} 处，其他段落没有动。` }
      : { content: { blocks: [...content.blocks, { role: "text", text: `备注：${wish}` }] }, summary: `加了一条备注：${wish}`, reply: "本地规则不懂这句话，先把它记成了文末的备注。" };
  }
  const page = new DOMParser().parseFromString(content.html ?? "", "text/html");
  const colour = colours.find(([word]) => word.test(wish))?.[1];
  const seek = (target: ContentTarget) => { try { return target.locator ? page.querySelector<HTMLElement>(target.locator) : null; } catch { return null; } };
  const found = request.targets.map((target) => ({ target, node: seek(target) })).filter((item) => item.node !== null);
  let html = content.html ?? "";
  let reply: string;
  if (found.length > 0) {
    for (const { target, node } of found) {
      if (!node) continue;
      if (colour) node.style.color = colour;
      if (/大|醒目/u.test(wish)) node.style.fontSize = "1.25em";
      if (/小一|缩小/u.test(wish)) node.style.fontSize = ".85em";
      if (/去掉|删掉|不要/u.test(wish)) { node.remove(); continue; }
      const text = node.textContent ?? "";
      const next = target.text && text.includes(target.text) ? text.replace(target.text, rewrite(target.text, wish)) : text;
      if (next !== text && node.childElementCount === 0) node.textContent = next;
    }
    html = `<!doctype html>\n${page.documentElement.outerHTML}\n`;
    reply = `改了${found.map((item) => `“${item.target.label}”`).join("、")}，别的地方没有动。`;
  } else if (colour) {
    html = html.replace(/--accent:\s*[^;]+;/u, `--accent: ${colour};`);
    reply = "主色换好了。";
  } else {
    html = html.replace("</body>", `<p style="padding:0 28px 24px;text-align:center;color:#7d796e">备注：${wish.replace(/[<&]/gu, "")}</p>\n</body>`);
    reply = "本地规则不懂这句话，先把它记在了页面底部。";
  }
  if (html === content.html) reply = "没有可改的地方，内容和原来一样。";
  return { content: { html }, summary: wish.length > 26 ? `${wish.slice(0, 26)}…` : wish, reply };
}

/** 修掉第 3 版里那个真的会报错的函数名。 */
export const repair = (content: Content): Outcome => ({
  content: { html: (content.html ?? "").replace("countWalked()", "walked()") },
  summary: "修好了计算按钮：函数名写错了",
  reply: "按钮调用了一个不存在的函数，已经改成页面里原有的 walked()。",
});

export const compareText = (before: string, after: string) => diffText(before, after, { path: "正文" });
export const countChanges = (file: FileChange) => ({ added: file.additions, removed: file.deletions });
