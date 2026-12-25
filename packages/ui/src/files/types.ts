import type { ReactNode } from "react";

/** 时间：毫秒数、ISO 字符串或 Date，三种都收。 */
export type FileTime = number | string | Date;

export type FileKind =
  | "folder"
  | "image"
  | "video"
  | "audio"
  | "document"
  | "pdf"
  | "sheet"
  | "slides"
  | "text"
  | "code"
  | "design"
  | "model"
  | "font"
  | "archive"
  | "other";

/** 分类色的序号，对应 --du-hue-1 到 --du-hue-8。 */
export type FileHue = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;

export interface FileTag {
  id: string;
  label: string;
  hue?: FileHue;
}

/** 文件此刻的处境。没有特别情况就不写。 */
export type FileStatus = "syncing" | "synced" | "cloud" | "modified" | "failed" | "missing";

export interface FileEntry {
  id: string;
  /** 带扩展名的全名。 */
  name: string;
  /** 不写则按扩展名推断。 */
  kind?: FileKind;
  /** 字节数。文件夹可以不写。 */
  size?: number;
  /** 文件夹里有几项。 */
  count?: number;
  createdAt?: FileTime;
  modifiedAt?: FileTime;
  owner?: string;
  /** 缩略图地址。加载失败时退回类型图标。 */
  thumbnail?: string;
  thumbnailAlt?: string;
  /** 自己画的预览，优先于缩略图。 */
  cover?: ReactNode;
  width?: number;
  height?: number;
  /** 影音时长，秒。 */
  duration?: number;
  tags?: readonly FileTag[];
  favorite?: boolean;
  /** 锁住后不能改名、移动、删除。 */
  locked?: boolean;
  /** 为什么锁住，悬停时显示。 */
  lockedReason?: string;
  status?: FileStatus;
  /** 对处境的补充说明，例如失败原因。 */
  statusText?: string;
  /** 正在同步时的进度，0 到 1。 */
  progress?: number;
  /** 文件夹的颜色。 */
  hue?: FileHue;
  /** 键入定位和筛选时额外匹配的文字，例如拼音首字母。 */
  searchText?: string;
  note?: string;
}

export type FileSortKey = "name" | "modified" | "created" | "size" | "kind" | "owner" | "manual";

export interface FileSort {
  key: FileSortKey;
  direction: "asc" | "desc";
}

export type FileGrouping = "none" | "kind" | "modified" | "owner";

export type FileLayout = "grid" | "list" | "details";

export type FileTileSize = "sm" | "md" | "lg";

/** 路径上的一级。 */
export interface PathSegment {
  id: string;
  name: string;
  icon?: ReactNode;
  /** 同级的其他位置，点分隔符时列出。 */
  siblings?: readonly { id: string; name: string }[];
  /** 不能把文件放到这里。 */
  locked?: boolean;
}

/** 从系统或浏览器外面拖进来、粘贴进来的东西。组件只转交，不读取内容。 */
export interface OutsideFiles {
  files: File[];
  /** 拖进来的文件夹名。内容由应用自己决定怎么取。 */
  folders: string[];
}

export interface FileMoveEvent {
  ids: readonly string[];
  entries: readonly FileEntry[];
  /** 目标文件夹。null 表示当前打开的这一层。 */
  targetId: string | null;
  /** 按着 Ctrl（Mac 上是 Option）放下，表示复制。 */
  copy: boolean;
}

export interface FileReorderEvent {
  ids: readonly string[];
  /** 放到谁的前面。null 表示最后。 */
  beforeId: string | null;
  /** 放好之后的完整顺序。 */
  order: readonly string[];
}
