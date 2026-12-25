import { PickMark } from "../../foundation/check.tsx";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useState, type ReactNode } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { useFileDrop } from "../../files/drop.ts";
import { useFilePick } from "../../files/pick.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon, type IconName, type IconSource } from "../../foundation/icon.tsx";
import { cx, type Tone } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useSelection, useTask } from "../core/hooks.ts";
import { bytes, compactNumber, matches } from "../core/text.ts";
import { toTime } from "../core/time.ts";
import type { Awaitable, LoadStatus, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Load, Meta, Section } from "../parts/basics.tsx";
import type { KnowledgeItem, KnowledgeKind, KnowledgeStatus, KnowledgeUse } from "./types.ts";
import "../parts/parts.css";
import "./knowledge.css";
import { ChoiceMenu, MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { ConfirmDialog } from "../../navigation/overlay/Dialog.tsx";
import { ProgressBar } from "../../foundation/loading.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Highlight } from "../../foundation/text.tsx";
import "../projects/projects.css";

export const kindIcon: Record<KnowledgeKind, IconName> = { file: "fileText", note: "text", link: "globe", repository: "branch", folder: "folder", conversation: "chat" };
const useIcon: Record<KnowledgeUse, IconName> = { always: "pin", search: "search", off: "eyeOff" };
const stateTone: Record<KnowledgeStatus, Tone> = { ready: "success", queued: "neutral", reading: "info", failed: "danger", stale: "warning", syncing: "info" };
const uses = ["always", "search", "off"] as const;

export interface KnowledgeSource { id: string; label: string; hint?: string; icon?: IconSource; onSelect: () => void }

export interface KnowledgeLibraryProps extends RootProps {
  items: readonly KnowledgeItem[];
  status?: LoadStatus;
  error?: string;
  onRetryLoad?: () => void;
  /** 选文件或拖进来。给了才出现选择与拖放。 */
  onAddFiles?: (files: File[]) => Awaitable;
  /** 文件选择框的 accept。 */
  accept?: string;
  onAddNote?: () => void;
  /** 更多来源：网址、仓库、连接器，由宿主提供。 */
  sources?: readonly KnowledgeSource[];
  onOpen?: (item: KnowledgeItem) => void;
  onUseChange?: (items: KnowledgeItem[], use: KnowledgeUse) => Awaitable;
  /** 重新读取失败的，或把过期的更新到最新。 */
  onRefresh?: (items: KnowledgeItem[]) => Awaitable;
  onRemove?: (items: KnowledgeItem[]) => Awaitable;
  /** 标题下面，通常放 KnowledgeCapacity。 */
  children?: ReactNode;
}

/** 项目的资料。拖进来、分批处理、看清每份读到什么程度以及怎么用。 */
export function KnowledgeLibrary({
  items, status = "ready", error, onRetryLoad, onAddFiles, accept, onAddNote, sources = [], onOpen, onUseChange, onRefresh, onRemove, children, className, id,
}: KnowledgeLibraryProps) {
  const { knowledge: w, common } = useContextWords();
  const { locale } = useWords();
  const [query, setQuery] = useState("");
  const [kind, setKind] = useState<KnowledgeKind | "all">("all");
  const [order, setOrder] = useState<"recent" | "name" | "size" | "used">("recent");
  const [problems, setProblems] = useState(false);
  const [removing, setRemoving] = useState<KnowledgeItem[]>();
  const task = useTask();
  const addFiles = (files: File[]) => { if (files.length) void task.run(() => onAddFiles?.(files)); };
  const drop = useFileDrop({ onDrop: (data) => addFiles([...data.files]), disabled: !onAddFiles });
  const pick = useFilePick(addFiles);
  const upload = () => pick.open({ accept });

  const broken = items.filter((item) => item.status === "failed" || item.status === "stale");
  const kinds = [...new Set(items.map((item) => item.kind))];
  const shown = useMemo(() => {
    const names = new Intl.Collator(locale, { numeric: true });
    return items.filter((item) => (kind === "all" || item.kind === kind) && (!problems || item.status === "failed" || item.status === "stale") && matches(query, item.title, item.source))
      .sort((a, b) => order === "name" ? names.compare(a.title, b.title) : order === "size" ? (b.tokens ?? 0) - (a.tokens ?? 0) : order === "used" ? (b.cited ?? 0) - (a.cited ?? 0) : toTime(b.updatedAt) - toTime(a.updatedAt));
  }, [items, kind, problems, query, order, locale]);
  const selection = useSelection(useMemo(() => shown.filter((item) => !item.locked).map((item) => item.id), [shown]));
  const chosen = shown.filter((item) => selection.has(item.id));
  const canSelect = Boolean(onUseChange || onRemove || onRefresh);
  if (problems && broken.length === 0) setProblems(false);

  const addMenu: MenuEntryList = [
    onAddFiles && { id: "upload", label: w.upload, icon: "upload" as const, onSelect: upload },
    onAddNote && { id: "note", label: w.note, icon: "edit" as const, onSelect: onAddNote },
    sources.length > 0 && (onAddFiles || onAddNote) && { type: "separator" },
    ...sources,
  ];
  return (
    <div className={cx("du-context", "du-context-drop", className)} data-over={drop.over ? "" : undefined} {...drop.props}>
      <Section id={id} title={w.title} description={w.hint} actions={<MenuButton label={w.add} icon="plus" size="sm" variant="outline" entries={addMenu} busy={task.pending}>{w.add}</MenuButton>}>
        {children}
        {items.length > 0 && (
          <div className="du-context-toolbar">
            <SearchField label={w.search} value={query} onChange={setQuery} />
            {broken.length > 0 && <Button aria-pressed={problems} icon="warning" onClick={() => setProblems(!problems)}>{w.onlyProblems(broken.length)}</Button>}
            {kinds.length > 1 && <ChoiceMenu label={common.filter} size="md" value={kind} onChange={setKind} options={[{ value: "all", label: common.all }, ...kinds.map((value) => ({ value, label: w.kinds[value], icon: kindIcon[value] }))]} />}
            <ChoiceMenu label={common.sort} size="md" align="end" value={order} onChange={setOrder} options={(["recent", "name", "size", "used"] as const).map((value) => ({ value, label: w.sort[value] }))} />
          </div>
        )}
        {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
        {chosen.length > 0 && (
          <div className="du-context-bulk" role="toolbar" aria-label={common.selected(chosen.length)}>
            <Checkbox size="sm" aria-label={common.selectAll} checked={chosen.length === selection.ids.size && chosen.length === shown.filter((item) => !item.locked).length} mixed onChange={(on) => (on ? selection.all() : selection.clear())} label={common.selected(chosen.length)} />
            <span className="du-context-grow" />
            {onUseChange && <MenuButton label={w.use} variant="ghost" entries={uses.map((use) => ({ id: use, label: w.uses[use], description: w.useHints[use], icon: useIcon[use], onSelect: () => void task.run(() => onUseChange(chosen, use)) }))}>{w.use}</MenuButton>}
            {onRefresh && <Button size="sm" variant="ghost" icon="refresh" action={() => task.run(() => onRefresh(chosen))}>{w.refresh}</Button>}
            {onRemove && <Button size="sm" variant="ghost" tone="danger" icon="trash" onClick={() => setRemoving(chosen)}>{w.remove}</Button>}
            <Button size="sm" variant="ghost" onClick={selection.clear}>{common.selectNone}</Button>
          </div>
        )}
        <Load status={status} filled={items.length > 0} error={error} onRetry={onRetryLoad}>
          {shown.length > 0 ? (
            <ul className="du-context-lines" onKeyDown={(event) => {
              if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "a" && canSelect) { event.preventDefault(); selection.all(); }
              if (event.key === "Escape" && selection.ids.size) { event.stopPropagation(); selection.clear(); }
            }}>
              {shown.map((item) => {
                const state = item.status ?? "ready";
                const use = item.use ?? "search";
                const moving = state === "reading" || state === "syncing" || state === "queued";
                return (
                  <li key={item.id} data-pick-row className="du-context-knowledge du-context-hit" data-picked={selection.has(item.id) || undefined} data-off={use === "off" || undefined}>
                    {canSelect && !item.locked
                      ? <PickMark aria-label={common.select(item.title)} checked={selection.has(item.id)} onChange={(_, { shift }) => selection.toggle(item.id, shift)}><Icon name={kindIcon[item.kind]} size="lg" /></PickMark>
                      : <div className="du-foundation-pick"><Icon name={kindIcon[item.kind]} size="lg" /></div>}
                    <div className="du-context-grow">
                      {onOpen ? <button type="button" className="du-context-cover du-context-strong du-context-clip du-context-block" onClick={() => onOpen(item)}><Highlight query={query}>{item.title}</Highlight></button> : <div className="du-context-strong du-context-clip"><Highlight query={query}>{item.title}</Highlight></div>}
                      <Meta>
                        {state !== "ready" && <Badge tone={stateTone[state]}>{w.states[state]}</Badge>}
                        {item.source && <span className="du-context-clip du-context-knowledge-source"><Highlight query={query}>{item.source}</Highlight></span>}
                        {item.children !== undefined && <span>{w.children(item.children)}</span>}
                        {item.tokens !== undefined ? <span className="du-context-num">{common.tokens(compactNumber(item.tokens))}</span> : item.bytes !== undefined && <span className="du-context-num">{bytes(item.bytes)}</span>}
                        {state === "ready" && item.cited !== undefined && <span>{item.cited > 0 ? w.cited(item.cited) : w.neverCited}</span>}
                        {item.by && <ActorName actor={item.by} mark={false} />}
                        {item.updatedAt !== undefined && <Timestamp at={item.updatedAt} />}
                      </Meta>
                      {moving && <ProgressBar size="sm" max={1} label={`${item.title}，${w.states[state]}`} value={state === "queued" ? 0 : item.progress} />}
                      {item.problem && <p className={cx("du-context-note", state === "failed" && "du-context-bad")}>{item.problem}</p>}
                    </div>
                    <div className="du-context-over du-context-row">
                      {(state === "failed" || state === "stale") && onRefresh && <Button size="xs" icon="refresh" action={() => task.run(() => onRefresh([item]))}>{state === "failed" ? common.retry : w.refresh}</Button>}
                      {onUseChange && !item.locked
                        ? <ChoiceMenu className="du-context-knowledge-use" label={`${item.title}，${w.use}`} variant="ghost" align="end" value={use} onChange={(next) => void task.run(() => onUseChange([item], next))} options={uses.map((value) => ({ value, label: w.uses[value], hint: w.useHints[value], icon: useIcon[value] }))} />
                        : <Badge icon={item.locked ? "lock" : useIcon[use]}>{w.uses[use]}</Badge>}
                      {!item.locked && <MenuButton label={`${item.title}，${common.more}`} entries={[
                        onOpen && { id: "open", label: common.details, icon: "eye", onSelect: () => onOpen(item) },
                        onRefresh && item.kind !== "note" && { id: "refresh", label: w.refresh, icon: "refresh", onSelect: () => void task.run(() => onRefresh([item])) },
                        onRemove && { type: "separator" },
                        onRemove && { id: "remove", label: w.remove, icon: "trash", danger: true, onSelect: () => setRemoving([item]) },
                      ]} />}
                    </div>
                  </li>
                );
              })}
            </ul>
          ) : items.length > 0
            ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} description={common.tryOther} actions={<Button size="sm" onClick={() => { setQuery(""); setKind("all"); setProblems(false); }}>{common.clearFilters}</Button>} />
            : <div className="du-context-dropzone"><Empty art={<Icon name="book" size="xl" />} title={w.empty} description={w.emptyHint} actions={onAddFiles && <Button size="sm" icon="upload" onClick={upload}>{w.upload}</Button>} /></div>}
        </Load>
      </Section>
      {onAddFiles && pick.input}
      {drop.over && <div className="du-context-drop-veil" aria-hidden="true"><Icon name="download" size="xl" />{w.drop}</div>}
      {removing && <ConfirmDialog open title={w.removeAsk(removing.length, removing[0]?.title ?? "")} confirmLabel={w.remove} tone="danger" onOpenChange={() => setRemoving(undefined)} onConfirm={async () => { await onRemove?.(removing); selection.clear(); }}>{w.removeNote}</ConfirmDialog>}
    </div>
  );
}
