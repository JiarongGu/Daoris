import type { CSSProperties, ReactNode } from "react";
import { Spinner } from "../foundation/spinner.tsx";
import { ProgressRing } from "../foundation/loading.tsx";
import { describeKind, formatBytes, formatFullTime, formatWhen, kindOf } from "./format.ts";
import { Icon } from "./icons.tsx";
import type { FileEntry, FileHue, FileSortKey, FileStatus, FileTag, FileTime } from "./types.ts";
import "./base.css";
import "./view.css";

export type FileColumnId = "name" | "modified" | "created" | "size" | "kind" | "owner" | "tags" | "status";

export interface FileColumn {
  id: string;
  label: string;
  /** 初始宽度，像素。名字那一列占剩下的，不用写。 */
  width?: number;
  align?: "start" | "end";
  /** 点表头按什么排。不写就不能排。 */
  sortKey?: FileSortKey;
  /** 窄的时候谁先让位：数字大的先藏，0 一直留着。 */
  priority?: number;
  render: (entry: FileEntry, context: { now: FileTime }) => ReactNode;
}

export function hueVars(hue: FileHue | undefined): CSSProperties | undefined {
  return hue === undefined ? undefined : ({ "--du-files-hue": `var(--du-hue-${hue})`, "--du-files-hue-soft": `var(--du-hue-${hue}-soft)` } as CSSProperties);
}

export function Tag({ tag, onRemove }: { tag: FileTag; onRemove?: () => void }) {
  return (
    <span className="du-files-tag" style={hueVars(tag.hue)}>
      <span>{tag.label}</span>
      {onRemove && (
        <button type="button" aria-label={`去掉标签“${tag.label}”`} title="去掉" onClick={onRemove}>
          <Icon name="close" size="xs" />
        </button>
      )}
    </span>
  );
}

const statusWords: Record<FileStatus, string> = {
  syncing: "正在同步",
  synced: "已同步",
  cloud: "仅在云端",
  modified: "有改动未同步",
  failed: "没有同步成",
  missing: "找不到原文件",
};

/** 处境的图标，必要时带字。图标总有文字说明。 */
export function StatusMark({ entry, words }: { entry: Pick<FileEntry, "status" | "statusText" | "progress">; words?: boolean }) {
  const { status } = entry;
  if (!status) return null;
  const word = statusWords[status];
  const percent = status === "syncing" && entry.progress !== undefined ? ` ${Math.round(entry.progress * 100)}%` : "";
  const mark =
    status === "syncing" ? (
      entry.progress === undefined ? <Spinner size="sm" /> : <ProgressRing label={word} value={Math.round(entry.progress * 100)} size={14} thickness={2} />
    ) : (
      <Icon name={status === "synced" ? "check" : status === "cloud" ? "cloud" : status === "modified" ? "sync" : "warning"} size="sm" />
    );
  return (
    <span className="du-files-status" data-status={status} title={entry.statusText ?? word}>
      {mark}
      {words ? <span>{word + percent}</span> : <span className="du-foundation-hidden">{entry.statusText ?? word}</span>}
    </span>
  );
}

/** 文件夹说几项，文件说多大。 */
export function extent(entry: FileEntry): string {
  if (kindOf(entry) === "folder") return entry.count === undefined ? "—" : entry.count === 0 ? "空" : `${entry.count} 项`;
  return formatBytes(entry.size);
}

export const builtInColumns: Record<FileColumnId, FileColumn> = {
  name: { id: "name", label: "名称", sortKey: "name", priority: 0, render: (entry) => entry.name },
  modified: {
    id: "modified",
    label: "修改时间",
    width: 132,
    sortKey: "modified",
    priority: 2,
    render: (entry, { now }) => <span title={formatFullTime(entry.modifiedAt)}>{formatWhen(entry.modifiedAt, now)}</span>,
  },
  created: {
    id: "created",
    label: "创建时间",
    width: 132,
    sortKey: "created",
    priority: 5,
    render: (entry, { now }) => <span title={formatFullTime(entry.createdAt)}>{formatWhen(entry.createdAt, now)}</span>,
  },
  size: { id: "size", label: "大小", width: 88, align: "end", sortKey: "size", priority: 1, render: extent },
  kind: { id: "kind", label: "类型", width: 112, sortKey: "kind", priority: 3, render: describeKind },
  owner: { id: "owner", label: "谁放的", width: 96, sortKey: "owner", priority: 4, render: (entry) => entry.owner ?? "—" },
  tags: {
    id: "tags",
    label: "标签",
    width: 160,
    priority: 6,
    render: (entry) => (entry.tags?.length ? <span className="du-files-tags-line">{entry.tags.map((tag) => <Tag key={tag.id} tag={tag} />)}</span> : null),
  },
  status: { id: "status", label: "同步", width: 124, priority: 4, render: (entry) => <StatusMark entry={entry} words /> },
};

export function resolveColumns(columns: readonly (FileColumnId | FileColumn)[]): FileColumn[] {
  const list = columns.map((column) => (typeof column === "string" ? builtInColumns[column] : column));
  /* 名字总在第一列，没写也补上。 */
  return [list.find((column) => column.id === "name") ?? builtInColumns.name, ...list.filter((column) => column.id !== "name")];
}

/** 放不下时按 priority 从大到小藏，直到名字还剩 least 像素。 */
export function fitColumns(columns: readonly FileColumn[], widths: Readonly<Record<string, number>>, room: number, least = 200): FileColumn[] {
  if (room <= 0) return [...columns];
  const shown = [...columns];
  const need = () => shown.reduce((sum, column) => sum + (column.id === "name" ? least : (widths[column.id] ?? column.width ?? 120)), 0);
  while (need() > room) {
    let worst = -1;
    shown.forEach((column, index) => {
      const rank = column.priority ?? 3;
      if (rank > 0 && (worst === -1 || rank >= (shown[worst]?.priority ?? 3))) worst = index;
    });
    if (worst === -1) break;
    shown.splice(worst, 1);
  }
  return shown;
}
