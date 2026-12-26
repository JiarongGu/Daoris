import type { RootProps } from "../../foundation/utils.ts";
import { InlineField } from "../../forms/inputs/Inline.tsx";
import { Chip } from "../../foundation/Chip.tsx";
import { CheckInput } from "../../foundation/Check.tsx";
import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useKind, KindMark } from "../artifact/KindMark.tsx";
import { useAct } from "../core/act.ts";
import { toDate } from "../core/format.ts";
import { Button, cx, Icon, IconButton, useControlled, useDelayed, type IconSource } from "../core/foundation.ts";
import type { ArtifactKind, ArtifactSummary } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "./library.css";
import { useContextMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { NativeSelect } from "../../foundation/Input.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "../revise/ask.css";

export interface LibraryItem extends ArtifactSummary {
  /** 出自哪段对话或哪个项目。 */
  from?: string;
  /** 收藏了，排在前面。 */
  pinned?: boolean;
  /** 正在对外分享。 */
  shared?: boolean;
  versions?: number;
  thumbnail?: ReactNode;
}

export type LibrarySort = "recent" | "name" | "kind";

export interface ArtifactLibraryProps extends RootProps<HTMLElement> {
  items: readonly LibraryItem[];
  onOpen: (item: LibraryItem) => void;
  loading?: boolean | undefined;
  error?: string | undefined;
  onRetry?: (() => unknown) | undefined;
  /** 新建。放在工具条右边，也放在空的时候。 */
  onCreate?: (() => void) | undefined;
  onRename?: ((item: LibraryItem, title: string) => unknown) | undefined;
  onPin?: ((item: LibraryItem, pinned: boolean) => unknown) | undefined;
  onDelete?: ((items: readonly LibraryItem[]) => unknown) | undefined;
  /** 勾选几个之后能做的事。返回的动作排在删除前面。 */
  bulkActions?: ((items: readonly LibraryItem[], clear: () => void) => ReactNode) | undefined;
  menuFor?: ((item: LibraryItem) => MenuEntryList) | undefined;
  layout?: "grid" | "list" | undefined;
  onLayoutChange?: ((layout: "grid" | "list") => void) | undefined;
  /** 由服务端搜索时给它，组件就不再自己筛。 */
  query?: string | undefined;
  onQueryChange?: ((query: string) => void) | undefined;
  /** 还有更多没取来。 */
  onLoadMore?: (() => unknown) | undefined;
}

/** 做过的产物都在这里：搜、筛、排、收藏、成批处理。方向键在格子间走，空格勾选，回车打开。 */
export function ArtifactLibrary({ items, onOpen, loading, error, onRetry, onCreate, onRename, onPin, onDelete, bulkActions, menuFor, layout, onLayoutChange, query, onQueryChange, onLoadMore, className, style, ref }: ArtifactLibraryProps) {
  const t = useArtifactWords();
  const [shape, setShape] = useControlled<"grid" | "list">(layout, "grid", onLayoutChange);
  const [text, setText] = useControlled(query, "", onQueryChange);
  const [kind, setKind] = useState<ArtifactKind | "all" | "pinned" | "shared">("all");
  const [sort, setSort] = useState<LibrarySort>("recent");
  const [chosen, setChosen] = useState<ReadonlySet<string>>(new Set());
  const [active, setActive] = useState<string>();
  const box = useRef<HTMLUListElement>(null);
  const act = useAct((work: () => unknown) => work());
  const more = useAct(onLoadMore);
  const slow = useDelayed(Boolean(loading));

  const needle = text.trim().toLocaleLowerCase();
  const kinds = useMemo(() => [...new Set(items.map((item) => item.kind))], [items]);
  const shown = useMemo(() => {
    const when = (item: LibraryItem) => (item.updatedAt === undefined ? 0 : toDate(item.updatedAt).getTime());
    return items
      .filter((item) => (kind === "all" || (kind === "pinned" ? item.pinned : kind === "shared" ? item.shared : item.kind === kind))
        && (query !== undefined && onQueryChange || !needle || `${item.title} ${item.from ?? ""} ${item.format ?? ""}`.toLocaleLowerCase().includes(needle)))
      .sort((a, b) => Number(b.pinned ?? false) - Number(a.pinned ?? false)
        || (sort === "name" ? a.title.localeCompare(b.title, "zh-Hans") : sort === "kind" ? a.kind.localeCompare(b.kind) || when(b) - when(a) : when(b) - when(a)));
  }, [items, kind, needle, sort, query, onQueryChange]);
  const picked = shown.filter((item) => chosen.has(item.id));
  const clear = () => setChosen(new Set());
  const flip = (id: string) => setChosen((old) => { const next = new Set(old); if (!next.delete(id)) next.add(id); return next; });
  const reach = shown.some((item) => item.id === active) ? active : shown[0]?.id;

  const walk = (event: KeyboardEvent<HTMLUListElement>) => {
    const target = event.target as HTMLElement;
    if (!target.matches(".du-artifacts-tile-open")) return;
    const all = [...(box.current?.querySelectorAll<HTMLElement>(".du-artifacts-tile-open") ?? [])];
    const at = all.indexOf(target);
    // 一行有几个由实际排版决定，数一数和第一个同高的就知道。
    const top = all[0]?.closest("li")?.offsetTop;
    const wide = Math.max(1, all.filter((node) => node.closest("li")?.offsetTop === top).length);
    const to = { ArrowRight: at + 1, ArrowLeft: at - 1, ArrowDown: at + wide, ArrowUp: at - wide, Home: 0, End: all.length - 1 }[event.key];
    if (event.key === " " && (onDelete || bulkActions)) { event.preventDefault(); const item = shown[at]; if (item) flip(item.id); return; }
    if (event.key === "Escape" && chosen.size > 0) { event.preventDefault(); event.stopPropagation(); clear(); return; }
    if ((event.key === "Delete" || event.key === "Backspace") && onDelete && picked.length > 0) { event.preventDefault(); void act.run(() => onDelete(picked)).then((done) => { if (done) clear(); }); return; }
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "a" && (onDelete || bulkActions)) { event.preventDefault(); setChosen(new Set(shown.map((item) => item.id))); return; }
    if (to === undefined) return;
    event.preventDefault();
    all[Math.max(0, Math.min(all.length - 1, to))]?.focus();
  };

  const filters = [
    { value: "all", label: t.library.all },
    ...(items.some((item) => item.pinned) ? [{ value: "pinned", label: t.library.pinned }] : []),
    ...(items.some((item) => item.shared) ? [{ value: "shared", label: t.library.shared }] : []),
  ];
  return (
    <section style={style} ref={ref} aria-label={t.library.title} aria-busy={Boolean(loading)} className={cx("du-artifacts-library", className)}>
      <div className="du-artifacts-library-bar">
        <SearchField size="sm" label={t.library.search} value={text} onChange={setText} />
        <NativeSelect size="sm" label={t.library.sort} value={sort} onChange={(value) => setSort(value as LibrarySort)} options={[{ value: "recent", label: t.library.recent }, { value: "name", label: t.library.name }, { value: "kind", label: t.library.kind }]} />
        <Segments iconOnly size="md" label={t.library.layout} value={shape} onChange={setShape} options={[{ value: "grid", label: t.library.grid, icon: "grid" }, { value: "list", label: t.library.list, icon: "list" }]} />
        {onCreate && <Button variant="solid" icon="plus" onClick={onCreate}>{t.library.create}</Button>}
      </div>
      {items.length > 0 && (
        <div role="group" aria-label={t.library.filter} className="du-artifacts-filters">
          {filters.map((filter) => <FilterChip key={filter.value} selected={kind === filter.value} onClick={() => setKind(filter.value)}>{filter.label}</FilterChip>)}
          {kinds.length > 1 && <i aria-hidden="true" />}
          {kinds.length > 1 && kinds.map((item) => <KindChip key={item} kind={item} selected={kind === item} onClick={() => setKind(kind === item ? "all" : item)} />)}
        </div>
      )}
      {act.error && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.error}</Callout>}
      {error && items.length > 0 && <Callout size="sm" tone="danger" actions={onRetry && <Button size="xs" onClick={() => void act.run(onRetry)}>{t.common.retry}</Button>}>{error}</Callout>}

      {items.length === 0
        ? error ? <Empty tone="danger" icon="alert" title={t.library.failed} actions={onRetry && <Button icon="refresh" busy={act.busy} onClick={() => void act.run(onRetry)}>{t.common.retry}</Button>} description={<p>{error}</p>} />
          : loading ? slow && <ul aria-label={t.library.loading} className="du-artifacts-tiles" data-layout={shape}>{Array.from({ length: 6 }, (_, at) => <li key={at} className="du-artifacts-tile du-artifacts-tile-blank"><span /><b /><i /></li>)}</ul>
            : <Empty icon="box" title={t.library.empty} actions={onCreate && <Button variant="solid" icon="plus" onClick={onCreate}>{t.library.create}</Button>} description={<p>{t.library.emptyText}</p>} />
        : shown.length === 0
          ? <Empty icon="search" title={t.library.noMatch} actions={<Button onClick={() => { setText(""); setKind("all"); }}>{t.library.clearFilters}</Button>} />
          : (
            <ul ref={box} className="du-artifacts-tiles" data-layout={shape} data-choosing={chosen.size > 0 || undefined} onKeyDown={walk}>
              {shown.map((item) => (
                <LibraryTile key={item.id} item={item} query={needle} chosen={chosen.has(item.id)} reachable={item.id === reach} onFocus={() => setActive(item.id)} onOpen={() => onOpen(item)}
                  onSelect={onDelete || bulkActions ? () => flip(item.id) : undefined} onRename={onRename && ((title) => onRename(item, title))}
                  entries={(startRename) => [
                    { id: "open", label: t.common.open, icon: "eye", onSelect: () => onOpen(item) },
                    onRename && { id: "rename", label: t.common.rename, icon: "edit", onSelect: startRename },
                    onPin && { id: "pin", label: item.pinned ? t.library.unpin : t.library.pin, icon: "star", onSelect: () => act.run(() => onPin(item, !item.pinned)) },
                    { type: "separator" },
                    ...(menuFor?.(item) ?? []),
                    { type: "separator" },
                    onDelete && { id: "delete", label: t.common.remove, icon: "trash", danger: true, onSelect: () => act.run(() => onDelete([item])) },
                  ]} />
              ))}
            </ul>
          )}
      {onLoadMore && shown.length > 0 && <Button variant="ghost" busy={more.busy} onClick={() => void more.run()}>{more.error ?? t.library.more}</Button>}

      {picked.length > 0 && (
        <div role="toolbar" aria-label={t.library.chosen(picked.length)} className="du-artifacts-bulk">
          <span role="status">{t.library.chosen(picked.length)}</span>
          {picked.length < shown.length && <Button size="sm" variant="ghost" onClick={() => setChosen(new Set(shown.map((item) => item.id)))}>{t.library.chooseAll}</Button>}
          {bulkActions?.(picked, clear)}
          {onDelete && <Button size="sm" variant="ghost" tone="danger" icon="trash" busy={act.busy} onClick={() => void act.run(() => onDelete(picked)).then((done) => { if (done) clear(); })}>{t.common.remove}</Button>}
          <IconButton icon="close" label={t.library.clearChosen} size="sm" onClick={clear} />
        </div>
      )}
    </section>
  );
}

export function FilterChip({ selected, onClick, icon, children }: { selected: boolean; onClick: () => void; icon?: ReactNode; children: ReactNode }) {
  return <Chip selected={selected} onClick={onClick}>{icon}{children}</Chip>;
}

function KindChip({ kind, selected, onClick }: { kind: ArtifactKind; selected: boolean; onClick: () => void }) {
  return <FilterChip selected={selected} onClick={onClick}>{useKind(kind).label}</FilterChip>;
}

interface TileProps {
  item: LibraryItem;
  query: string;
  chosen: boolean;
  reachable: boolean;
  entries: (startRename: () => void) => MenuEntryList;
  onOpen: () => void;
  onFocus: () => void;
  onSelect: (() => void) | undefined;
  onRename: ((title: string) => unknown) | undefined;
}

function LibraryTile({ item, query, chosen, reachable, entries, onOpen, onFocus, onSelect, onRename }: TileProps) {
  const t = useArtifactWords();
  const look = useKind(item.kind);
  const [renaming, setRenaming] = useState(false);
  const list = () => entries(() => setRenaming(true));
  const context = useContextMenu(t.common.actionsOf(item.title), list);
  const flags: [boolean | undefined, IconSource, string][] = [[item.pinned, "star", t.library.pinned], [item.shared, "globe", t.library.shared]];
  return (
    <li className="du-artifacts-tile" data-chosen={chosen || undefined} data-status={item.status} onContextMenu={context.onContextMenu}>
      <div aria-hidden="true" className="du-artifacts-tile-face">{item.thumbnail ?? <KindMark kind={item.kind} size="lg" />}</div>
      <div className="du-artifacts-tile-text">
        {renaming && onRename
          ? <InlineField value={item.title} label={t.common.rename} onCommit={onRename} onClose={() => setRenaming(false)} />
          : <button type="button" className="du-artifacts-tile-open" tabIndex={reachable ? 0 : -1} title={item.title} onFocus={onFocus} onClick={onOpen}><Highlight query={query}>{item.title}</Highlight></button>}
        <p>
          {item.status === "generating" ? <span className="du-artifacts-shimmer">{t.card.generating}</span> : item.status === "failed" ? <span data-problem>{t.card.failed}</span> : <span>{[look.label, item.from].filter(Boolean).join(" · ")}</span>}
          {item.updatedAt !== undefined && <Timestamp at={item.updatedAt} />}
        </p>
      </div>
      <div className="du-artifacts-tile-flags">{flags.map(([on, icon, label]) => on && typeof icon === "string" && <Icon key={label} name={icon} size="sm" label={label} />)}</div>
      {onSelect && <label className="du-artifacts-tile-check"><CheckInput checked={chosen} tabIndex={-1} aria-label={t.library.choose(item.title)} onChange={onSelect} /></label>}
      <div className="du-artifacts-tile-menu"><Menu label={t.common.actionsOf(item.title)} align="end" entries={list()} trigger={<IconButton icon="more" label={t.common.moreActions} size="xs" variant="outline" tabIndex={reachable ? 0 : -1} />} /></div>
      {context.menu}
    </li>
  );
}
