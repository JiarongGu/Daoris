import { inferKind } from "../../files/format.ts";
import type { CaptionTrack, MediaKind } from "./types.ts";
import type { Peaks } from "./peaks.ts";

export type AssetStatus = "ready" | "loading" | "uploading" | "failed" | "missing";

/** 一份媒体素材。 */
export interface MediaAsset {
  id: string;
  name: string;
  kind: MediaKind;
  src?: string;
  /** 封面或缩略图。 */
  thumb?: string;
  /** MIME 类型。 */
  type?: string;
  bytes?: number;
  width?: number;
  height?: number;
  /** 秒。 */
  duration?: number;
  peaks?: Peaks;
  tracks?: readonly CaptionTrack[];
  /** 默认 ready。 */
  status?: AssetStatus;
  /** 上传进度，0 到 1。 */
  progress?: number;
  /** 出错的原因，说给人听；不给就用一句默认的话。 */
  problem?: string;
  /** 添加时间，已经写成给人看的样子。 */
  added?: string;
}

/** 这份文件在这里能怎么放：看图、听、看视频，其余都是 other。类型的认法和文件列表是同一份。 */
export function kindOf(type: string, name = ""): MediaKind {
  const kind = inferKind(name, type);
  return kind === "image" || kind === "audio" || kind === "video" ? kind : "other";
}

function probe(kind: "audio" | "video", src: string): Promise<Pick<MediaAsset, "duration" | "width" | "height">> {
  return new Promise((resolve, reject) => {
    const element = document.createElement(kind);
    const done = () => {
      element.removeAttribute("src");
      element.load();
    };
    element.preload = "metadata";
    element.onloadedmetadata = () => {
      const facts: Pick<MediaAsset, "duration" | "width" | "height"> = {};
      if (Number.isFinite(element.duration)) facts.duration = element.duration;
      if (element instanceof HTMLVideoElement && element.videoWidth) Object.assign(facts, { width: element.videoWidth, height: element.videoHeight });
      element.onerror = null;
      resolve(facts);
      done();
    };
    element.onerror = () => {
      element.onerror = null;
      reject(new Error("unreadable"));
    };
    element.src = src;
  });
}

let serial = 0;

/**
 * 从选中或拖入的文件得到一份素材，尺寸和时长在本机读出，文件不离开这台电脑。
 * 用完调用 releaseAsset 放掉占用的内存。
 */
export async function describeFile(file: File): Promise<MediaAsset> {
  serial += 1;
  const src = URL.createObjectURL(file);
  const kind = kindOf(file.type, file.name);
  const asset: MediaAsset = {
    id: `file-${file.lastModified}-${serial}`, name: file.name, kind, src, type: file.type || undefined, bytes: file.size, status: "ready",
  };
  try {
    if (kind === "image") {
      const image = new Image();
      image.src = src;
      await image.decode();
      return { ...asset, width: image.naturalWidth || undefined, height: image.naturalHeight || undefined };
    }
    if (kind === "audio" || kind === "video") return { ...asset, ...await probe(kind, src) };
    return asset;
  } catch {
    return { ...asset, status: "failed" };
  }
}

export function releaseAsset(asset: MediaAsset): void {
  if (asset.src?.startsWith("blob:")) URL.revokeObjectURL(asset.src);
}
