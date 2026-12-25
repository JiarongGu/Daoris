import type { ReactNode } from "react";
import type { IconSource } from "./core/foundation.ts";

/** 时间一律收毫秒数、Date 或 ISO 字符串。 */
export type When = number | string | Date;

/** 谁做的。人和助手画法不同，名字由应用给。 */
export interface Actor {
  name: string;
  kind?: "person" | "agent";
  /** 自己的头像；不给就用名字的一个字。 */
  avatar?: ReactNode;
}

/** 内置的产物种类。应用可以用自己的字符串，再在 ArtifactsProvider 的 kinds 里给它图标和叫法。 */
export type ArtifactKind =
  | "document" | "code" | "page" | "app" | "image" | "diagram" | "slides" | "sheet" | "data" | "audio" | "video"
  | (string & {});

export interface KindLook {
  label: string;
  icon: IconSource;
}

/**
 * 产物此刻的情形。
 *   generating 正在写   ready 可以看   failed 没做成   stopped 中途停下   blocked 被策略或权限拦下
 */
export type ArtifactStatus = "generating" | "ready" | "failed" | "stopped" | "blocked";

export interface ArtifactVersion {
  id: string;
  /** 第几版。不给就按数组顺序从 1 数。 */
  number?: number;
  at?: When;
  by?: Actor;
  /** 这一版改了什么，一句话。 */
  summary?: string;
  /** 促成这一版的那句话。 */
  request?: string;
  /** 起过名字的版本，历史里会更显眼。 */
  name?: string;
  changes?: { added: number; removed: number };
  /** 从哪一版恢复来的。 */
  restoredFrom?: string;
  /** 正在对外分享的就是这一版。 */
  published?: boolean;
  /** 这一版自己有问题，例如打不开。 */
  problem?: string;
}

export interface ArtifactSummary {
  id: string;
  title: string;
  kind: ArtifactKind;
  /** 语言或格式，例如 TSX、SVG、Markdown。跟在种类后面。 */
  format?: string;
  status?: ArtifactStatus;
  updatedAt?: When;
}

export interface Artifact extends ArtifactSummary {
  /** 从旧到新。最后一个是最新的。 */
  versions: ArtifactVersion[];
}

/** 生成进度。value 给 0 到 1；不知道总量就不给。 */
export interface GenerationProgress {
  /** 正在做的这一步，例如“正在写页面结构”。 */
  label?: string;
  value?: number;
  /** 已经写了多少，例如“128 行”。 */
  detail?: string;
}

/** 预览里跑出来的问题。 */
export interface RuntimeProblem {
  id: string;
  message: string;
  /** 文件与位置，例如 app.tsx:42。 */
  source?: string;
  stack?: string;
  /** 同样的问题出现了几次。 */
  count?: number;
}

/** 内容上的一块区域，四个数都是 0 到 1 的比例，跟缩放无关。 */
export interface Area {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** 视口里的一块矩形，像素。DOMRect 可以直接给。 */
export interface Rect {
  left: number;
  top: number;
  width: number;
  height: number;
}

/** 被选中、要拿去说事的内容。 */
export interface ContentTarget {
  id: string;
  kind: "text" | "element" | "area" | "slide" | "lines";
  /** 给人看的短名字，例如“标题”“第 3 页”“12–18 行”。 */
  label: string;
  /** 选中的文字，或元素里的文字。 */
  text?: string;
  /** 元素的选择器或文件位置，交给助手定位用。 */
  locator?: string;
  area?: Area;
}

/** 一次修改请求。target 为空时是对整个产物说的。 */
export interface RevisionRequest {
  text: string;
  targets: ContentTarget[];
  /** 从快捷动作来的，写明是哪一个。 */
  action?: string;
}

export type RevisionStatus = "queued" | "working" | "done" | "failed" | "cancelled";

export interface Revision extends RevisionRequest {
  id: string;
  status: RevisionStatus;
  at?: When;
  /** 助手对这次修改的回话。 */
  reply?: string;
  problem?: string;
  /** 做成了哪一版。 */
  versionId?: string;
}

export interface AnnotationReply {
  id: string;
  by: Actor;
  text: string;
  at?: When;
}

export interface Annotation {
  id: string;
  target: ContentTarget;
  text: string;
  by: Actor;
  at?: When;
  /** open 还没处理   sent 已交给助手   resolved 解决了   lost 批注的地方已经不在了 */
  status?: "open" | "sent" | "resolved" | "lost";
  replies?: AnnotationReply[];
}
