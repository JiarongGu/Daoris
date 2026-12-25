import type { PictureItem } from "../core/types.ts";

/* 示例图都在这里现画，不联网，也不带图片文件。 */

/** 同一个种子每次得到同一串数。 */
export function dice(seed: number): () => number {
  let state = seed >>> 0 || 1;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let mixed = Math.imul(state ^ (state >>> 15), 1 | state);
    mixed = (mixed + Math.imul(mixed ^ (mixed >>> 7), 61 | mixed)) ^ mixed;
    return ((mixed ^ (mixed >>> 14)) >>> 0) / 4294967296;
  };
}

interface Scene {
  id: string;
  title: string;
  alt: string;
  caption: string;
  width: number;
  height: number;
  /** 天空自上而下。 */
  sky: [string, string, string];
  /** 山色由远及近。 */
  ridges: string[];
  sun?: { x: number; y: number; r: number; fill: string };
  water?: string;
  extra?: "boat" | "reeds" | "stars" | "snow" | "town" | "birds" | "dunes";
  seed: number;
}

function ridge(width: number, height: number, base: number, swell: number, random: () => number, sharp: boolean): string {
  const count = sharp ? 14 : 7;
  const points = Array.from({ length: count + 1 }, (_, index) => ({ x: index * width / count, y: base - random() * swell }));
  let path = `M0 ${height}V${points[0].y.toFixed(0)}`;
  for (let index = 1; index < points.length; index += 1) {
    const [from, to] = [points[index - 1], points[index]];
    const middle = (from.x + to.x) / 2;
    path += sharp
      ? `L${to.x.toFixed(0)} ${to.y.toFixed(0)}`
      : `C${middle.toFixed(0)} ${from.y.toFixed(0)} ${middle.toFixed(0)} ${to.y.toFixed(0)} ${to.x.toFixed(0)} ${to.y.toFixed(0)}`;
  }
  return `${path}V${height}Z`;
}

function details({ extra, width: w, height: h, ridges }: Scene, random: () => number, horizon: number): string {
  const dark = ridges[ridges.length - 1];
  switch (extra) {
    case "boat": {
      const [x, y, s] = [w * 0.62, horizon + (h - horizon) * 0.42, w / 1600];
      return `<g fill="${dark}"><path d="M${x} ${y}q${70 * s} ${34 * s} ${190 * s} 0q${-26 * s} ${40 * s} ${-95 * s} ${40 * s}t${-95 * s} ${-40 * s}z"/><path d="M${x + 92 * s} ${y + 6 * s}V${y - 130 * s}q${70 * s} ${60 * s} ${66 * s} ${116 * s}z" opacity=".86"/></g>`;
    }
    case "reeds":
      return Array.from({ length: 90 }, () => {
        const [x, tall] = [random() * w, h * (0.08 + random() * 0.24)];
        return `<path d="M${x.toFixed(0)} ${h}q${(random() * 30 - 8).toFixed(0)} ${(-tall / 2).toFixed(0)} ${(random() * 60 - 14).toFixed(0)} ${(-tall).toFixed(0)}" stroke="${dark}" stroke-width="${(1.5 + random() * 4).toFixed(1)}" fill="none" stroke-linecap="round"/>`;
      }).join("");
    case "stars":
      return Array.from({ length: 170 }, () => `<circle cx="${(random() * w).toFixed(0)}" cy="${(random() * horizon * 0.9).toFixed(0)}" r="${(0.8 + random() * 2.6).toFixed(1)}" fill="#fff6df" opacity="${(0.3 + random() * 0.7).toFixed(2)}"/>`).join("");
    case "snow":
      return Array.from({ length: 150 }, () => `<circle cx="${(random() * w).toFixed(0)}" cy="${(random() * h).toFixed(0)}" r="${(2 + random() * 6).toFixed(1)}" fill="#fff" opacity="${(0.4 + random() * 0.5).toFixed(2)}"/>`).join("");
    case "town": {
      let x = 0;
      let blocks = "";
      while (x < w) {
        const [wide, tall] = [w * (0.03 + random() * 0.05), h * (0.1 + random() * 0.26)];
        blocks += `<rect x="${x.toFixed(0)}" y="${(h - tall).toFixed(0)}" width="${(wide + 2).toFixed(0)}" height="${tall.toFixed(0)}" fill="${dark}"/>`;
        for (let row = h - tall + 26; row < h - 20; row += 40) {
          for (let column = x + 14; column < x + wide - 16; column += 30) {
            if (random() > 0.58) blocks += `<rect x="${column.toFixed(0)}" y="${row.toFixed(0)}" width="12" height="18" rx="2" fill="#f4c77d" opacity="${(0.5 + random() * 0.5).toFixed(2)}"/>`;
          }
        }
        x += wide;
      }
      return blocks;
    }
    case "birds":
      return Array.from({ length: 9 }, () => {
        const [x, y, s] = [w * (0.2 + random() * 0.5), h * (0.14 + random() * 0.24), 14 + random() * 16];
        return `<path d="M${x.toFixed(0)} ${y.toFixed(0)}q${(s / 2).toFixed(0)} ${(-s / 1.6).toFixed(0)} ${s.toFixed(0)} 0q${(s / 2).toFixed(0)} ${(-s / 1.6).toFixed(0)} ${s.toFixed(0)} 0" stroke="${dark}" stroke-width="4" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`;
      }).join("");
    default:
      return "";
  }
}

function draw(scene: Scene, faded = false): string {
  const { width: w, height: h, sky, ridges, sun, water, seed, extra } = scene;
  const random = dice(seed);
  const horizon = water ? h * 0.6 : h;
  const lines = ridges.map((fill, index) => {
    const base = (water ? h * 0.44 : h * 0.5) + index * (h * (water ? 0.055 : 0.13));
    return `<path d="${ridge(w, horizon, base, h * (0.2 - index * 0.022), random, extra === "snow" && index < 2)}" fill="${fill}"/>`;
  }).join("");
  const glints = water && sun ? Array.from({ length: 26 }, (_, index) => {
    const y = horizon + 8 + index * (h - horizon) / 26;
    const wide = (30 + random() * 120 + index * 6) * w / 1600;
    return `<rect x="${(sun.x * w - wide / 2 + (random() - 0.5) * 60).toFixed(0)}" y="${y.toFixed(0)}" width="${wide.toFixed(0)}" height="4" rx="2" fill="${sun.fill}" opacity="${(0.65 - index * 0.018).toFixed(2)}"/>`;
  }).join("") : "";
  const body = `<rect width="${w}" height="${h}" fill="url(#s)"/>${extra === "stars" || extra === "town" ? details({ ...scene, extra: "stars" }, random, h * 0.6) : ""}`
    + (sun ? `<circle cx="${sun.x * w}" cy="${sun.y * h}" r="${sun.r * w * 2.6}" fill="${sun.fill}" opacity=".16"/><circle cx="${sun.x * w}" cy="${sun.y * h}" r="${sun.r * w}" fill="${sun.fill}"/>` : "")
    + lines
    + (water ? `<rect y="${horizon}" width="${w}" height="${h - horizon}" fill="${water}"/>${glints}` : "")
    + (extra && extra !== "stars" ? details(scene, random, horizon) : "");
  // 未调色的那张：灰、平、有一点颗粒
  const flat = `<filter id="f" color-interpolation-filters="sRGB"><feColorMatrix type="saturate" values=".34"/><feComponentTransfer><feFuncR type="linear" slope=".62" intercept=".2"/><feFuncG type="linear" slope=".62" intercept=".2"/><feFuncB type="linear" slope=".62" intercept=".21"/></feComponentTransfer></filter>`;
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><defs><linearGradient id="s" x2="0" y2="1"><stop stop-color="${sky[0]}"/><stop offset=".55" stop-color="${sky[1]}"/><stop offset="1" stop-color="${sky[2]}"/></linearGradient>${faded ? flat : ""}</defs>${faded ? `<g filter="url(#f)">${body}</g>` : body}</svg>`;
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`;
}

const scenes: Scene[] = [
  { id: "bay", title: "海湾的傍晚", alt: "夕阳落在海湾上，一条小帆船", caption: "十月十二日，收工前拍到的最后一张。", width: 1600, height: 1067, sky: ["#5b6b86", "#e2a987", "#f6d9a8"], ridges: ["#a98794", "#7d6b80", "#51506a"], sun: { x: 0.44, y: 0.41, r: 0.034, fill: "#fff0cb" }, water: "#8b7c8b", extra: "boat", seed: 11 },
  { id: "peak", title: "雪线之上", alt: "下雪的山峰，前景是深色山坡", caption: "风很大，等了四十分钟才看清山顶。", width: 1200, height: 1500, sky: ["#7c93a8", "#bccad3", "#e9ecea"], ridges: ["#e4eaec", "#aebcc6", "#71838f", "#3f4e57"], extra: "snow", seed: 23 },
  { id: "terrace", title: "梯田薄雾", alt: "一层层绿色山丘，雾气在中间", caption: "从南坡的观景台往下看。", width: 1600, height: 900, sky: ["#cfd8c4", "#e9ead5", "#f6f0dc"], ridges: ["#b9c5a6", "#92a67f", "#6b855d", "#476043", "#2c412f"], sun: { x: 0.74, y: 0.2, r: 0.026, fill: "#fffbe6" }, extra: "birds", seed: 37 },
  { id: "town", title: "入夜的旧城", alt: "夜空下亮着灯的楼房", caption: "屋顶上的长曝光。", width: 1100, height: 1100, sky: ["#171b33", "#38325a", "#8d5a68"], ridges: ["#3a3454", "#1b1a2b"], sun: { x: 0.76, y: 0.2, r: 0.04, fill: "#f7ead0" }, extra: "town", seed: 41 },
  { id: "dune", title: "沙丘", alt: "陶土色的沙丘与大太阳", caption: "正午，影子最短的时候。", width: 1800, height: 1000, sky: ["#e8b98f", "#f2d2a9", "#f9e6c8"], ridges: ["#d99a6c", "#c27a4d", "#a45d38", "#7c4128"], sun: { x: 0.27, y: 0.26, r: 0.045, fill: "#fff5dc" }, extra: "dunes", seed: 53 },
  { id: "reeds", title: "芦苇荡", alt: "水边的芦苇，太阳刚升起", caption: "河口，涨潮前。", width: 1100, height: 1400, sky: ["#94a9ad", "#e3c9a7", "#f7e3bd"], ridges: ["#a7a48f", "#6f7566"], sun: { x: 0.36, y: 0.37, r: 0.05, fill: "#fff3cf" }, water: "#a4a08c", extra: "reeds", seed: 67 },
  { id: "night", title: "银河下的湖", alt: "满天星星倒映在湖边", caption: "没有月亮的一夜。", width: 1600, height: 1000, sky: ["#0d1428", "#22315a", "#58648a"], ridges: ["#2b3659", "#19213c", "#0e1426"], water: "#1c2747", extra: "stars", seed: 79 },
  { id: "autumn", title: "秋山", alt: "橙红色的秋日山丘", caption: "同一条路，和春天那张对照着看。", width: 1500, height: 1125, sky: ["#a9b7bd", "#ead8bb", "#f7e6c6"], ridges: ["#d6a271", "#bd7343", "#8f4a2c", "#56301f"], extra: "birds", seed: 97 },
  { id: "harbour", title: "清晨的港", alt: "浅蓝色的港口，远处是山", caption: "渔船还没回来。", width: 1700, height: 850, sky: ["#a8c1cc", "#dbe3dd", "#f7ead3"], ridges: ["#a9bac0", "#7d949e", "#526b78"], sun: { x: 0.68, y: 0.38, r: 0.022, fill: "#fff8e4" }, water: "#9fb4ba", extra: "boat", seed: 113 },
];

export const pictures: PictureItem[] = scenes.map((scene) => ({
  id: scene.id, src: draw(scene), title: scene.title, alt: scene.alt, caption: scene.caption, width: scene.width, height: scene.height, tint: scene.sky[1],
}));

/** 同一张图调色之前。 */
export const uncoloured = draw(scenes[0], true);

/** 几百张时看滚动是否顺：同样几种构图，换种子和名字。 */
export const manyPictures = (count: number): PictureItem[] => Array.from({ length: count }, (_, index) => {
  const scene = scenes[index % scenes.length];
  const small = { ...scene, width: Math.round(scene.width / 4), height: Math.round(scene.height / 4), seed: scene.seed + index * 7, extra: undefined };
  return {
    id: `many-${index}`, src: draw(small), alt: `${scene.title}，第 ${index + 1} 张`, title: `${scene.title} ${index + 1}`,
    width: small.width, height: small.height, tint: scene.sky[1],
  };
});

/** 解不开的图，用来看出错的样子。 */
export const brokenPicture = "data:image/png;base64,AAAA";
