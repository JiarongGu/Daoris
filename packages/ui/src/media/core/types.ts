import type { ReactNode } from "react";

export interface Size {
  width: number;
  height: number;
}

export interface Point {
  x: number;
  y: number;
}

export interface Rect extends Point, Size {}

/** 一段时间，单位秒。 */
export interface Span {
  start: number;
  end: number;
}

export type MediaKind = "image" | "audio" | "video" | "other";

/** 相册、胶片条和灯箱共用的一张图。 */
export interface PictureItem {
  id: string;
  /** 原图地址，灯箱里用它。 */
  src: string;
  /** 缩略图地址；不给就用原图。 */
  thumb?: string;
  /** 看不见图时读到的话。 */
  alt: string;
  title?: string;
  /** 灯箱里标题下面的说明。 */
  caption?: ReactNode;
  width: number;
  height: number;
  /** 图还没到时的底色，最好取自画面。 */
  tint?: string;
  /** 右下角的一小段字，例如“3 张”“4K”。 */
  badge?: ReactNode;
}

export type MarkerTone = "accent" | "neutral" | "success" | "warning" | "danger" | "info";

/** 时间轴上的一个标记；有 end 时标的是一段。 */
export interface Marker {
  id: string;
  time: number;
  end?: number;
  label: string;
  tone?: MarkerTone;
  /** 谁留的，显示在标记列表里。 */
  author?: string;
}

export interface Chapter {
  id: string;
  start: number;
  title: string;
}

export interface Cue extends Span {
  id: string;
  text: string;
  speaker?: string;
}

/** 一条可以选用的字幕。 */
export interface CaptionTrack {
  id: string;
  label: string;
  /** BCP 47 语言标记，读屏按它发音。 */
  language?: string;
  cues: Cue[];
}
