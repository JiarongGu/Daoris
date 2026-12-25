import type { FileEntry, FileTag, FileVersion, PathSegment } from "../index.ts";

/* 示例讲一件事：几个人一起办冬日市集。所有时间都相对打开页面的那一刻。 */

const start = Date.now();
export const ago = (minutes: number) => start - minutes * 60_000;
const hour = 60;
const day = 24 * hour;
const MB = 1024 * 1024;

/** 画一张小风景当缩略图，不联网。 */
export function scene(seed: number, night = false): string {
  const skies = night
    ? [["#1d2440", "#4a3f63"], ["#152030", "#37506b"], ["#2a1d33", "#7a4a52"]]
    : [["#f4d9b8", "#e8a87c"], ["#cfe0e4", "#f3e6cf"], ["#f1d3c4", "#c9b7c9"], ["#dfe7d2", "#a9c3b2"]];
  const [top, low] = skies[seed % skies.length] ?? ["#eee", "#ccc"];
  const hill = (base: number, lift: number, color: string) => `<path d='M0 ${base} Q ${60 + ((seed * 37) % 90)} ${base - lift} ${150 + ((seed * 13) % 40)} ${base - 8} T 320 ${base - lift / 2} V 240 H 0 Z' fill='${color}'/>`;
  const stall = (x: number, color: string) => `<g transform='translate(${x} 158)'><rect y='16' width='46' height='34' fill='${night ? "#33262a" : "#8a6a4f"}'/><path d='M-5 0 H51 L46 18 H0 Z' fill='${color}'/><path d='M6 0 V18 M20 0 V18 M34 0 V18' stroke='#fff6e6' stroke-width='5' opacity='.75'/>${night ? "<circle cx='23' cy='32' r='6' fill='#ffd27a'/>" : ""}</g>`;
  const lights = night ? Array.from({ length: 11 }, (_, i) => `<circle cx='${14 + i * 29}' cy='${66 + Math.sin(i * 0.7 + seed) * 13}' r='3.2' fill='${["#ffd27a", "#f39a6b", "#fff1cc"][i % 3]}'/>`).join("") : `<circle cx='${60 + ((seed * 53) % 200)}' cy='58' r='21' fill='#fff4da'/>`;
  const snow = Array.from({ length: 16 }, (_, i) => `<circle cx='${(i * 47 + seed * 29) % 320}' cy='${(i * 31 + seed * 17) % 170}' r='1.6' fill='#fff' opacity='.8'/>`).join("");
  const svg = `<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 320 240'><defs><linearGradient id='s' x1='0' y1='0' x2='0' y2='1'><stop stop-color='${top}'/><stop offset='1' stop-color='${low}'/></linearGradient></defs><rect width='320' height='240' fill='url(#s)'/>${hill(150, 46, night ? "#2c3350" : "#b98f73")}${hill(176, 30, night ? "#222842" : "#9a755d")}${lights}<rect y='200' width='320' height='40' fill='${night ? "#c9cfe0" : "#fbf6ee"}'/>${stall(38 + ((seed * 11) % 30), "#c4623d")}${stall(138, "#4d7a6a")}${stall(232 - ((seed * 7) % 20), "#c99a3c")}${snow}</svg>`;
  return `data:image/svg+xml,${encodeURIComponent(svg)}`;
}

export const tagChoices: readonly FileTag[] = [
  { id: "final", label: "定稿", hue: 4 },
  { id: "check", label: "要核对", hue: 2 },
  { id: "print", label: "送印", hue: 1 },
  { id: "public", label: "可公开", hue: 5 },
  { id: "old", label: "去年的", hue: 6 },
];
const tag = (...ids: string[]) => tagChoices.filter((one) => ids.includes(one.id));

export interface Item extends FileEntry {
  parentId: string | null;
  trashed?: boolean;
}

const folder = (id: string, name: string, parentId: string | null, extra: Partial<Item> = {}): Item => ({ id, name, parentId, kind: "folder", modifiedAt: ago(2 * day), ...extra });

export const shelf: readonly Item[] = [
  folder("market", "冬日市集", null, { searchText: "drsj" }),
  folder("archive", "去年的资料", null, { hue: 6, searchText: "qndzl" }),
  folder("shared", "大家共用", null, { hue: 4, locked: true, lockedReason: "由管理员维护，只能看", searchText: "djgy" }),

  folder("photos", "现场照片", "market", { hue: 4, modifiedAt: ago(3 * hour), searchText: "xczp" }),
  folder("stalls", "摊位", "market", { modifiedAt: ago(26 * hour), searchText: "tw" }),
  folder("posters", "海报", "market", { hue: 1, modifiedAt: ago(50), searchText: "hb" }),
  folder("music", "暖场音乐", "market", { hue: 7, modifiedAt: ago(6 * day), searchText: "ncyy" }),
  { id: "plan", name: "市集安排 第3版.docx", parentId: "market", size: 1.4 * MB, modifiedAt: ago(12), createdAt: ago(9 * day), owner: "林小满", tags: tag("check"), favorite: true, searchText: "sjap", note: "入场时间改成下午两点，等场地方回话。" },
  { id: "budget", name: "预算与实际支出.xlsx", parentId: "market", size: 386 * 1024, modifiedAt: ago(5 * hour), createdAt: ago(9 * day), owner: "预算助手", tags: tag("check"), searchText: "ys" },
  { id: "terms", name: "场地使用条款（已签字盖章扫描件）.pdf", parentId: "market", size: 4.8 * MB, modifiedAt: ago(8 * day), createdAt: ago(8 * day), owner: "周野", locked: true, lockedReason: "签过字的合同，不能改动", tags: tag("final"), searchText: "cdsytk" },
  { id: "map", name: "场地平面图.svg", parentId: "market", size: 214 * 1024, width: 2400, height: 1600, modifiedAt: ago(20 * hour), owner: "林小满", thumbnail: scene(1), searchText: "cdpmt" },
  { id: "teaser", name: "预告片_夜景_剪辑2.mp4", parentId: "market", size: 148 * MB, duration: 47, modifiedAt: ago(28 * hour), owner: "周野", thumbnail: scene(4, true), status: "syncing", progress: 0.62, searchText: "ygp" },
  { id: "notice", name: "给街坊的通知.md", parentId: "market", size: 3.2 * 1024, modifiedAt: ago(35), owner: "文稿助手", status: "modified", searchText: "gjfdtz" },
  { id: "slides", name: "志愿者说明会.pptx", parentId: "market", size: 12.6 * MB, modifiedAt: ago(4 * day), owner: "林小满", status: "failed", statusText: "网络断了，恢复后会接着传", searchText: "zyzsmh" },
  { id: "form", name: "报名表处理.ts", parentId: "market", size: 6.4 * 1024, modifiedAt: ago(5 * day), owner: "文稿助手", searchText: "bmb" },
  { id: "pack", name: "供电与照明资料.zip", parentId: "market", size: 64 * MB, modifiedAt: ago(12 * day), owner: "周野", status: "cloud", searchText: "gdyzm" },

  ...["入口灯串", "热红酒摊", "手工蜡烛", "合唱排练", "木偶戏台", "孩子们的雪灯", "第一场雪", "收摊之后", "暖炉旁", "旧书摊"].map(
    (name, index): Item => ({
      id: `photo-${index}`,
      name: `${name}.jpg`,
      parentId: "photos",
      size: (3.1 + ((index * 7) % 40) / 10) * MB,
      width: 4032,
      height: 3024,
      modifiedAt: ago(3 * hour + index * 47),
      owner: index % 3 === 0 ? "周野" : "林小满",
      thumbnail: scene(index + 2, index % 2 === 0),
      tags: index % 4 === 0 ? tag("public") : [],
      favorite: index === 6,
    }),
  ),
  { id: "photo-lost", name: "夜景_备用.jpg", parentId: "photos", size: 5.2 * MB, modifiedAt: ago(9 * hour), owner: "周野", thumbnail: "data:image/png;base64,broken", status: "missing", statusText: "原文件被移走了，只剩记录" },

  { id: "stall-list", name: "摊主名单.xlsx", parentId: "stalls", size: 92 * 1024, modifiedAt: ago(26 * hour), owner: "林小满" },
  ...[2, 10, 1, 21, 3].map((number): Item => ({ id: `stall-${number}`, name: `摊位 ${number}.pdf`, parentId: "stalls", size: (120 + number * 9) * 1024, modifiedAt: ago(2 * day + number * 60), owner: "场地助手" })),

  { id: "poster-main", name: "主海报.psd", parentId: "posters", size: 212 * MB, modifiedAt: ago(50), owner: "周野", width: 3508, height: 4961, thumbnail: scene(8, true), tags: tag("print") },
  { id: "poster-web", name: "主海报_网页.png", parentId: "posters", size: 1.8 * MB, modifiedAt: ago(44), owner: "周野", width: 1080, height: 1528, thumbnail: scene(8, true), tags: tag("public") },
  { id: "poster-font", name: "标题字体.otf", parentId: "posters", size: 5.6 * MB, modifiedAt: ago(20 * day), owner: "周野" },
  folder("drafts", "没用上的草稿", "posters", { modifiedAt: ago(7 * day) }),
  { id: "draft-1", name: "草稿_横版.png", parentId: "drafts", size: 2.2 * MB, modifiedAt: ago(7 * day), owner: "周野", thumbnail: scene(5) },

  { id: "song-1", name: "雪夜小调.mp3", parentId: "music", size: 7.4 * MB, duration: 214, modifiedAt: ago(6 * day), owner: "林小满" },
  { id: "song-2", name: "合唱_排练录音.wav", parentId: "music", size: 48 * MB, duration: 386, modifiedAt: ago(6 * day + 90), owner: "林小满" },

  { id: "last-notes", name: "去年的教训.txt", parentId: "archive", size: 4.1 * 1024, modifiedAt: ago(340 * day), owner: "林小满", tags: tag("old") },
  { id: "last-photo", name: "去年合影.jpg", parentId: "archive", size: 3.8 * MB, modifiedAt: ago(352 * day), owner: "周野", thumbnail: scene(3), tags: tag("old") },
  { id: "logo", name: "街道标志.svg", parentId: "shared", size: 18 * 1024, modifiedAt: ago(90 * day), owner: "管理员", thumbnail: scene(2) },
];

export const root: PathSegment = { id: "root", name: "我的资料" };

export const people = {
  man: { name: "林小满", kind: "person", hue: 1 },
  ye: { name: "周野", kind: "person", hue: 5 },
  writer: { name: "文稿助手", kind: "agent", hue: 4 },
  budget: { name: "预算助手", kind: "agent", hue: 7 },
} as const;

export const versions: readonly FileVersion[] = [
  { id: "v12", at: ago(12), actor: people.man, size: 1.4 * MB, summary: "入场时间从一点改成两点，补了雨雪天的安排。" },
  { id: "v11", at: ago(40), actor: people.writer, size: 1.39 * MB, summary: "按核对意见改了三处错字。" },
  { id: "v10", at: ago(3 * hour), actor: people.writer, size: 1.38 * MB, name: "发给场地方的", pinned: true, summary: "第一次对外发出。" },
  { id: "v9", at: ago(day + 2 * hour), actor: people.man, size: 1.31 * MB },
  { id: "v8", at: ago(day + 2 * hour + 14), actor: people.man, size: 1.31 * MB },
  { id: "v7", at: ago(day + 2 * hour + 31), actor: people.man, size: 1.3 * MB },
  { id: "v6", at: ago(day + 2 * hour + 52), actor: people.man, size: 1.27 * MB },
  { id: "v5", at: ago(day + 5 * hour), actor: people.ye, size: 1.2 * MB, restoredFrom: "v3", summary: "摊位编号改乱了，先换回来。" },
  { id: "v4", at: ago(3 * day), actor: people.writer, size: 1.22 * MB, summary: "重排了摊位编号。" },
  { id: "v3", at: ago(3 * day + 4 * hour), actor: people.man, size: 1.2 * MB, name: "大家都同意的那版" },
  { id: "v1", at: ago(9 * day), actor: people.man, size: 0.8 * MB, gone: true },
];
