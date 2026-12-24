import { peaksFrom } from "../core/peaks.ts";
import type { CaptionTrack, Chapter, Cue, Marker } from "../core/types.ts";
import type { PaintFrame } from "../VideoPlayer.tsx";
import { dice } from "./pictures.ts";

/* 示例的声音和画面也在本机现做：一段五声音阶的小曲，和一段跟着时间走的动画。 */

const rate = 16000;
export const length = 48;

export interface Sample {
  url: string;
  bytes: number;
  peaks: Float32Array;
}

function compose(): Float32Array {
  const random = dice(2026);
  const sound = new Float32Array(rate * length);
  const strike = (at: number, pitch: number, loud: number, hold: number) => {
    const from = Math.floor(at * rate);
    const count = Math.min(sound.length - from, Math.floor(hold * rate));
    for (let index = 0; index < count; index += 1) {
      const time = index / rate;
      const fade = Math.min(1, time * 90) * Math.exp(-time * 3.2 / hold) * Math.min(1, (count - index) / 400);
      const turn = Math.PI * 2 * pitch * time;
      sound[from + index] += loud * fade * (Math.sin(turn) + 0.32 * Math.sin(turn * 2) * Math.exp(-time * 4) + 0.12 * Math.sin(turn * 3.01) * Math.exp(-time * 9));
    }
  };
  const scale = [220, 246.94, 293.66, 329.63, 392, 440, 493.88, 587.33, 659.26];
  let step = 4;
  for (let beat = 0; beat < length * 2 - 4; beat += 1) {
    const at = beat / 2;
    // 每十二秒一段：起、承、转、合，中间有停顿，波形才有起伏
    const part = Math.floor(at / 12);
    const within = at % 12;
    const strength = [0.16, 0.24, 0.3, 0.2][part] * (within > 10.5 ? 0.35 : 1);
    if (beat % 8 === 0) strike(at, scale[[0, 2, 3, 0][part]] / 2, strength * 1.2, 3.4);
    if (random() < [0.5, 0.72, 0.86, 0.5][part]) {
      step = Math.max(0, Math.min(scale.length - 1, step + Math.round((random() - 0.5) * 4)));
      strike(at, scale[step], strength, 1.5);
      if (part === 2 && random() > 0.5) strike(at + 0.25, scale[Math.min(scale.length - 1, step + 2)], strength * 0.6, 1);
    }
  }
  return sound;
}

function wav(sound: Float32Array): Blob {
  const view = new DataView(new ArrayBuffer(44 + sound.length * 2));
  const write = (at: number, text: string) => [...text].forEach((letter, index) => view.setUint8(at + index, letter.charCodeAt(0)));
  write(0, "RIFF");
  view.setUint32(4, 36 + sound.length * 2, true);
  write(8, "WAVEfmt ");
  view.setUint32(16, 16, true);
  view.setUint16(20, 1, true);
  view.setUint16(22, 1, true);
  view.setUint32(24, rate, true);
  view.setUint32(28, rate * 2, true);
  view.setUint16(32, 2, true);
  view.setUint16(34, 16, true);
  write(36, "data");
  view.setUint32(40, sound.length * 2, true);
  sound.forEach((level, index) => view.setInt16(44 + index * 2, Math.max(-1, Math.min(1, level)) * 32767, true));
  return new Blob([view], { type: "audio/wav" });
}

let made: Sample | undefined;

/** 第一次要用时才合成，之后一直用同一份。 */
export function sample(): Sample {
  if (!made) {
    const sound = compose();
    const blob = wav(sound);
    made = { url: URL.createObjectURL(blob), bytes: blob.size, peaks: peaksFrom([sound], 1200) };
  }
  return made;
}

/** 打不开的声音，用来看出错的样子。 */
export const brokenSound = "data:audio/wav;base64,AAAA";

export const chapters: Chapter[] = [
  { id: "dawn", start: 0, title: "清晨" },
  { id: "noon", start: 12, title: "正午" },
  { id: "dusk", start: 24, title: "黄昏" },
  { id: "night", start: 36, title: "入夜" },
];

const lines: [number, number, string, string?][] = [
  [0.8, 4.6, "这段片子只有四十八秒，讲的是同一片海的一天。", "旁白"],
  [5, 8.8, "天刚亮，雾还没散。", "旁白"],
  [9.2, 12.4, "船先醒，然后才是人。", "老周"],
  [13, 17, "到了正午，影子缩到脚底下。", "旁白"],
  [17.4, 21.6, "这时候出海，回来脸上能刮下盐来。", "老周"],
  [22, 25, "他笑了一下，没有往下说。", "旁白"],
  [25.6, 30, "黄昏是最好拍的，也是最短的。", "旁白"],
  [30.4, 34.6, "太阳一贴到水面，你就只剩三分钟。", "老周"],
  [36.6, 40.4, "入夜以后，港口反而亮起来。", "旁白"],
  [41, 45.8, "明天还来吗？\n来。", "老周"],
];

export const cues: Cue[] = lines.map(([start, end, text, speaker], index) => ({ id: `line-${index + 1}`, start, end, text, speaker }));

const english = [
  "Forty-eight seconds: one day on the same sea.", "First light. The mist is still here.", "The boats wake first, then the people.",
  "By noon the shadows have shrunk underfoot.", "Go out now and you scrape salt off your face.", "He smiled and left it there.",
  "Dusk is the best hour to film, and the shortest.", "Once the sun touches the water you have three minutes.",
  "After dark the harbour lights up.", "Back tomorrow?\nYes.",
];

export const englishTrack: CaptionTrack = {
  id: "en", label: "English", language: "en", cues: cues.map((cue, index) => ({ id: `en-${index + 1}`, start: cue.start, end: cue.end, text: english[index] })),
};

export const notes: Marker[] = [
  { id: "a", time: 6.4, label: "雾再浓一点", tone: "info", author: "小林" },
  { id: "b", time: 19.2, end: 23.4, label: "这一段可以剪短", tone: "warning", author: "小林" },
  { id: "c", time: 31, label: "这里换近景", tone: "accent", author: "阿青" },
];

const colours: [number, string, string, string][] = [
  [0, "#7f93a6", "#e9cfae", "#8a99a0"], [12, "#79a9c4", "#dcebea", "#6f9fb0"], [24, "#67688c", "#f0a67a", "#846b7c"],
  [36, "#141a34", "#46406c", "#1b2342"], [48, "#0d1226", "#2a2f55", "#121830"],
];

const mix = (from: string, to: string, share: number) => {
  const channel = (text: string, at: number) => Number.parseInt(text.slice(at, at + 2), 16);
  return `rgb(${[1, 3, 5].map((at) => Math.round(channel(from, at) + (channel(to, at) - channel(from, at)) * share)).join(" ")})`;
};

const stars = (() => {
  const random = dice(5);
  return Array.from({ length: 90 }, () => ({ x: random(), y: random() * 0.5, r: 0.4 + random() * 1.2, phase: random() * 6 }));
})();

/** 同一秒画出来总是同一帧，所以拖动和预览都对得上。 */
export const seaDay: PaintFrame = (context, time, { width: w, height: h }) => {
  const at = Math.max(0, colours.findLastIndex(([start]) => start <= time));
  const [from, ...now] = colours[at];
  const [to, ...next] = colours[Math.min(colours.length - 1, at + 1)];
  const share = to > from ? Math.min(1, (time - from) / (to - from)) : 0;
  const [top, low, sea] = now.map((colour, index) => mix(colour, next[index], share));
  const horizon = h * 0.62;

  const sky = context.createLinearGradient(0, 0, 0, horizon);
  sky.addColorStop(0, top);
  sky.addColorStop(1, low);
  context.fillStyle = sky;
  context.fillRect(0, 0, w, horizon);

  const night = Math.max(0, Math.min(1, (time - 32) / 6));
  if (night > 0) {
    context.fillStyle = "#fff6df";
    for (const star of stars) {
      context.globalAlpha = night * (0.5 + 0.5 * Math.sin(time * 1.6 + star.phase));
      context.beginPath();
      context.arc(star.x * w, star.y * h, star.r * w / 640, 0, Math.PI * 2);
      context.fill();
    }
    context.globalAlpha = 1;
  }

  const travel = time / 36;
  const sun = { x: w * (0.12 + travel * 0.72), y: horizon - Math.sin(Math.min(1, travel) * Math.PI) * h * 0.46 + Math.max(0, travel - 1) * h * 0.5, r: w * 0.032 };
  context.save();
  context.beginPath();
  context.rect(0, 0, w, horizon);
  context.clip();
  context.fillStyle = "#fff1cf";
  context.globalAlpha = 0.18;
  context.beginPath();
  context.arc(sun.x, sun.y, sun.r * 2.4, 0, Math.PI * 2);
  context.fill();
  context.globalAlpha = 1;
  context.beginPath();
  context.arc(sun.x, sun.y, sun.r, 0, Math.PI * 2);
  context.fill();
  [[0.3, 0.12, 0.32], [0.62, 0.085, 0.5]].forEach(([middle, tall, alpha]) => {
    context.fillStyle = `rgb(38 40 62 / ${alpha})`;
    context.beginPath();
    context.moveTo(0, horizon);
    for (let x = 0; x <= 1.001; x += 0.02) {
      context.lineTo(x * w, horizon - h * tall * (Math.exp(-(((x - middle) / 0.24) ** 2)) + 0.14 * Math.sin(x * 21 + middle * 9) + 0.18));
    }
    context.lineTo(w, horizon);
    context.fill();
  });
  context.restore();

  context.fillStyle = sea;
  context.fillRect(0, horizon, w, h - horizon);
  for (let row = 0; row < 16; row += 1) {
    const depth = row / 16;
    const y = horizon + 3 + (h - horizon) * depth ** 1.4;
    context.fillStyle = `rgb(255 244 218 / ${0.3 - depth * 0.17})`;
    for (let index = 0; index < 5; index += 1) {
      const wide = w * (0.03 + 0.05 * depth) * (1 + 0.5 * Math.sin(time * 0.9 + index * 2 + row));
      const x = ((index * 0.23 + row * 0.137 + time * 0.006 * (1 + depth)) % 1.1) * w;
      context.fillRect(x - wide / 2, y, wide, 1 + depth * 2);
    }
  }

  const boat = { x: w * (0.24 + time * 0.0098), y: horizon + h * 0.13 + Math.sin(time * 1.3) * h * 0.006, s: w / 640 };
  context.save();
  context.translate(boat.x, boat.y);
  context.rotate(Math.sin(time * 1.1) * 0.025);
  context.scale(boat.s, boat.s);
  context.fillStyle = "#2c2836";
  context.beginPath();
  context.moveTo(-38, 0);
  context.quadraticCurveTo(0, 13, 40, -1);
  context.quadraticCurveTo(28, 17, 0, 17);
  context.quadraticCurveTo(-28, 17, -38, 0);
  context.fill();
  context.beginPath();
  context.moveTo(0, 3);
  context.lineTo(0, -56);
  context.quadraticCurveTo(30, -26, 28, -4);
  context.fill();
  if (night > 0) {
    context.globalAlpha = night;
    context.fillStyle = "#ffcf83";
    context.beginPath();
    context.arc(-20, -7, 3.4, 0, Math.PI * 2);
    context.fill();
  }
  context.restore();
};
