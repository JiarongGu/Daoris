// What stands beside an open conversation: where the work runs, what it changed and what still goes on behind it. Cards of plain facts, with the minimised panels under them.
import { createContext, use, useId, useMemo, useState, type ReactNode } from "react";
import { Button, CopyButton, IconButton, TextButton } from "../../foundation/button.tsx";
import { Icon, renderIcon, type IconName, type IconSource } from "../../foundation/icon.tsx";
import { Truncate } from "../../foundation/text.tsx";
import type { BackgroundItem } from "../../operations/types.ts";
import { cx, useAction, useControlled, useSize } from "../core/hooks";
import type { ConversationListWords } from "../core/list-words";
import { useListWords } from "../list/use-words";
import { Problem } from "../parts/bar";
import { Elapsed } from "../parts/elapsed";
import { Fold } from "../parts/fold";
import { StateMark } from "../parts/mark";
import { useWords } from "../provider";
import type { ConversationSize, Handled, RunState } from "../types";
import { MinimizedPanels, type ConversationPanel } from "./panels";
import "../base.css";
import "./details.css";

/** 一行事实：项目、文件夹、分支、谁在做、怎么授权。名目由宿主定。 */
export interface ConversationFact {
  id: string;
  label: string;
  value: ReactNode;
  icon?: IconSource;
  /** 给了就能复制，例如完整路径。 */
  copy?: string;
  /** 能点开看的。点了交给 `onFact`。 */
  openable?: boolean;
}

/** 在哪里做。不一定有仓库，也不一定有文件夹，有什么写什么。 */
export interface ConversationEnvironment {
  /** 例如“这台电脑”“书房的主机”“云端”。 */
  name: string;
  icon?: IconSource;
  /** 不写就是可以用。 */
  state?: "ready" | "connecting" | "lost" | "asleep";
  /** 连不上的原因。 */
  problem?: string;
  facts?: ConversationFact[];
}

export interface ConversationChange {
  path: string;
  kind?: "created" | "edited" | "deleted" | "moved";
  added?: number;
  removed?: number;
  /** 数不出行数的写一句，例如“第 3 版”。 */
  note?: string;
}

/** 改动之后还要过的关：检查、复核、发布。 */
export interface ConversationCheck { id: string; label: string; state: RunState; detail?: string }

export interface ConversationChanges {
  files: ConversationChange[];
  /** 和什么时候比，例如“和开始时比”。 */
  since?: string;
  checks?: ConversationCheck[];
}

/** 后台的一件事，和运行中心收的是同一份数据。 */
export type ConversationWork = Pick<BackgroundItem, "id" | "kind" | "title" | "phase" | "now" | "problem" | "startedAt" | "endedAt" | "progress">;

/** 给了哪个回调，才画哪个按钮。 */
export interface DetailHandlers {
  onFact?: (id: string) => void;
  onReconnect?: () => Handled;
  /** 看某个文件的改动。 */
  onOpenChange?: (path: string) => void;
  /** 从头逐处看改动。 */
  onReviewChanges?: () => void;
  onOpenCheck?: (id: string) => void;
  onOpenWork?: (id: string) => void;
  onStopWork?: (id: string) => Handled;
  onRestartWork?: (id: string) => Handled;
  onDismissWork?: (id: string) => Handled;
}

interface Folding { isFolded: (id: string) => boolean; fold: (id: string, folded: boolean) => void }
const Folds = createContext<Folding | undefined>(undefined);
const Said = createContext<ConversationListWords | undefined>(undefined);
const useSay = () => { const own = useListWords(); return use(Said) ?? own; };

export interface DetailCardProps {
  title: string;
  icon?: IconSource;
  /** 标题右边的一句概括，收起时也看得见。 */
  aside?: ReactNode;
  /** 记住收起与否时认它。 */
  id?: string;
  folded?: boolean;
  /** 单独使用时一开始收不收。放进 `ConversationDetails` 时由那里的 `folded` 决定。 */
  defaultFolded?: boolean;
  onFoldedChange?: (folded: boolean) => void;
  children: ReactNode;
}

/** 详情里的一张卡。宿主和扩展用它放自己的内容，收起的样子和内置的一样。 */
export function DetailCard({ title, icon, aside, id, folded, defaultFolded = false, onFoldedChange, children }: DetailCardProps) {
  const auto = useId(), key = id ?? auto, group = use(Folds), [alone, setAlone] = useControlled(folded, defaultFolded, onFoldedChange), scale = useSize();
  const shut = folded ?? group?.isFolded(key) ?? alone;
  return <section className="du-conversation du-conversation-detail-card" data-size={scale} data-folded={shut || undefined} aria-label={title}>
    <h4><button type="button" aria-expanded={!shut} aria-controls={`${key}-body`} onClick={() => { group?.fold(key, !shut); setAlone(!shut); }}>
      {icon && renderIcon(icon, "md")}<span className="du-conversation-detail-title">{title}</span><span className="du-conversation-turning"><Icon name="chevronRight" size="xs" /></span></button>
      {aside && <span className="du-conversation-detail-aside">{aside}</span>}</h4>
    <Fold id={`${key}-body`} open={!shut}><div className="du-conversation-detail-body">{children}</div></Fold>
  </section>;
}

export interface EnvironmentCardProps extends Pick<DetailHandlers, "onFact" | "onReconnect"> { environment: ConversationEnvironment }

export function EnvironmentCard({ environment: { name, icon = "monitor", state = "ready", problem, facts = [] }, onFact, onReconnect }: EnvironmentCardProps) {
  const say = useSay(), again = useAction(onReconnect), off = state === "lost" || state === "asleep";
  return <DetailCard id="environment" title={say.environment} icon={icon} aside={<span className="du-conversation-detail-place" data-state={state}>{state !== "ready" && <i aria-hidden="true" />}{state === "ready" ? name : say.places[state]}</span>}>
    {state !== "ready" && <div className="du-conversation-detail-trouble" data-state={state}><p><b>{name}</b>{problem ?? say.places[state]}</p>{off && onReconnect && <Button size="xs" busy={again.busy} onClick={() => void again.run()}>{say.reconnect}</Button>}<Problem>{again.problem}</Problem></div>}
    {facts.length > 0 && <dl className="du-conversation-detail-facts">{facts.map(({ id, label, value, icon, copy, openable }) => {
      const said = <>{icon && renderIcon(icon, "sm")}{typeof value === "string" ? /[\\/]/.test(value) ? <Truncate at="middle">{value}</Truncate> : <Truncate>{value}</Truncate> : <span>{value}</span>}</>;
      return <div key={id}><dt>{label}</dt><dd>{openable && onFact ? <button type="button" aria-label={typeof value === "string" ? `${label}：${value}` : label} onClick={() => onFact(id)}>{said}<Icon name="chevronRight" size="xs" /></button> : <span className="du-conversation-detail-value">{said}</span>}{copy && <CopyButton size="xs" value={copy} label={say.copyFact(label)} />}</dd></div>;
    })}</dl>}
  </DetailCard>;
}

const marks: Record<NonNullable<ConversationChange["kind"]>, IconName> = { created: "filePlus", edited: "fileEdit", deleted: "trash", moved: "arrowRight" };
const total = (files: ConversationChange[]) => files.reduce((sum, { added = 0, removed = 0 }) => ({ added: sum.added + added, removed: sum.removed + removed }), { added: 0, removed: 0 });

function Delta({ added = 0, removed = 0 }: { added?: number; removed?: number }) {
  return <span className="du-conversation-detail-delta">{added > 0 && <ins>+{added}</ins>}{removed > 0 && <del>−{removed}</del>}</span>;
}

export interface ChangesCardProps extends Pick<DetailHandlers, "onOpenChange" | "onReviewChanges" | "onOpenCheck"> { changes: ConversationChanges; /** 先列几个文件，其余点开再看。 */ most?: number }

export function ChangesCard({ changes: { files, since, checks = [] }, onOpenChange, onReviewChanges, onOpenCheck, most = 5 }: ChangesCardProps) {
  const say = useSay(), [whole, setWhole] = useState(false), sum = total(files), rest = files.length - most, shown = whole || rest <= 1 ? files : files.slice(0, most);
  return <DetailCard id="changes" title={say.changes} icon="diff" aside={files.length > 0 ? sum.added || sum.removed ? <Delta {...sum} /> : say.files(files.length) : undefined}>
    {!files.length ? <p className="du-conversation-detail-none">{say.noChanges}</p> : <>
      <ul className="du-conversation-detail-files">{shown.map(({ path, kind = "edited", added, removed, note }) => {
        // The name is what is looked for; the folder only tells two of the same name apart.
        const cut = Math.max(path.lastIndexOf("/"), path.lastIndexOf("\\")) + 1, line = <><Icon name={marks[kind]} size="sm" label={say.changeKinds[kind]} /><span title={path}><span>{path.slice(cut)}</span>{cut > 0 && <small>{path.slice(0, cut - 1)}</small>}</span>{note ? <em>{note}</em> : <Delta added={added} removed={removed} />}</>;
        return <li key={path} data-kind={kind}>{onOpenChange ? <button type="button" onClick={() => onOpenChange(path)}>{line}</button> : <div>{line}</div>}</li>;
      })}</ul>
      {rest > 1 && <TextButton tone="neutral" className="du-conversation-detail-more" onClick={() => setWhole(!whole)}>{whole ? say.fewerFiles : say.moreFiles(rest)}</TextButton>}
    </>}
    {checks.length > 0 && <ul className="du-conversation-detail-checks">{checks.map(({ id, label, state, detail }) => {
      const line = <><StateMark state={state} label /><span>{label}</span>{detail && <small>{detail}</small>}</>;
      return <li key={id}>{onOpenCheck ? <button type="button" onClick={() => onOpenCheck(id)}>{line}</button> : <div>{line}</div>}</li>;
    })}</ul>}
    {files.length > 0 && (since || onReviewChanges) && <footer>{since && <small>{since}</small>}{onReviewChanges && <Button size="xs" variant="soft" onClick={onReviewChanges}>{say.allChanges}</Button>}</footer>}
  </DetailCard>;
}

/** The words of the run centre said in the states a conversation knows. */
const stateOf = (phase: ConversationWork["phase"]): RunState => phase === "starting" || phase === "recovering" || phase === "stopping" ? "running" : phase;
const goes = ({ phase }: ConversationWork) => !(phase === "done" || phase === "failed" || phase === "stopped");
const workIcons: Record<ConversationWork["kind"], IconName> = { agent: "agent", program: "terminal", command: "code", watch: "eye" };

type WorkActs = Pick<DetailHandlers, "onOpenWork" | "onStopWork" | "onRestartWork" | "onDismissWork">;

function WorkRow({ work, onOpenWork, onStopWork, onRestartWork, onDismissWork }: { work: ConversationWork } & WorkActs) {
  const say = useSay(), words = useWords(), stop = useAction(onStopWork), again = useAction(onRestartWork), away = useAction(onDismissWork), { id, title, kind, phase, now, problem, startedAt, endedAt, progress } = work, live = goes(work), state = stateOf(phase);
  const line = <><StateMark state={state} label /><span className="du-conversation-detail-words"><span title={title}>{title}</span>
    <small data-bad={phase === "failed" || undefined}><Icon name={workIcons[kind]} size="xs" label={say.workKinds[kind]} /><span>{problem ?? now ?? (phase === "stopping" ? words.stopping : words.states[state])}</span></small></span>
    <span className="du-conversation-detail-when">{progress && live ? words.of(progress.done, progress.total) : <Elapsed from={startedAt} to={endedAt} live={live && startedAt !== undefined} />}</span></>;
  return <li data-state={state}><div className="du-conversation-detail-work">{onOpenWork ? <button type="button" className="du-conversation-detail-open" onClick={() => onOpenWork(id)}>{line}</button> : <div className="du-conversation-detail-open">{line}</div>}
    <span className="du-conversation-detail-acts">
      {live && onStopWork && <IconButton size="xs" icon="stop" label={say.stopWork(title)} busy={stop.busy || phase === "stopping"} onClick={() => void stop.run(id)} />}
      {!live && onRestartWork && kind !== "agent" && <IconButton size="xs" icon="refresh" label={say.restartWork(title)} busy={again.busy} onClick={() => void again.run(id)} />}
      {!live && onDismissWork && <IconButton size="xs" icon="close" label={say.dismissWork(title)} busy={away.busy} onClick={() => void away.run(id)} />}
    </span></div><Problem>{stop.problem ?? again.problem ?? away.problem}</Problem></li>;
}

export interface BackgroundCardProps extends WorkActs { work: readonly ConversationWork[] }

export function BackgroundCard({ work, ...acts }: BackgroundCardProps) {
  const say = useSay(), [old, setOld] = useState(false), live = work.filter(goes), broken = work.filter(({ phase }) => phase === "failed"), over = work.filter(({ phase }) => phase === "done" || phase === "stopped");
  // What went wrong stays in sight until someone has dealt with it. What ended well steps back.
  const shown = [...broken, ...live];
  return <DetailCard id="work" title={say.work} icon="layers" aside={broken.length ? <span data-bad>{say.brokenWork(broken.length)}</span> : live.length ? say.inWork(live.length) : undefined}>
    {shown.length > 0 ? <ul className="du-conversation-detail-works">{shown.map(one => <WorkRow key={one.id} work={one} {...acts} />)}</ul> : !over.length && <p className="du-conversation-detail-none">{say.noWork}</p>}
    {over.length > 0 && <><button type="button" className="du-conversation-detail-over" aria-expanded={old} onClick={() => setOld(!old)}><span>{say.doneWork(over.length)}</span><span className="du-conversation-turning"><Icon name="chevronRight" size="xs" /></span></button>
      <Fold open={old}><ul className="du-conversation-detail-works">{over.map(one => <WorkRow key={one.id} work={one} {...acts} />)}</ul></Fold></>}
  </DetailCard>;
}

export interface ConversationDetailsProps extends DetailHandlers {
  environment?: ConversationEnvironment;
  changes?: ConversationChanges;
  work?: readonly ConversationWork[];
  /** 缩小了的面板，排在卡片下面。详情收起时，把同一份交给浮着的 `MinimizedPanels`。 */
  panels?: readonly ConversationPanel[];
  onRestorePanel?: (id: string) => void;
  onClosePanel?: (id: string) => void;
  /** 宿主和扩展自己的卡片，用 `DetailCard` 写，排在内置的后面。 */
  children?: ReactNode;
  /** 收起了哪几张。内置的叫 `environment`、`changes`、`work`。换对话时不变。 */
  folded?: readonly string[];
  onFoldedChange?: (folded: string[]) => void;
  onClose?: () => void;
  size?: ConversationSize;
  className?: string;
  words?: Partial<ConversationListWords>;
}

export function ConversationDetails({ environment, changes, work, panels = [], onRestorePanel, onClosePanel, children, folded, onFoldedChange, onClose, size, className, words: changed, ...on }: ConversationDetailsProps) {
  const scale = useSize(size), own = useListWords(changed), [shut, setShut] = useControlled<readonly string[]>(folded, [], next => onFoldedChange?.([...next]));
  const folding = useMemo<Folding>(() => ({ isFolded: id => shut.includes(id), fold: (id, next) => setShut(shut => next ? [...shut.filter(one => one !== id), id] : shut.filter(one => one !== id)) }), [shut, setShut]);
  const bare = !environment && !changes?.files.length && !work?.length && !panels.length && !children;
  return <Said value={own}><Folds value={folding}><section className={cx("du-conversation du-conversation-details", className)} data-size={scale} aria-label={own.details}>
    <header><h3>{own.details}</h3>{onClose && <IconButton size="sm" icon="panelRight" label={own.hideDetails} onClick={onClose} />}</header>
    <div className="du-conversation-details-room">
      {bare ? <div className="du-conversation-details-none"><b>{own.nothingYet}</b><p>{own.nothingYetDetail}</p></div> : <>
        {environment && <EnvironmentCard environment={environment} onFact={on.onFact} onReconnect={on.onReconnect} />}
        {changes && <ChangesCard changes={changes} onOpenChange={on.onOpenChange} onReviewChanges={on.onReviewChanges} onOpenCheck={on.onOpenCheck} />}
        {!!work?.length && <BackgroundCard work={work} onOpenWork={on.onOpenWork} onStopWork={on.onStopWork} onRestartWork={on.onRestartWork} onDismissWork={on.onDismissWork} />}
        {children}
        {panels.length > 0 && onRestorePanel && <MinimizedPanels panels={panels} onRestore={onRestorePanel} onClose={onClosePanel} words={own} />}</>}
    </div>
  </section></Folds></Said>;
}

export interface ConversationDetailsButtonProps extends Pick<ConversationDetailsProps, "environment" | "changes" | "work" | "words"> { open: boolean; onToggle: () => void }

/** 标题栏里开关详情的按钮。详情收起时，它自己说出最要紧的一件：连接断了、后台出错、几件在做，或者改了多少。 */
export function ConversationDetailsButton({ environment, changes, work = [], open, onToggle, words }: ConversationDetailsButtonProps) {
  const own = useListWords(words), broken = work.filter(({ phase }) => phase === "failed").length, live = work.filter(goes).length, sum = total(changes?.files ?? []), lost = environment?.state === "lost";
  const bad = lost ? own.places.lost : broken ? own.brokenWork(broken) : undefined, plain = live ? own.inWork(live) : undefined, label = open ? own.hideDetails : own.showDetails;
  const glance = open ? undefined : bad ? <span data-bad>{bad}</span> : plain ? <span>{plain}</span> : sum.added || sum.removed ? <Delta {...sum} /> : changes?.files.length ? <span>{own.files(changes.files.length)}</span> : undefined;
  if (!glance) return <IconButton size="sm" icon="panelRight" label={label} pressed={open} onClick={onToggle} />;
  return <Button size="sm" variant="ghost" icon="panelRight" hint={label} aria-pressed={open} aria-label={[label, bad ?? plain].filter(Boolean).join("，")} className="du-conversation-details-button" onClick={onToggle}>{glance}</Button>;
}
