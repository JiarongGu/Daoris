// 示例里的读书会、借阅记录和报价都是编的。数字互相对得上：日志、表格、报告说的是同一份账。
import type { Participant } from "../../conversation/index.ts";
import type { OutputColumn } from "../index.ts";

export const me: Participant = { id: "me", name: "你", kind: "person" };
export const lead: Participant = { id: "lead", name: "青禾", role: "统筹", tone: 1 };
export const cook: Participant = { id: "cook", name: "石桥", role: "装修", tone: 3 };

const loans = [88, 96, 121, 104, 98, 87, 132, 143, 109, 101, 94, 103];
const late = [6, 5, 9, 7, 4, 6, 11, 13, 8, 6, 5, 4];
const fresh = [12, 8, 15, 10, 9, 14, 18, 6, 13, 11, 16, 8];
const books = ["边城", "呼兰河传", "城南旧事", "草房子", "看不见的城市", "小王子", "夜航西飞", "雪国", "人间草木", "我与地坛", "瓦尔登湖"];
const readers = ["小满", "阿灿", "林阿姨", "老周", "晚风", "豆子", "一禾", "南星", "小陈"];

const sum = (list: readonly number[]) => list.reduce((all, one) => all + one, 0);
export const total = sum(loans);
export const number = (value: number) => value.toLocaleString("en-US");

const records = loans.flatMap((count, month) => Array.from({ length: count }, (_, at) => {
  const seed = (month + 1) * 37 + at * 13 + at % 7 * 5;
  return { day: `2025-${String(month + 1).padStart(2, "0")}-${String(1 + Math.floor(at / count * 28)).padStart(2, "0")}`, book: books[(seed + (at % 3 ? 0 : 4)) % books.length]!, reader: readers[(seed * 7 + month) % readers.length]!, days: 7 + seed % 15 };
}));
const ranked = (of: readonly { book: string }[]) => books.map((book) => ({ book, times: of.filter((one) => one.book === book).length })).sort((a, b) => b.times - a.times);
const popular = ranked(records).slice(0, 5);
export const recordLines: readonly string[] = ["日期,书名,借给,天数", ...records.map((one) => [one.day, one.book, one.reader, one.days].join(","))];

/** 统计命令的完整输出：开头两行、每次借阅一行、结尾六行。 */
export const statsLines: readonly string[] = [
  "\u001b[2m读入 借阅记录-2025.csv\u001b[0m", "日期        书名              借给      借了",
  ...records.map((one) => `${one.day}  《${one.book}》${"　".repeat(Math.max(0, 7 - one.book.length))}  ${one.reader}${"　".repeat(3 - one.reader.length)}  ${String(one.days).padStart(2)} 天`),
  "", "\u001b[32m✓\u001b[0m 核对了 12 个月，没有重复的记录", `\u001b[32m✓\u001b[0m 共 ${number(total)} 次借阅，${sum(late)} 次晚还，${sum(fresh)} 本新书`, `  最忙的是 8 月，${loans[7]} 次`, `  借得最多：《${popular[0]!.book}》，${popular[0]!.times} 次`, "写入 年度借阅汇总.csv",
];

export const monthColumns: readonly OutputColumn[] = [
  { key: "month", title: "月份", width: 84 }, { key: "loans", title: "借出", align: "end", width: 76 }, { key: "late", title: "晚还", align: "end", width: 76 }, { key: "fresh", title: "新书", align: "end", width: 76 }, { key: "top", title: "借得最多" },
];
export const monthRows = loans.map((count, month) => ({
  month: `${month + 1} 月`, loans: count, late: late[month]!, fresh: fresh[month]!, top: `《${ranked(records.filter((one) => Number(one.day.slice(5, 7)) === month + 1))[0]!.book}》`,
}));

/** 第一稿把合计抄错了一位，检查时会被发现。 */
export const report = (right: boolean, extra?: string) => `# 这一年，我们借了 ${number(right ? total : total - 9)} 次书

读书会的第六年。书架从两排变成三排，来借书的人里有 ${readers.length * 9 + 5} 位是第一次来。

## 一年里的起落

八月最热闹，借出 ${loans[7]} 次；六月最冷清，只有 ${loans[5]} 次，那半个月书架在搬家。

| 季度 | 借出 | 晚还 | 新书 |
| --- | ---: | ---: | ---: |
${[0, 1, 2, 3].map((q) => `| 第 ${q + 1} 季 | ${sum(loans.slice(q * 3, q * 3 + 3))} | ${sum(late.slice(q * 3, q * 3 + 3))} | ${sum(fresh.slice(q * 3, q * 3 + 3))} |`).join("\n")}
| **合计** | **${number(right ? total : total - 9)}** | **${sum(late)}** | **${sum(fresh)}** |

## 大家最爱借的

${popular.map(({ book, times }, at) => `${at + 1}. 《${book}》，${times} 次`).join("\n")}

## 晚还的书

一共 ${sum(late)} 次，差不多每 ${Math.round(total / sum(late))} 次里有一次。多数只晚了一两天，没有丢书。

> 有位读者在还书条上写：“看完舍不得还，又看了一遍。”

## 明年想试的事

- 每月留一晚，只读诗
- 给还书条留一格写感想
- 把搬不动的旧书送给社区图书角
${extra ? `\n## 按你说的补充\n\n${extra}\n` : ""}`;

const bars = (height: number, width: number, gap: number) => loans.map((count, at) => ({ x: at * (width + gap), y: height - count / 150 * height, width, height: count / 150 * height }));
const tones = ["#b9573a", "#d99a5b", "#7f8f5a", "#3f6f69"];
export const cover = `data:image/svg+xml;utf8,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 960 600" width="960" height="600"><rect width="960" height="600" fill="#f4ecdf"/><g transform="translate(96 150)">${bars(330, 46, 18).map((bar, at) => `<rect x="${bar.x}" y="${bar.y}" width="${bar.width}" height="${bar.height}" rx="4" fill="${tones[at % 4]}"/><rect x="${bar.x + 9}" y="${bar.y + 18}" width="${bar.width - 18}" height="3" fill="#f4ecdf" opacity=".7"/>`).join("")}<rect x="-24" y="330" width="816" height="8" fill="#4a3a2c"/></g><text x="96" y="104" font-family="Georgia,'Songti SC',serif" font-size="50" fill="#3a2c20">这一年，我们读过的书</text><text x="96" y="544" font-family="Georgia,serif" font-size="24" fill="#8a7460">2025 · ${number(total)} 次借阅</text></svg>`)}`;

export const page = `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>年度回顾</title><style>
body{margin:0;background:#f4ecdf;color:#3a2c20;font:16px/1.8 Georgia,"Songti SC","Microsoft YaHei",serif}main{max-width:620px;margin:auto;padding:44px 24px 70px}h1{font-size:32px;line-height:1.3;margin:0 0 6px}p{margin:0 0 26px;color:#765f4b}
.chart{display:flex;align-items:end;gap:5px;height:180px;border-bottom:5px solid #4a3a2c}.chart button{flex:1;border:0;border-radius:3px 3px 0 0;cursor:pointer;opacity:.86}.chart button:hover,.chart button:focus-visible,.chart [aria-pressed=true]{opacity:1;outline:2px solid #3a2c20}
output{display:block;min-height:60px;padding:16px 0;font-size:20px}</style><main><h1>这一年，我们读过的书</h1><p>按一下书脊，看那个月。</p><div class="chart">${loans.map((count, at) => `<button style="height:${count / 1.5}%;background:${tones[at % 4]}" aria-label="${at + 1} 月" data-say="${at + 1} 月借出 ${count} 次，添了 ${fresh[at]} 本新书"></button>`).join("")}</div><output>全年 ${number(total)} 次借阅</output></main><script>
document.querySelectorAll("button").forEach(function(b){b.onclick=function(){document.querySelectorAll("button").forEach(function(o){o.setAttribute("aria-pressed",o===b)});document.querySelector("output").textContent=b.dataset.say}})</script></html>`;

export const edits = {
  html: { path: "页面/index.html", before: "", after: "<!doctype html>\n<html lang=\"zh-CN\">\n<head>\n  <meta charset=\"utf-8\">\n  <title>年度回顾</title>\n  <link rel=\"stylesheet\" href=\"样式.css\">\n</head>\n<body>\n  <main>\n    <h1>这一年，我们读过的书</h1>\n    <p>按一下书脊，看那个月。</p>\n    <div class=\"chart\" id=\"months\"></div>\n    <output id=\"say\"></output>\n  </main>\n  <script type=\"module\" src=\"../统计/月度.mjs\"></script>\n</body>\n</html>\n" },
  css: { path: "页面/样式.css", before: ":root {\n  --paper: #ffffff;\n  --ink: #222222;\n}\n\nbody {\n  margin: 0;\n  background: var(--paper);\n  color: var(--ink);\n}\n\nmain {\n  width: 960px;\n  margin: auto;\n}\n", after: ":root {\n  --paper: #f4ecdf;\n  --ink: #3a2c20;\n  --shelf: #4a3a2c;\n}\n\nbody {\n  margin: 0;\n  background: var(--paper);\n  color: var(--ink);\n  line-height: 1.8;\n}\n\nmain {\n  max-width: 620px;\n  margin: auto;\n  padding: 44px 24px;\n}\n\n.chart {\n  display: flex;\n  align-items: end;\n  gap: 5px;\n  height: 180px;\n  border-bottom: 5px solid var(--shelf);\n}\n" },
  month: { path: "统计/月度.mjs", before: "import { readLoans } from \"./读取.mjs\";\n\nexport function byMonth(loans) {\n  const months = {};\n  for (const loan of loans) {\n    const key = loan.date.slice(0, 7);\n    months[key] = (months[key] || 0) + 1;\n  }\n  return months;\n}\n", after: "import { readLoans } from \"./读取.mjs\";\n\n/** 十二个月都有一格，没人借的月份是 0。 */\nexport function byMonth(loans, year) {\n  const months = Array.from({ length: 12 }, () => ({ loans: 0, late: 0 }));\n  for (const loan of loans) {\n    if (!loan.date.startsWith(String(year))) continue;\n    const month = months[Number(loan.date.slice(5, 7)) - 1];\n    month.loans += 1;\n    if (loan.returned > loan.due) month.late += 1;\n  }\n  return months;\n}\n" },
  total: { path: "统计/报告.mjs", before: "import { byMonth } from \"./月度.mjs\";\n\nexport function summary(months) {\n  return { months, total: 1267 };\n}\n", after: "import { byMonth } from \"./月度.mjs\";\n\nexport function summary(months) {\n  const total = months.reduce((sum, month) => sum + month.loans, 0);\n  return { months, total };\n}\n" },
};

export const quoteColumns: readonly OutputColumn[] = [{ key: "part", title: "项目", width: 120 }, { key: "a", title: "南巷", align: "end" }, { key: "b", title: "河沿", align: "end" }, { key: "gap", title: "差多少", align: "end" }, { key: "why", title: "差在哪里", width: 210 }];
export const quoteRows = [
  { part: "拆旧和清运", a: 2600, b: 1900, gap: 700, why: "南巷含搬到楼下的人工" }, { part: "水电改造", a: 6800, b: 8200, gap: -1400, why: "河沿按米算，多估了 12 米" },
  { part: "墙地砖", a: 5400, b: 5100, gap: 300, why: "同一款砖，损耗算得不同" }, { part: "橱柜和台面", a: 15800, b: 14600, gap: 1200, why: "南巷的台面厚 5 毫米" }, { part: "安装和保洁", a: 1800, b: 2400, gap: -600, why: "河沿含两次上门调整" },
];
export const quoteTotal = (key: "a" | "b") => sum(quoteRows.map((row) => row[key]));
