import type { RootProps } from "../../foundation/utils.ts";
import { useId, useMemo, useState, type ReactNode } from "react";
import {
  Button, Clamp, cx, ErrorState, Icon, InlineMessage, Menu, Segmented, Spinner, TextArea, useActing, useRoving, type MenuEntry,
} from "../base.ts";
import { hunksOf, mergeRevision, revisionParts } from "../core/revise.ts";
import { ReturnBar } from "../deliver/ReturnBar.tsx";
import type { Adoption, CompareView, Handled, ReturnDelivery, ReturnWay, RewriteOption, RewriteTask, RewriteVersion, SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { VersionCompare } from "./VersionCompare.tsx";
import "./selection.css";

export interface RewritePanelProps extends RootProps<HTMLElement> {
  /** 选中的原文，取走那一刻的样子。 */
  original: string;
  source?: SourceApp;
  /** 能做的几件事：翻译、改写、缩短。只有一件时不显示切换。 */
  tasks: readonly RewriteTask[];
  task: string;
  onTaskChange: (task: string) => void;
  /** 换了语言、语气之类的选项。要不要马上重写由宿主决定。 */
  onOptionChange?: (option: string, choice: string) => void;
  versions: readonly RewriteVersion[];
  /** 正在看哪一版。不写就跟着最新的一版走，直到自己选过。 */
  version?: string;
  onVersionChange?: (version: string) => void;
  view?: CompareView;
  onViewChange?: (view: CompareView) => void;
  /** 再写一版。 */
  onMore?: () => Handled;
  onStop?: () => Handled;
  onRetry?: (version: RewriteVersion) => Handled;
  ways: readonly ReturnWay[];
  delivery?: ReturnDelivery;
  /** 采纳。adoption.text 是取舍和手改之后的全文。force 是看过冲突仍要替换。 */
  onAdopt: (adoption: Adoption, way: string, options?: { force: boolean }) => Handled;
  onUndo?: () => Handled;
  onLocate?: () => void;
  /** 对结果再提要求。放已有的输入框。 */
  composer?: ReactNode;
}

interface Draft { base: string; text: string; kept: ReadonlySet<number>; typed: boolean }

const views: readonly CompareView[] = ["changes", "side", "result"];
const nothing: ReadonlySet<number> = new Set();

/** 选中文字之后的翻译与改写：几个版本之间换着看，逐处取舍或动手改，再放回来源。 */
export function RewritePanel({
  original, source, tasks, task, onTaskChange, onOptionChange, versions, version, onVersionChange, view, onViewChange,
  onMore, onStop, onRetry, ways, delivery, onAdopt, onUndo, onLocate, composer, className, style, ref,
}: RewritePanelProps) {
  const words = useCompanionWords();
  const id = useId();
  const acting = useActing(words.failed);
  const move = useRoving({ selector: "[role=tab]", onMove: (tab) => tab.click() });
  const [chosen, setChosen] = useState<string>();
  const [looks, setLooks] = useState<Record<string, CompareView>>({});
  const [drafts, setDrafts] = useState<Record<string, Draft>>({});
  const [editing, setEditing] = useState<string>();
  const [placed, setPlaced] = useState<{ version: string; text: string }>();

  const job = tasks.find((item) => item.id === task) ?? tasks[0];
  const now = versions.find((item) => item.id === (version ?? chosen)) ?? versions.at(-1);
  // 每件事各记各的看法：翻译并排，改写逐处。
  const look = view ?? (job && looks[job.id]) ?? job?.compare ?? "changes";
  const running = now?.state === "running";
  const done = now !== undefined && !running && now.state !== "failed" && now.text !== "";
  const saved = now && drafts[now.id];
  // 同一版又重写过，之前的取舍就对不上了，从头来。
  const draft: Draft = saved && saved.base === now?.text ? saved : { base: now?.text ?? "", text: now?.text ?? "", kept: nothing, typed: false };
  const parts = useMemo(() => (done && look === "changes" || draft.kept.size > 0 ? revisionParts(original, draft.text) : undefined), [done, look, draft.kept.size > 0, original, draft.text]);
  const hunks = parts ? hunksOf(parts) : undefined;
  const merged = parts ? mergeRevision(parts, draft.kept) : draft.text;
  const total = hunks?.length ?? 1;
  const used = total - draft.kept.size;
  const isEditing = done && editing === now.id;

  const write = (change: Partial<Draft>) => { if (now) setDrafts((old) => ({ ...old, [now.id]: { ...draft, ...change } })); };
  const pick = (next: string) => { setChosen(next); setEditing(undefined); onVersionChange?.(next); };
  const turn = (next: CompareView) => { if (job) setLooks((old) => ({ ...old, [job.id]: next })); onViewChange?.(next); };
  const adopt = (way: string, options?: { force: boolean }) => {
    if (!now) return undefined;
    setPlaced({ version: now.id, text: merged });
    const adoption: Adoption = { version: now.id, text: merged, accepted: used, total, edited: draft.typed };
    return options ? onAdopt(adoption, way, options) : onAdopt(adoption, way);
  };
  // 放回去之后又换了一版或改了字，上一次的结果说的就不是眼前这份了。
  const moved = placed !== undefined && (placed.version !== now?.id || placed.text !== merged);
  const spoken = moved && (delivery?.state === "sent" || delivery?.state === "failed" || delivery?.state === "undone") ? undefined : delivery;
  const titleOf = (item: RewriteVersion, at: number) => item.label ?? words.rewrite.version(at + 1);

  return (
    <section style={style} ref={ref} aria-label={words.rewrite.title} className={cx("du-companion-rewrite", className)}>
      <div className="du-companion-rewrite-bar">
        {tasks.length > 1 && job && (
          <Segmented size="sm" aria-label={words.rewrite.title} value={job.id} onChange={(next) => onTaskChange(next)}
            options={tasks.map((item) => ({ value: item.id, label: item.label, icon: item.icon }))} />
        )}
        {job?.options?.map((option) => <OptionMenu key={option.id} option={option} disabled={running} onChange={(choice) => onOptionChange?.(option.id, choice)} />)}
      </div>

      <div className="du-companion-rewrite-original">
        <span className="du-companion-rewrite-label">{words.rewrite.original} · {words.letters([...original.replace(/\s/gu, "")].length)}</span>
        <Clamp lines={2}>{original}</Clamp>
      </div>

      <div className="du-companion-rewrite-bar">
        {versions.length > 0 && (
          <div role="tablist" aria-label={words.rewrite.versions} className="du-companion-versions" onKeyDown={move}>
            {versions.map((item, at) => (
              <button key={item.id} type="button" role="tab" id={`${id}-${item.id}`} aria-selected={item === now} aria-controls={`${id}-sheet`} tabIndex={item === now ? 0 : -1} onClick={() => pick(item.id)}>
                {item.state === "running" ? <Spinner size="sm" label={words.rewrite.running} /> : item.state === "failed" ? <Icon name="alert" size="sm" label={words.failed} /> : null}{titleOf(item, at)}
              </button>
            ))}
          </div>
        )}
        {running && onStop
          ? <Button size="sm" variant="ghost" icon="stop" busy={acting.busy === "stop"} onClick={() => { void acting.run("stop", onStop); }}>{words.rewrite.stop}</Button>
          : onMore && <Button size="sm" variant="ghost" icon="plus" busy={acting.busy === "more"} onClick={() => { setChosen(undefined); setEditing(undefined); void acting.run("more", onMore); }}>{words.rewrite.another}</Button>}
        <span className="du-companion-rewrite-spring" />
        {done && !isEditing && (
          <Segmented size="sm" aria-label={words.rewrite.view} value={look} onChange={turn} options={views.map((item) => ({ value: item, label: words.rewrite.views[item] }))} />
        )}
      </div>

      <div role={versions.length > 0 ? "tabpanel" : undefined} id={`${id}-sheet`} aria-labelledby={now ? `${id}-${now.id}` : undefined} className="du-companion-rewrite-sheet">
        {!now && <p className="du-companion-compare du-companion-rewrite-label">{words.rewrite.empty}</p>}
        {now?.state === "failed" && <ErrorState layout="line" title={now.error ?? words.failed} onRetry={onRetry && (() => acting.run("retry", () => onRetry(now)))} />}
        {now && now.state !== "failed" && (isEditing
          ? <TextArea autoFocus minRows={3} maxRows={14} aria-label={words.rewrite.editing} value={draft.text} onChange={(next) => write({ text: next, kept: nothing, typed: true })}
            onKeyDown={(event) => { if (event.key === "Escape" && !event.nativeEvent.isComposing) { event.preventDefault(); event.stopPropagation(); setEditing(undefined); } }} />
          : <VersionCompare original={original} text={draft.text} view={look} kept={draft.kept} busy={running} onKeptChange={(kept) => write({ kept })} />)}
        {now && now.state !== "failed" && (
          <div className="du-companion-rewrite-meta">
            {running ? <span role="status">{words.rewrite.running}</span> : now.state === "stopped" && <span>{words.rewrite.stopped}</span>}
            {now.by && <span>{now.by}</span>}
            {now.note && <span>{now.note}</span>}
            {draft.typed && <span>{words.rewrite.edited}</span>}
            {done && look === "changes" && !isEditing && hunks && hunks.length > 0 && <span role="status">{words.rewrite.accepted(used, total)}</span>}
            {done && (
              <span className="du-companion-rewrite-acts">
                {look === "changes" && !isEditing && hunks && hunks.length > 1 && (used < total
                  ? <Button size="xs" variant="ghost" onClick={() => write({ kept: nothing })}>{words.rewrite.acceptAll}</Button>
                  : <Button size="xs" variant="ghost" onClick={() => write({ kept: new Set(hunks.map((hunk) => hunk.id)) })}>{words.rewrite.keepAll}</Button>)}
                {draft.typed && <Button size="xs" variant="ghost" icon="undo" onClick={() => { setEditing(undefined); write({ text: now.text, kept: nothing, typed: false }); }}>{words.rewrite.editReset}</Button>}
                {isEditing
                  ? <Button size="xs" variant="soft" icon="check" onClick={() => setEditing(undefined)}>{words.rewrite.editDone}</Button>
                  // 动手改之前，先把取舍的结果定下来当作底稿。
                  : <Button size="xs" variant="ghost" icon="edit" onClick={() => { write({ text: merged, kept: nothing }); setEditing(now.id); }}>{words.rewrite.edit}</Button>}
              </span>
            )}
          </div>
        )}
      </div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
      {composer}
      {now && now.state !== "failed" && (
        <ReturnBar ways={ways} text={() => merged} onReturn={adopt} target={source} delivery={spoken} onUndo={onUndo} onLocate={onLocate}
          disabledReason={done ? undefined : running ? words.rewrite.running : words.rewrite.empty} />
      )}
    </section>
  );
}

function OptionMenu({ option, disabled, onChange }: { option: RewriteOption; disabled: boolean; onChange: (choice: string) => void }) {
  const now = option.choices.find((choice) => choice.id === option.value);
  const entries = option.choices.map((choice): MenuEntry => ({
    id: choice.id, label: choice.label, checked: choice.id === option.value, description: choice.description, onSelect: () => onChange(choice.id),
  }));
  return <Menu label={option.label} entries={entries} trigger={<Button size="sm" variant="ghost" end="chevronDown" disabled={disabled} aria-label={`${option.label}，${now?.label ?? ""}`}>{option.label} {now?.label}</Button>} />;
}
