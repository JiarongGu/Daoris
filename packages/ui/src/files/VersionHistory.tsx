import { Badge } from "../foundation/status.tsx";
import { Input } from "../foundation/input.tsx";
import type { MenuEntry } from "../navigation/overlay/Menu.tsx";
import { useId, useMemo, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Empty, ErrorState } from "../foundation/empty.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import "./base.css";
import "./history.css";
import { hueVars } from "./columns.tsx";
import { daysApart, formatBytes, formatDay, formatFullTime, formatTimeOfDay, formatWhen, toDate } from "./format.ts";
import { composing, cx, useControlled, useNow } from "./hooks.ts";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { SkeletonRows } from "../foundation/loading.tsx";
import type { FileHue, FileTime } from "./types.ts";

export interface FileActor {
  name: string;
  /** agent 画成方头像，人画成圆的。 */
  kind?: "person" | "agent";
  hue?: FileHue;
}

export function Actor({ actor, size }: { actor: FileActor; size?: number }) {
  return (
    <span className="du-files-avatar" data-agent={actor.kind === "agent" || undefined} style={{ ...hueVars(actor.hue ?? 6), ...(size ? { width: size, height: size } : {}) }} aria-hidden="true">
      {[...actor.name][0] ?? "?"}
    </span>
  );
}

export interface FileVersion {
  id: string;
  at: FileTime;
  actor?: FileActor;
  /** 人起的名字，例如“交给印刷厂的”。起了名字的不会被收起。 */
  name?: string;
  /** 这一版改了什么。 */
  summary?: string;
  size?: number;
  /** 留着不自动清理。 */
  pinned?: boolean;
  /** 从哪一版恢复来的。 */
  restoredFrom?: string;
  /** 内容已经清掉，只剩记录。 */
  gone?: boolean;
  cover?: ReactNode;
}

export interface VersionHistoryProps {
  /** 从新到旧。第一个就是现在的内容。 */
  versions: readonly FileVersion[];
  label?: string;
  selectedId?: string | null;
  onSelect?: (version: FileVersion) => void;
  onOpen?: (version: FileVersion) => void;
  /** 恢复会新增一版，不会抹掉后面的。 */
  onRestore?: (version: FileVersion) => void;
  restoringId?: string | null;
  onName?: (version: FileVersion, name: string) => void;
  onPin?: (version: FileVersion, pinned: boolean) => void;
  onDownload?: (version: FileVersion) => void;
  /** 选两版来比。older 总是较早的那版。 */
  onCompare?: (older: FileVersion, newer: FileVersion) => void;
  /** 正在比的两版。 */
  comparing?: readonly string[];
  onComparingChange?: (ids: readonly string[]) => void;
  /** 连着几版没名字时收成一行，默认 3；0 表示不收。 */
  foldAfter?: number;
  loading?: boolean;
  error?: string | null;
  onRetry?: () => void;
  hasMore?: boolean;
  onLoadMore?: () => void;
  now?: FileTime;
  className?: string;
}

type Part = { type: "version"; version: FileVersion; index: number } | { type: "fold"; id: string; versions: FileVersion[] };

/** 版本。恢复前先问一次，恢复之后原来的还在，随时能再换回去。 */
export function VersionHistory(props: VersionHistoryProps) {
  const { versions, label = "版本", selectedId = null, onSelect, onOpen, onRestore, restoringId = null, onName, onPin, onDownload, onCompare, foldAfter = 3, loading, error, onRetry, hasMore, onLoadMore, className } = props;
  const [comparing, setComparing] = useControlled<readonly string[]>(props.comparing, [], props.onComparingChange);
  const [choosing, setChoosing] = useState(false);
  const [opened, setOpened] = useState<ReadonlySet<string>>(() => new Set());
  const [asking, setAsking] = useState<string | null>(null);
  const [naming, setNaming] = useState<string | null>(null);
  const [focusId, setFocusId] = useState<string | null>(null);
  const list = useRef<HTMLDivElement>(null);
  const now = useNow(props.now);

  /* 按天分段；同一天里连着的自动保存收成一行。 */
  const days = useMemo(() => {
    const result: { day: string; parts: Part[] }[] = [];
    const base = toDate(now) ?? new Date();
    let last: number | null = null;
    versions.forEach((version, index) => {
      const date = toDate(version.at) ?? base;
      const apart = daysApart(date, base);
      if (apart !== last) result.push({ day: formatDay(version.at, now), parts: [] });
      last = apart;
      result.at(-1)?.parts.push({ type: "version", version, index });
    });
    if (foldAfter <= 0) return result;
    return result.map(({ day, parts }) => {
      const kept: Part[] = [];
      let run: FileVersion[] = [];
      const close = () => {
        const id = run[0]?.id;
        if (id !== undefined && run.length >= foldAfter && !opened.has(id)) kept.push({ type: "fold", id, versions: run });
        else for (const version of run) kept.push({ type: "version", version, index: versions.indexOf(version) });
        run = [];
      };
      for (const part of parts) {
        if (part.type !== "version") continue;
        const { version } = part;
        const plain = part.index > 0 && !version.name && !version.pinned && !version.restoredFrom && version.id !== selectedId && !comparing.includes(version.id);
        if (plain) run.push(version);
        else {
          close();
          kept.push(part);
        }
      }
      close();
      return { day, parts: kept };
    });
  }, [versions, now, foldAfter, opened, selectedId, comparing]);

  const visible = days.flatMap((day) => day.parts).flatMap((part) => (part.type === "version" ? [part.version] : []));
  const current = visible.find((version) => version.id === (focusId ?? selectedId))?.id ?? visible[0]?.id ?? null;

  const mark = (id: string) => {
    const next = comparing.includes(id) ? comparing.filter((one) => one !== id) : [...comparing.slice(-1), id];
    setComparing(next);
  };
  const pair = comparing.length === 2 ? versions.filter((version) => comparing.includes(version.id)) : [];

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (composing(event) || (event.target as Element).closest("input, button")) return;
    const at = visible.findIndex((version) => version.id === current);
    const version = visible[at];
    const go = (to: FileVersion | undefined) => {
      event.preventDefault();
      if (!to) return;
      setFocusId(to.id);
      Array.from(list.current?.querySelectorAll<HTMLElement>("[data-version]") ?? []).find((element) => element.dataset.version === to.id)?.focus();
    };
    if (event.key === "ArrowDown") go(visible[at + 1]);
    else if (event.key === "ArrowUp") go(visible[at - 1]);
    else if (event.key === "Home") go(visible[0]);
    else if (event.key === "End") go(visible.at(-1));
    else if ((event.key === "Enter" || event.key === " ") && version) {
      event.preventDefault();
      if (choosing) mark(version.id);
      else if (event.key === "Enter" && selectedId === version.id) onOpen?.(version);
      else onSelect?.(version);
    } else if (event.key === "Escape" && (choosing || asking)) {
      event.preventDefault();
      event.stopPropagation();
      setChoosing(false);
      setComparing([]);
      setAsking(null);
    } else if (event.key === "F2" && version && onName) {
      event.preventDefault();
      setNaming(version.id);
    }
  };

  const row = (version: FileVersion, index: number) => {
    const isCurrent = index === 0;
    const picked = comparing.includes(version.id);
    const source = version.restoredFrom === undefined ? undefined : versions.find((other) => other.id === version.restoredFrom);
    const items: MenuEntry[] = [];
    if (onOpen && !version.gone) items.push({ id: "open", label: "打开看看", icon: <Icon name="external" />, onSelect: () => onOpen(version) });
    if (onRestore && !isCurrent && !version.gone) items.push({ id: "restore", label: "恢复成这一版", icon: <Icon name="undo" />, onSelect: () => setAsking(version.id) });
    if (onCompare && !isCurrent && !version.gone && versions[0]) {
      const latest = versions[0];
      items.push({ id: "compare", label: "和现在的比", icon: <Icon name="columns" />, onSelect: () => onCompare(version, latest) });
    }
    items.push({ type: "separator" });
    if (onName) items.push({ id: "name", label: version.name ? "改名字" : "给这一版起名", icon: <Icon name="edit" />, onSelect: () => setNaming(version.id) });
    if (onPin) items.push({ id: "pin", label: version.pinned ? "不再一直留着" : "一直留着", icon: <Icon name="pin" />, onSelect: () => onPin(version, !version.pinned) });
    if (onDownload && !version.gone) items.push({ id: "download", label: "下载这一版", icon: <Icon name="download" />, onSelect: () => onDownload(version) });

    return (
      <div
        key={version.id}
        role="option"
        data-version={version.id}
        data-now={isCurrent || undefined}
        data-named={version.name !== undefined || undefined}
        data-gone={version.gone || undefined}
        data-picked={picked || undefined}
        aria-selected={choosing ? picked : version.id === selectedId}
        aria-current={isCurrent || undefined}
        tabIndex={version.id === current ? 0 : -1}
        className="du-files-version"
        onFocus={() => setFocusId(version.id)}
        onClick={(event) => {
          if ((event.target as Element).closest("button, input, [data-ask]")) return;
          if (choosing) {
            if (!version.gone) mark(version.id);
          } else onSelect?.(version);
        }}
        onDoubleClick={(event) => {
          if (!choosing && !version.gone && !(event.target as Element).closest("button, input")) onOpen?.(version);
        }}
      >
        <span className="du-files-version-dot" aria-hidden="true">
          {choosing && !version.gone ? <span className="du-files-version-pick">{picked ? (pair[0]?.id === version.id ? "新" : pair.length === 2 ? "旧" : "1") : ""}</span> : null}
        </span>
        <div className="du-files-version-main">
          <div className="du-files-version-line">
            {naming === version.id ? (
              <VersionName
                value={version.name ?? ""}
                onCommit={(name) => {
                  setNaming(null);
                  if (name !== (version.name ?? "")) onName?.(version, name);
                }}
                onCancel={() => setNaming(null)}
              />
            ) : (
              <strong title={formatFullTime(version.at)}>{version.name ?? formatTimeOfDay(version.at)}</strong>
            )}
            {isCurrent && <Badge size="sm" tone="accent">现在的</Badge>}
            {version.pinned && <Icon name="pin" size="xs" className="du-files-version-pin" label="一直留着" />}
          </div>
          <p className="du-files-version-meta">
            {version.actor && (
              <span>
                <Actor actor={version.actor} size={15} />
                {version.actor.name}
              </span>
            )}
            {version.name && <span>{formatTimeOfDay(version.at)}</span>}
            {version.size !== undefined && <span className="du-files-num">{formatBytes(version.size)}</span>}
            {version.gone && <span>内容已清理</span>}
          </p>
          {source && <p className="du-files-version-from">恢复自{source.name ? `“${source.name}”` : ` ${formatWhen(source.at, now)} 的版本`}</p>}
          {version.summary && <p className="du-files-version-text">{version.summary}</p>}
          {asking === version.id && (
            <div className="du-files-ask" data-ask role="group" aria-label="确认恢复">
              <p>恢复成这一版？现在的内容会留成一个版本，还能换回来。</p>
              <div>
                <Button size="sm" variant="solid" autoFocus onClick={() => {
                    setAsking(null);
                    onRestore?.(version);
                  }}>
                  恢复
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setAsking(null)}>
                  先不
                </Button>
              </div>
            </div>
          )}
        </div>
        {restoringId === version.id ? <Spinner size="sm" label="正在恢复" /> : !choosing && items.length > 0 && <MenuButton label={`${version.name ?? formatFullTime(version.at)} 的操作`} entries={items} align="end" size="sm" className="du-files-version-more" />}
      </div>
    );
  };

  return (
    <section aria-label={label} className={cx("du-files-root du-files-versions", className)} data-choosing={choosing || undefined}>
      {onCompare && versions.length > 1 && (
        <div className="du-files-versions-bar">
          {choosing ? (
            <>
              <span role="status">{comparing.length === 0 ? "选两版来比" : comparing.length === 1 ? "再选一版" : "选好了"}</span>
              <Button size="sm" variant="ghost" onClick={() => {
                  setChoosing(false);
                  setComparing([]);
                }}>
                取消
              </Button>
              <Button size="sm" variant="solid" disabled={pair.length !== 2} onClick={() => pair[0] && pair[1] && onCompare(pair[1], pair[0])}>
                比一比
              </Button>
            </>
          ) : (
            <>
              <span>{versions.length} 个版本</span>
              <Button size="sm" variant="ghost" icon="columns" onClick={() => setChoosing(true)}>
                选两版比较
              </Button>
            </>
          )}
        </div>
      )}
      {error ? (
        <ErrorState title="没有取到版本" actions={onRetry && <Button size="sm" icon="refresh" busy={loading} onClick={onRetry}>再试一次</Button>} description={error} />
      ) : versions.length === 0 ? (
        loading ? (
          <SkeletonRows rows={4} label="正在取版本" />
        ) : (
          <Empty art={<Icon name="clock" size="xl" />} title="还没有旧版本" description="改过一次之后，这里会留下之前的样子。" />
        )
      ) : (
        <div ref={list} role="listbox" aria-label={label} aria-multiselectable={choosing || undefined} className="du-files-versions-list" onKeyDown={onKeyDown}>
          {days.map(({ day, parts }) => (
            <div key={day} role="group" aria-label={day}>
              <p className="du-files-day" aria-hidden="true">
                {day}
              </p>
              {parts.map((part) =>
                part.type === "version" ? (
                  row(part.version, part.index)
                ) : (
                  <button key={`fold-${part.id}`} type="button" className="du-files-version-fold" onClick={() => setOpened((before) => new Set([...before, part.id]))}>
                    <span aria-hidden="true" />
                    {part.versions.length} 次自动保存，{formatTimeOfDay(part.versions.at(-1)?.at)} 到 {formatTimeOfDay(part.versions[0]?.at)}
                  </button>
                ),
              )}
            </div>
          ))}
          {hasMore && onLoadMore && (
            <Button size="sm" variant="ghost" busy={loading} onClick={onLoadMore} className="du-files-history-more">
              再往前看
            </Button>
          )}
        </div>
      )}
    </section>
  );
}

function VersionName({ value, onCommit, onCancel }: { value: string; onCommit: (name: string) => void; onCancel: () => void }) {
  const [text, setText] = useState(value);
  const done = useRef(false);
  const id = useId();
  const finish = (save: boolean) => {
    if (done.current) return;
    done.current = true;
    if (save) onCommit(text.trim());
    else onCancel();
  };
  return (
    <Input
      id={id}
      autoFocus
      className="du-files-rename-input"
      aria-label="这一版的名字"
      placeholder="例如：交给印刷厂的"
      maxLength={60}
      value={text}
      onFocus={(event) => event.currentTarget.select()}
      onChange={setText}
      onBlur={() => finish(true)}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (composing(event)) return;
        if (event.key === "Enter") finish(true);
        else if (event.key === "Escape") finish(false);
      }}
    />
  );
}
