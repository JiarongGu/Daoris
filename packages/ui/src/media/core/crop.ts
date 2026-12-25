import { coverScale, turned } from "./geometry.ts";
import type { Rect, Size } from "./types.ts";

/** 一次裁剪。x、y、width、height 是转过之后的图上的像素。 */
export interface CropValue extends Rect {
  /** 顺时针转了几个九十度，0 到 3。 */
  turns: number;
  flipX: boolean;
  flipY: boolean;
  /** 校正倾斜，角度，-45 到 45。图会稍微放大，四角不露白。 */
  tilt: number;
}

export interface CropOutput {
  type?: "image/png" | "image/jpeg" | "image/webp";
  /** 0 到 1，只对 jpeg 和 webp 有用。默认 0.92。 */
  quality?: number;
  /** 长边最多多少像素，超过就等比缩小。 */
  longest?: number;
  /** 裁成圆形，四角透明。只适合 png 和 webp。 */
  round?: boolean;
}

/** 还是整张原图，没裁、没转、没翻、没校正。 */
export const isWhole = (value: CropValue, natural: Size): boolean =>
  value.turns === 0 && !value.flipX && !value.flipY && !value.tilt && value.width >= natural.width && value.height >= natural.height;

/** 让看到的画面左右或上下翻转。图转过时，看到的左右就是原图的上下。 */
export function flipCrop(value: CropValue, axis: "x" | "y", natural: Size): CropValue {
  const size = turned(natural, value.turns);
  const swap = value.turns % 2 !== 0;
  const horizontal = axis === "x";
  const flipsX = horizontal !== swap;
  return {
    ...value,
    x: horizontal ? size.width - value.x - value.width : value.x,
    y: horizontal ? value.y : size.height - value.y - value.height,
    flipX: flipsX ? !value.flipX : value.flipX,
    flipY: flipsX ? value.flipY : !value.flipY,
    tilt: value.tilt ? -value.tilt : 0,
  };
}

/** 转九十度，框跟着画面一起转。 */
export function turnCrop(value: CropValue, step: 1 | -1, natural: Size): CropValue {
  const size = turned(natural, value.turns);
  const box = step === 1
    ? { x: size.height - value.y - value.height, y: value.x }
    : { x: value.y, y: size.width - value.x - value.width };
  return { ...value, ...box, width: value.height, height: value.width, turns: (value.turns + step + 4) % 4 };
}

/** 按裁剪结果画出一张新图。原图不动。 */
export async function renderCrop(src: string, value: CropValue, { type = "image/png", quality = 0.92, longest, round }: CropOutput = {}): Promise<Blob> {
  const image = new Image();
  // 别处来的图要对方允许才能读出像素，不允许时在这里就会失败
  if (/^https?:/i.test(src)) image.crossOrigin = "anonymous";
  image.src = src;
  await image.decode();
  const natural = { width: image.naturalWidth, height: image.naturalHeight };
  const size = turned(natural, value.turns);
  const scale = longest ? Math.min(1, longest / Math.max(value.width, value.height)) : 1;
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(value.width * scale));
  canvas.height = Math.max(1, Math.round(value.height * scale));
  const context = canvas.getContext("2d");
  if (!context) throw new Error("no 2d context");
  context.imageSmoothingQuality = "high";
  if (round) {
    context.beginPath();
    context.ellipse(canvas.width / 2, canvas.height / 2, canvas.width / 2, canvas.height / 2, 0, 0, Math.PI * 2);
    context.clip();
  } else if (type === "image/jpeg") {
    // jpeg 没有透明，不铺白底会变成黑的
    context.fillStyle = "#fff";
    context.fillRect(0, 0, canvas.width, canvas.height);
  }
  const cover = coverScale(size, value.tilt);
  context.scale(canvas.width / value.width, canvas.height / value.height);
  context.translate(size.width / 2 - value.x, size.height / 2 - value.y);
  context.rotate(value.tilt * Math.PI / 180);
  context.scale(cover, cover);
  context.rotate(value.turns * Math.PI / 2);
  context.scale(value.flipX ? -1 : 1, value.flipY ? -1 : 1);
  context.drawImage(image, -natural.width / 2, -natural.height / 2, natural.width, natural.height);
  return new Promise((resolve, reject) => {
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error("empty image"))), type, quality);
  });
}
