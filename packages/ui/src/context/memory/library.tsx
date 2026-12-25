import { useMemo, useState, type ReactNode } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { cx, type Tone } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useSelection, useTask } from "../core/hooks.ts";
import { groupBy, matches } from "../core/text.ts";
import { monthLabel, toTime } from "../core/time.ts";
import type { Awaitable, LoadStatus, Origin, Revision, RootProps, Scope } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Load, Meta, originIcon, scopeIcon, ScopeTag, Section } from "../parts/basics.tsx";
import { ProvenanceTrail, RevisionHistory } from "../parts/history.tsx";
import { isLive, type Memory, type MemoryKind, type MemoryStatus } from "./types.ts";
import "../parts/parts.css";
import { ChoiceMenu, MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { ConfirmDialog, Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Area } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Highlight } from "../../foundation/text.tsx";
import "./memory.css";

export const memoryIcon: Record<MemoryKind, IconName> = { preference: "heart", fact: "info", lesson: "bulb", rule: "flag", method: "tool" };
const statusTone: Record<MemoryStatus, Tone> = { active: "neutral", pending: "accent", questioned: "warning", superseded: "neutral", withdrawn: "neutral", expired: "neutral" };

export interface MemoryActions {
  /** 改正。宿主应留下修订，不要直接覆盖。 */
  onCorrect?: (memory: Memory, change: { text: string; reason: string }) => Awaitable;
  /** 撤回：停用但留着记录。 */
  onWithdraw?: (memories: Memory[], reason: string) => Awaitable;
  /** 恢复使用，或者恢复到某一版。 */
  onRestore?: (memory: Memory, revision?: Revision) => Awaitable;
  /** 有疑问的，确认它没错。 */
  onConfirm?: (memory: Memory) => Awaitable;
  onPin?: (memory: Memory, pinned: boolean) => Awaitable;
  onScopeChange?: (memory: Memory, scope: Scope) => Awaitable;
  /** 彻底删除，不可恢复。 */
  onForget?: (memory: Memory) => Awaitable;
  onOpenOrigin?: (origin: Origin, memory: Memory) => void;
  onResolve?: (memory: Memory) => void;
}

export interface MemoryCardProps extends RootProps, MemoryActions {
  memory: Memory;
  /** 可以改到的范围。 */
  scopes?: readonly Scope[];
  query?: string;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  selected?: boolean;
  onSelect?: (range: boolean) => void;
  /** 展开后追加的内容，例如受影响的工作。 */
  children?: ReactNode;
}

type Pane = "origin" | "revisions";

/** 一条记忆：说了什么、管到哪里、从哪来、改过几次。改正和撤回都留得下痕迹。 */
export function MemoryCard({
  memory, scopes = [], query, open, defaultOpen = false, onOpenChange, selected, onSelect, onCorrect, onWithdraw, onRestore, onConfirm, onPin, onScopeChange, onForget, onOpenOrigin, onResolve, children, className, id,
}: MemoryCardProps) {
  const { memory: w, common } = useContextWords();
  const [ownOpen, setOwnOpen] = useState(defaultOpen);
  const [pane, setPane] = useState<Pane>("origin");
  const [editing, setEditing] = useState<{ text: string; reason: string }>();
  const [asking, setAsking] = useState<"withdraw" | "forget">();
  const task = useTask();
  const shown = open ?? ownOpen;
  const flip = () => { if (open === undefined) setOwnOpen(!shown); onOpenChange?.(!shown); };
  const status = memory.status ?? "active";
  const live = isLive(memory);
  const editable = !memory.locked;
  const save = () => {
    if (!editing || !onCorrect || !editing.text.trim() || editing.text.trim() === memory.text) return;
    void task.run(() => onCorrect(memory, { text: editing.text.trim(), reason: editing.reason.trim() })).then((done) => { if (done) setEditing(undefined); });
  };
  const trail = memory.trail ?? (memory.origin ? [memory.origin] : []);
  const others = scopes.filter((scope) => scope.kind !== memory.scope.kind || scope.id !== memory.scope.id);
  return (
    <article id={id} className={cx("du-context", "du-context-memory", "du-context-pickable", className)} data-live={live || undefined} data-status={status} data-picked={selected || undefined} aria-label={memory.text}>
      <div className="du-context-memory-row">
        {onSelect && editable && live
          ? <span className="du-context-pick"><Icon name={memoryIcon[memory.kind]} size="md" /><Checkbox aria-label={common.select(memory.text)} checked={Boolean(selected)} onChange={(_, { shift }) => onSelect(shift)} /></span>
          : <span className="du-context-pick"><Icon name={memoryIcon[memory.kind]} size="md" /></span>}
        <div className="du-context-grow">
          {editing ? (
            <form className="du-context-stack" noValidate onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); save(); }}
              onKeyDown={(event) => {
                if (event.nativeEvent.isComposing) return;
                if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); save(); }
                if (event.key === "Escape") { event.stopPropagation(); setEditing(undefined); task.clear(); }
              }}>
              <Area autoFocus aria-label={w.correct} minRows={2} value={editing.text} onChange={(next) => setEditing({ ...editing, text: next })} />
              <Field label={w.reasonOf} optional>{(field) => <Area {...field} minRows={1} maxRows={4} value={editing.reason} onChange={(next) => setEditing({ ...editing, reason: next })} />}</Field>
              <div className="du-context-actions du-context-end">
                <Button size="sm" variant="ghost" onClick={() => { setEditing(undefined); task.clear(); }}>{common.cancel}</Button>
                <Button size="sm" type="submit" variant="solid" busy={task.pending} disabled={!editing.text.trim() || editing.text.trim() === memory.text}>{common.save}</Button>
              </div>
            </form>
          ) : <button type="button" className="du-context-memory-text" aria-expanded={shown} onClick={flip}><Highlight query={query}>{memory.text}</Highlight></button>}
          <Meta>
            <span>{w.kinds[memory.kind]}</span>
            <ScopeTag scope={memory.scope} />
            {status !== "active" && <Badge tone={statusTone[status]}>{w.states[status]}</Badge>}
            {memory.pinned && <Badge tone="accent" icon="pin">{w.pinned}</Badge>}
            {memory.origin && <span className="du-context-clip"><Icon name={originIcon[memory.origin.kind]} size="sm" />{memory.origin.title}</span>}
            {memory.updatedAt !== undefined && <Timestamp at={memory.updatedAt} />}
          </Meta>
        </div>
        <div className="du-context-row">
          {onCorrect && editable && live && !editing && <IconButton size="sm" icon="edit" label={w.correct} onClick={() => setEditing({ text: memory.text, reason: "" })} />}
          <MenuButton label={`${memory.text}，${common.more}`} entries={[
            onPin && live && { id: "pin", label: memory.pinned ? w.unpin : w.pin, icon: "pin", onSelect: () => void task.run(() => onPin(memory, !memory.pinned)) },
            onRestore && editable && !live && { id: "restore", label: w.restore, icon: "undo", onSelect: () => void task.run(() => onRestore(memory)) },
            onScopeChange && editable && live && others.length > 0 && { type: "label", label: w.moveScope },
            ...(onScopeChange && editable && live ? others.map((scope) => ({ id: `${scope.kind}-${scope.id ?? ""}`, label: scope.label ?? common.scope[scope.kind], hint: scope.label ? common.scope[scope.kind] : undefined, icon: scopeIcon[scope.kind], onSelect: () => void task.run(() => onScopeChange(memory, scope)) })) : []),
            (onWithdraw || onForget) && editable && { type: "separator" },
            onWithdraw && editable && live && { id: "withdraw", label: w.withdraw, icon: "ban", onSelect: () => setAsking("withdraw") },
            onForget && editable && { id: "forget", label: w.forget, icon: "trash", danger: true, onSelect: () => setAsking("forget") },
          ]} />
        </div>
      </div>
      {status === "questioned" && !memory.conflicts?.length && onConfirm && <Callout size="sm" tone="warning" actions={<><Button size="xs" action={() => task.run(() => onConfirm(memory))}>{w.confirm}</Button>{onWithdraw && <Button size="xs" variant="ghost" onClick={() => setAsking("withdraw")}>{w.withdraw}</Button>}</>}>{memory.reason ?? w.states.questioned}</Callout>}
      {live && memory.conflicts && memory.conflicts.length > 0 && <Callout size="sm" tone="warning" actions={onResolve && <Button size="xs" onClick={() => onResolve(memory)}>{w.resolve}</Button>}>{w.conflict(memory.conflicts.length)}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {shown && !editing && (
        <div className="du-context-memory-more">
          <Meta>
            {memory.trust && <span>{w.trust[memory.trust]}</span>}
            {memory.by && <ActorName actor={memory.by} />}
            <span>{memory.used ? w.used(memory.used) : w.unused}</span>
            {memory.usedAt !== undefined && <Timestamp at={memory.usedAt} prefix={`${w.lastUsed} `} />}
            {memory.expiresAt !== undefined && <Timestamp at={memory.expiresAt} prefix={`${w.expires} `} />}
          </Meta>
          {memory.reason && status !== "questioned" && <p className="du-context-note">{w.reasonOf}：{memory.reason}</p>}
          <div className="du-context-tabs" role="tablist" aria-label={common.details} onKeyDown={(event) => { if (event.key === "ArrowLeft" || event.key === "ArrowRight") { event.preventDefault(); setPane(pane === "origin" ? "revisions" : "origin"); (event.currentTarget.querySelector("[aria-selected='false']") as HTMLElement | null)?.focus(); } }}>
            {([["origin", w.origin, trail.length], ["revisions", w.revisions, memory.revisions?.length ?? 0]] as const).map(([value, label, count]) => <button key={value} type="button" role="tab" aria-selected={pane === value} tabIndex={pane === value ? 0 : -1} onClick={() => setPane(value)}>{label}<span className="du-context-count">{count}</span></button>)}
          </div>
          <div role="tabpanel" aria-label={pane === "origin" ? w.origin : w.revisions}>
            {pane === "origin"
              ? <ProvenanceTrail steps={trail} onOpen={onOpenOrigin && ((origin) => onOpenOrigin(origin, memory))} />
              : <RevisionHistory revisions={memory.revisions ?? []} onRestore={onRestore && editable ? (revision) => onRestore(memory, revision) : undefined} onOpenOrigin={onOpenOrigin && ((origin) => onOpenOrigin(origin, memory))} />}
          </div>
          {children}
        </div>
      )}
      {asking === "withdraw" && <WithdrawDialog memories={[memory]} onClose={() => setAsking(undefined)} onWithdraw={onWithdraw!} />}
      {asking === "forget" && <ConfirmDialog open title={w.forgetAsk} confirmLabel={w.forget} tone="danger" onOpenChange={() => setAsking(undefined)} onConfirm={() => onForget?.(memory)}><blockquote className="du-context-quote">{memory.text}</blockquote><p>{w.forgetNote}</p></ConfirmDialog>}
    </article>
  );
}

function WithdrawDialog({ memories, onWithdraw, onClose }: { memories: Memory[]; onWithdraw: NonNullable<MemoryActions["onWithdraw"]>; onClose: () => void }) {
  const { memory: w, common } = useContextWords();
  const [reason, setReason] = useState("");
  const task = useTask();
  return (
    <Dialog open className="du-context" width="sm" title={memories.length === 1 ? w.withdrawAsk : w.withdrawSelected(memories.length)} description={w.withdrawNote} onOpenChange={onClose} busy={task.pending} error={task.error} onSubmit={() => void task.run(() => onWithdraw(memories, reason.trim())).then((done) => { if (done) onClose(); })}
      footer={<><Button onClick={onClose} disabled={task.pending}>{common.cancel}</Button><Button type="submit" variant="solid" busy={task.pending}>{w.withdraw}</Button></>}>
      <div className="du-context-stack">
        {memories.slice(0, 3).map((memory) => <blockquote key={memory.id} className="du-context-quote">{memory.text}</blockquote>)}
        {memories.length > 3 && <p className="du-context-note">…（{memories.length}）</p>}
        <Field label={w.withdrawWhy} optional>{(field) => <Area {...field} data-autofocus="" minRows={2} value={reason} onChange={setReason} />}</Field>
      </div>
    </Dialog>
  );
}

export interface MemoryLibraryProps extends RootProps, MemoryActions {
  memories: readonly Memory[];
  scopes?: readonly Scope[];
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  onAdd?: () => void;
  /** 记忆已关闭等情况的说明。 */
  notice?: ReactNode;
  renderDetails?: (memory: Memory) => ReactNode;
  defaultGroup?: "scope" | "kind" | "time";
}

/** 全部记忆。按范围、类别或时间分组；不再使用的收在最后，不会混进来。 */
export function MemoryLibrary({ memories, scopes, status = "ready", error, onRetry, onAdd, notice, renderDetails, defaultGroup = "scope", className, id, ...actions }: MemoryLibraryProps) {
  const { memory: w, common } = useContextWords();
  const { locale } = useWords();
  const [query, setQuery] = useState("");
  const [kind, setKind] = useState<MemoryKind | "all">("all");
  const [group, setGroup] = useState(defaultGroup);
  const [old, setOld] = useState(false);
  const [withdrawing, setWithdrawing] = useState(false);
  const found = useMemo(() => memories.filter((memory) => (kind === "all" || memory.kind === kind) && matches(query, memory.text, memory.reason, memory.origin?.title, memory.scope.label))
    .sort((a, b) => Number(b.pinned ?? false) - Number(a.pinned ?? false) || toTime(b.updatedAt ?? b.createdAt) - toTime(a.updatedAt ?? a.createdAt)), [memories, kind, query]);
  const live = found.filter(isLive);
  const past = found.filter((memory) => !isLive(memory));
  const groups = groupBy(live, (memory) => group === "kind" ? w.kinds[memory.kind] : group === "time" ? monthLabel(memory.updatedAt ?? memory.createdAt ?? 0, locale) : memory.scope.label ?? common.scope[memory.scope.kind]);
  const selection = useSelection(useMemo(() => found.filter((memory) => isLive(memory) && !memory.locked).map((memory) => memory.id), [found]));
  const chosen = live.filter((memory) => selection.has(memory.id));
  const kinds = [...new Set(memories.map((memory) => memory.kind))];
  const card = (memory: Memory) => (
    <li key={memory.id}><MemoryCard {...actions} memory={memory} scopes={scopes} query={query} selected={selection.has(memory.id)} onSelect={actions.onWithdraw && ((range) => selection.toggle(memory.id, range))}>{renderDetails?.(memory)}</MemoryCard></li>
  );
  return (
    <Section id={id} className={className} title={w.title} description={w.hint} actions={onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>}>
      {notice}
      {memories.length > 0 && (
        <div className="du-context-toolbar">
          <SearchField label={w.search} value={query} onChange={setQuery} />
          <ChoiceMenu label={common.filter} size="md" value={kind} onChange={setKind} options={[{ value: "all", label: common.all }, ...kinds.map((value) => ({ value, label: w.kinds[value], icon: memoryIcon[value] }))]} />
          <ChoiceMenu label={w.group} size="md" align="end" value={group} onChange={setGroup} options={[{ value: "scope", label: w.byScope }, { value: "kind", label: w.byKind }, { value: "time", label: w.byTime }]} />
        </div>
      )}
      {chosen.length > 0 && (
        <div className="du-context-bulk" role="toolbar" aria-label={common.selected(chosen.length)}>
          <span className="du-context-grow">{common.selected(chosen.length)}</span>
          <Button size="sm" variant="ghost" icon="ban" onClick={() => setWithdrawing(true)}>{w.withdraw}</Button>
          <Button size="sm" variant="ghost" onClick={selection.clear}>{common.selectNone}</Button>
        </div>
      )}
      <Load status={status} filled={memories.length > 0} error={error} onRetry={onRetry}>
        {groups.map(([title, items]) => <div key={title} className="du-context-stack du-context-stack-tight"><h3 className="du-context-label">{title}<span className="du-context-count"> {items.length}</span></h3><ul className="du-context-lines">{items.map(card)}</ul></div>)}
        {live.length === 0 && (memories.length > 0 && (query || kind !== "all")
          ? past.length === 0 && <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} description={common.tryOther} actions={<Button size="sm" onClick={() => { setQuery(""); setKind("all"); }}>{common.clearFilters}</Button>} />
          : <Empty art={<Icon name="bookmark" size="xl" />} title={w.empty} description={w.emptyHint} actions={onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>} />)}
        {past.length > 0 && (
          <div className="du-context-stack du-context-stack-tight">
            <div><Button size="sm" variant="ghost" aria-expanded={old} trailing={old ? "chevronUp" : "chevronDown"} onClick={() => setOld(!old)}>{old ? w.hideOld : w.showOld(past.length)}</Button></div>
            {old && <ul className="du-context-lines">{past.map(card)}</ul>}
          </div>
        )}
      </Load>
      {withdrawing && actions.onWithdraw && <WithdrawDialog memories={chosen} onClose={() => setWithdrawing(false)} onWithdraw={async (list, reason) => { await actions.onWithdraw!(list, reason); selection.clear(); }} />}
    </Section>
  );
}
