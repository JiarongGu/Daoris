import { useFileWords, type FileWords } from "./words.ts";
import { Tag as Label } from "../foundation/Status.tsx";
import type { CSSProperties, ReactNode } from "react";
import { Spinner } from "../foundation/Spinner.tsx";
import { ProgressRing } from "../foundation/Loading.tsx";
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

export const Tag = ({ tag, onRemove }: { tag: FileTag; onRemove?: () => void }) =>
  {
  const w = useFileWords();
  return <Label size="sm" hue={tag.hue} onRemove={onRemove} removeLabel={w.removeTag(tag.label)}>{tag.label}</Label>;
};

const statusWords = (w: FileWords): Record<FileStatus, string> => ({
  syncing: w.syncing,
  synced: w.synced,
  cloud: w.cloudOnly,
  modified: w.unsynced,
  failed: w.syncFailed,
  missing: w.originalLost,
});

/** 处境的图标，必要时带字。图标总有文字说明。 */
export function StatusMark({ entry, words }: { entry: Pick<FileEntry, "status" | "statusText" | "progress">; words?: boolean }) {
  const w = useFileWords();
  const { status } = entry;
  if (!status) return null;
  const word = statusWords(w)[status];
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
export function extent(w: FileWords, entry: FileEntry): string {
  if (kindOf(entry) === "folder") return entry.count === undefined ? "—" : entry.count === 0 ? w.empty : w.itemCount(entry.count);
  return formatBytes(entry.size);
}

export const builtInColumns = (w: FileWords): Record<FileColumnId, FileColumn> => ({
  name: { id: "name", label: w.name, sortKey: "name", priority: 0, render: (entry) => entry.name },
  modified: {
    id: "modified",
    label: w.modifiedAt,
    width: 132,
    sortKey: "modified",
    priority: 2,
    render: (entry, { now }) => <span title={formatFullTime(w, entry.modifiedAt)}>{formatWhen(w, entry.modifiedAt, now)}</span>,
  },
  created: {
    id: "created",
    label: w.createdAt,
    width: 132,
    sortKey: "created",
    priority: 5,
    render: (entry, { now }) => <span title={formatFullTime(w, entry.createdAt)}>{formatWhen(w, entry.createdAt, now)}</span>,
  },
  size: { id: "size", label: w.size, width: 88, align: "end", sortKey: "size", priority: 1, render: (one) => extent(w, one) },
  kind: { id: "kind", label: w.kind, width: 112, sortKey: "kind", priority: 3, render: (one) => describeKind(w, one) },
  owner: { id: "owner", label: w.addedBy, width: 96, sortKey: "owner", priority: 4, render: (entry) => entry.owner ?? "—" },
  tags: {
    id: "tags",
    label: w.tags,
    width: 160,
    priority: 6,
    render: (entry) => (entry.tags?.length ? <span className="du-files-tags-line">{entry.tags.map((tag) => <Tag key={tag.id} tag={tag} />)}</span> : null),
  },
  status: { id: "status", label: w.sync, width: 124, priority: 4, render: (entry) => <StatusMark entry={entry} words /> },
});

export function resolveColumns(w: FileWords, columns: readonly (FileColumnId | FileColumn)[]): FileColumn[] {
  const list = columns.map((column) => (typeof column === "string" ? builtInColumns(w)[column] : column));
  /* 名字总在第一列，没写也补上。 */
  return [list.find((column) => column.id === "name") ?? builtInColumns(w).name, ...list.filter((column) => column.id !== "name")];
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
