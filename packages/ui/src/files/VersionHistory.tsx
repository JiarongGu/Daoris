import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useActing } from "../foundation/act.ts";
import { Avatar, type PersonKind } from "../foundation/avatar.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { CheckInput } from "../foundation/check.tsx";
import { Empty, ErrorState } from "../foundation/empty.tsx";
import { Callout } from "../foundation/feedback.tsx";
import { dayKey, dayTitle, formatBytes, type Moment } from "../foundation/format.ts";
import { Icon } from "../foundation/icon.tsx";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Person } from "../foundation/person.tsx";
import { Badge } from "../foundation/status.tsx";
import { Timestamp } from "../foundation/time.tsx";
import { cx, type RootProps } from "../foundation/utils.ts";
import { useWords } from "../foundation/words.tsx";
import { InlineField } from "../forms/inputs/Inline.tsx";
import { Menu, type MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { useFileWords } from "./words.ts";
import "./versions.css";

/** 谁改的、谁做的。 */
export interface VersionAuthor { name: string; kind?: PersonKind; hue?: number; avatar?: ReactNode }

export interface Version {
  id: string;
  /** 第几版。不给就按数组顺序从 1 数。 */
  number?: number;
  at?: Moment;
  by?: VersionAuthor;
  /** 人起的名字，例如“交给印刷厂的”。起了名字的不会被收起。 */
  name?: string;
  /** 这一版改了什么，一句话。 */
  summary?: string;
  /** 促成这一版的那句话。 */
  request?: string;
  changes?: { added: number; removed: number };
  size?: number;
  /** 从哪一版恢复来的。 */
  restoredFrom?: string;
  /** 正在对外分享的就是这一版。 */
  published?: boolean;
  /** 留着不自动清理。 */
  pinned?: boolean;
  /** 内容已经清掉，只剩记录。 */
  gone?: boolean;
  /** 这一版自己有问题，例如打不开。 */
  error?: string;
}

export const versionNumber = (versions: readonly Version[], version: Version): number => version.number ?? versions.indexOf(version) + 1;

export interface VersionHistoryProps<T extends Version = Version> extends RootProps {
  /** 从旧到新，最后一个是现在的内容。 */
  versions: readonly T[];
  /** 正在看的版本。不给就是最新的。 */
  value?: string | null | undefined;
  onChange: (id: string) => void;
  /** 恢复是新建一版，不会丢东西，所以不追问。 */
  onRestore?: ((version: T) => unknown) | undefined;
  /** 请求比较。from 是旧的，to 是新的。 */
  onCompare?: ((from: T, to: T) => void) | undefined;
  onNameVersion?: ((version: T, name: string) => unknown) | undefined;
  onPin?: ((version: T, pinned: boolean) => unknown) | undefined;
  onDuplicate?: ((version: T) => unknown) | undefined;
  onDownload?: ((version: T) => unknown) | undefined;
  /** 每一版菜单里另外的动作。 */
  menuFor?: ((version: T) => MenuEntryList) | undefined;
  /** 连着几次没有说明的自动保存收成一行，默认 3；0 表示不收。 */
  foldAfter?: number | undefined;
  loading?: boolean | undefined;
  error?: string | null | undefined;
  onRetry?: (() => unknown) | undefined;
  /** 还有更早的没取来。 */
  onLoadMore?: (() => unknown) | undefined;
}

const plain = (version: Version) => !version.name && !version.summary && !version.request && !version.pinned && !version.restoredFrom && !version.published && !version.error;

/** 版本历史，新的在上，按天分段。方向键上下走，回车查看，F2 起名；每一版说清谁、何时、为什么改。 */
export function VersionHistory<T extends Version>({ versions, value, onChange, onRestore, onCompare, onNameVersion, onPin, onDuplicate, onDownload, menuFor, foldAfter = 3, loading, error, onRetry, onLoadMore, className, style, ref }: VersionHistoryProps<T>) {
  const w = useFileWords().version, { locale } = useWords();
  const list = useRef<HTMLDivElement>(null), act = useActing(w.actionFailed);
  const [naming, setNaming] = useState<string>(), [opened, setOpened] = useState<ReadonlySet<string>>(new Set()), [picked, setPicked] = useState<readonly string[]>();
  const latest = versions.at(-1), now = versions.find((version) => version.id === value) ?? latest;
  const days = useMemo(() => {
    const out: { key: string; at: Moment | undefined; rows: (T | T[])[] }[] = [];
    let run: T[] = [];
    const close = () => {
      const rows = out.at(-1)?.rows;
      if (rows) { if (foldAfter > 0 && run.length >= foldAfter && !opened.has(run[0]!.id)) rows.push(run); else rows.push(...run); }
      run = [];
    };
    for (const version of [...versions].reverse()) {
      const key = version.at === undefined ? "" : dayKey(version.at);
      if (out.at(-1)?.key !== key) { close(); out.push({ key, at: version.at, rows: [] }); }
      if (plain(version) && version !== latest && version !== now) run.push(version); else { close(); out.at(-1)!.rows.push(version); }
    }
    close();
    return out;
  }, [versions, latest, now, foldAfter, opened]);

  if (error) return <ErrorState style={style} ref={ref} title={w.failed} description={error} onRetry={onRetry} />;
  if (!versions.length) return loading ? <SkeletonRows style={style} ref={ref} /> : <Empty style={style} ref={ref} icon="history" title={w.none} description={w.noneText} />;

  const titleOf = (version: T) => version.name ?? w.number(versionNumber(versions, version));
  const walk = (event: KeyboardEvent) => {
    if (!(event.target as HTMLElement).matches(".du-files-versions-open")) return;
    const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0, id = (event.target as HTMLElement).closest<HTMLElement>("[data-version]")?.dataset.version;
    if (event.key === "F2" && onNameVersion && id) { event.preventDefault(); setNaming(id); return; }
    if (!step) return;
    event.preventDefault();
    const all = [...(list.current?.querySelectorAll<HTMLElement>(".du-files-versions-open") ?? [])];
    all[all.indexOf(event.target as HTMLElement) + step]?.focus();
  };
  const pick = (id: string) => setPicked((before = []) => before.includes(id) ? before.filter((one) => one !== id) : [...before.slice(-1), id]);
  const pair = versions.filter((version) => picked?.includes(version.id));

  const row = (version: T) => {
    const isLatest = version === latest, on = version === now, older = versions[versions.indexOf(version) - 1], from = version.restoredFrom ? versions.find((other) => other.id === version.restoredFrom) : undefined;
    const entries: MenuEntryList = [
      onRestore && !isLatest && !version.gone && { id: "restore", label: w.restore, description: w.restoreHint, icon: "undo", onSelect: () => void act.run(version.id, () => onRestore(version)) },
      onCompare && latest && !isLatest && !version.gone && { id: "compare-latest", label: w.compareLatest, icon: "diff", onSelect: () => onCompare(version, latest) },
      onCompare && older && !older.gone && !version.gone && { id: "compare-previous", label: w.comparePrevious, icon: "diff", onSelect: () => onCompare(older, version) },
      { type: "separator" },
      onNameVersion && { id: "name", label: version.name ? w.rename : w.name, icon: "flag", shortcut: "F2", onSelect: () => setNaming(version.id) },
      onPin && { id: "pin", label: version.pinned ? w.unpin : w.pin, icon: "pin", onSelect: () => void act.run(version.id, () => onPin(version, !version.pinned)) },
      onDuplicate && !version.gone && { id: "duplicate", label: w.duplicate, icon: "copy", onSelect: () => void act.run(version.id, () => onDuplicate(version)) },
      onDownload && !version.gone && { id: "download", label: w.download, icon: "download", onSelect: () => void act.run(version.id, () => onDownload(version)) },
      { type: "separator" },
      ...(menuFor?.(version) ?? []),
    ];
    return (
      <li key={version.id} data-version={version.id} data-on={on || undefined} data-gone={version.gone || undefined}>
        <div className="du-files-versions-line">
          {picked && !version.gone && <CheckInput className="du-files-versions-pick" checked={picked.includes(version.id)} aria-label={w.pick(titleOf(version))} onChange={() => pick(version.id)} />}
          {naming === version.id && onNameVersion
            ? <InlineField value={version.name ?? ""} label={w.name} allowEmpty maxLength={60} onCommit={(name) => onNameVersion(version, name)} onClose={() => setNaming(undefined)} />
            : (
              <button type="button" className="du-files-versions-open" aria-current={on ? "true" : undefined} onClick={() => picked ? version.gone || pick(version.id) : onChange(version.id)}>
                {titleOf(version)}{version.name && <span>{w.number(versionNumber(versions, version))}</span>}
              </button>
            )}
          {isLatest && <Badge size="sm">{w.latest}</Badge>}
          {version.published && <Badge size="sm" tone="success">{w.published}</Badge>}
          {version.pinned && <Icon name="pin" size="xs" label={w.pinned} />}
          <span className="du-files-versions-menu"><Menu label={w.more(titleOf(version))} entries={entries} align="end" trigger={<IconButton icon="more" label={w.more(titleOf(version))} size="xs" busy={act.busy === version.id} />} /></span>
        </div>
        {(version.summary || from) && <p>{version.summary ?? w.restoredFrom(versionNumber(versions, from!))}</p>}
        {version.request && <blockquote>{version.request}</blockquote>}
        {version.error && <p className="du-files-versions-problem"><Icon name="alert" size="sm" />{version.error}</p>}
        <div className="du-files-versions-meta">
          {version.by && <Person name={version.by.name} avatar={version.by.avatar ?? <Avatar decorative kind={version.by.kind ?? "person"} hue={version.by.hue} name={version.by.name} size="xs" />} />}
          {version.at !== undefined && <Timestamp at={version.at} />}
          {version.size !== undefined && <span>{formatBytes(version.size, locale)}</span>}
          {version.changes && <ChangeCount {...version.changes} />}
          {version.gone && <span>{w.gone}</span>}
        </div>
      </li>
    );
  };

  return (
    <div style={style} ref={ref} className={cx("du-files-versions", className)} role="group" aria-label={w.title}>
      {onCompare && versions.length > 2 && (
        <div className="du-files-versions-bar">
          {picked ? <>
            <span role="status">{w.choosing(pair.length)}</span>
            <CancelButton onClick={() => setPicked(undefined)} />
            <Button size="sm" variant="solid" disabled={pair.length !== 2} onClick={() => onCompare(pair[0]!, pair[1]!)}>{w.compare}</Button>
          </> : <Button size="sm" variant="ghost" icon="columns" onClick={() => setPicked([])}>{w.choose}</Button>}
        </div>
      )}
      {act.error && <Callout size="sm" tone="danger" live onDismiss={act.clear}>{act.error}</Callout>}
      <div ref={list} onKeyDown={walk}>
        {days.map((day) => (
          <section key={day.key || "all"}>
            {day.at !== undefined && days.length > 1 && <h4>{dayTitle(day.at, Date.now(), locale)}</h4>}
            <ol>{day.rows.map((one) => Array.isArray(one)
              ? <li key={one[0]!.id} data-folded><Button size="xs" variant="ghost" icon="chevronDown" onClick={() => setOpened(new Set([...opened, one[0]!.id]))}>{w.folded(one.length)}</Button></li>
              : row(one))}</ol>
          </section>
        ))}
      </div>
      {onLoadMore && <Button size="sm" variant="ghost" block busy={loading} action={onLoadMore}>{w.earlier}</Button>}
    </div>
  );
}

const CancelButton = ({ onClick }: { onClick: () => void }) => <Button size="sm" variant="ghost" onClick={onClick}>{useWords().cancel}</Button>;

/** 增减行数。颜色之外还有正负号。 */
export function ChangeCount({ added, removed, className, style, ref }: { added: number; removed: number } & RootProps<HTMLSpanElement>) {
  const { version: w } = useFileWords();
  return <span style={style} ref={ref} className={cx("du-files-changes", className)} role="img" aria-label={w.changes(added, removed)}><span>+{added}</span><span>−{removed}</span></span>;
}
