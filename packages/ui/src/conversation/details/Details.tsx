// What stands beside an open conversation: where the work runs, what it changed and what still goes on behind it. Groups of plain rows on the rail every side column uses, with the minimised panels under them.
import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { createContext, use, type ReactNode } from "react";
import { RailFacts, RailRow, RailRows, RailSection, ContextRail, type RailFolds } from "../../context/rail/Rail.tsx";
import { Button, CopyButton, IconButton, TextButton } from "../../foundation/Button.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import type { IconName, IconSource } from "../../foundation/Icon.tsx";
import type { BackgroundItem } from "../../operations/types.ts";
import { cx, useAction, useSize } from "../core/hooks";
import type { ConversationListWords } from "../core/list-words";
import { useListWords } from "../list/use-words";
import { Problem } from "../parts/Bar";
import { Elapsed } from "../parts/Elapsed";
import { StateMark } from "../parts/StateMark";
import { useWords } from "../ConversationProvider";
import type { ConversationSize, Handled, RunState } from "../types";
import { MinimizedPanels, type ConversationPanel } from "./MinimizedPanels";
import "../base.css";
import "./details.css";

/** 一行事实：项目、文件夹、分支、谁在做、怎么授权。名目由宿主定。 */
export interface ConversationFact {
  id: string;
  label: string;
  value: ReactNode;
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
  error?: string;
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
export interface ConversationCheck { id: string; label: string; state: RunState; description?: string }

export interface ConversationChanges {
  files: ConversationChange[];
  /** 和什么时候比，例如“和开始时比”。 */
  since?: string;
  checks?: ConversationCheck[];
}

/** 后台的一件事，和运行中心收的是同一份数据。 */
export type ConversationWork = Pick<BackgroundItem, "id" | "kind" | "title" | "phase" | "now" | "error" | "startedAt" | "endedAt" | "progress">;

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

const Said = createContext<ConversationListWords | undefined>(undefined);
const useSay = () => { const own = useListWords(); return use(Said) ?? own; };

export interface EnvironmentCardProps extends Pick<DetailHandlers, "onFact" | "onReconnect">, RootProps<HTMLElement> { environment: ConversationEnvironment }

const placeTones = { ready: "neutral", connecting: "warning", lost: "danger", asleep: "neutral" } as const;

export function EnvironmentCard({ environment: { name, icon = "monitor", state = "ready", error, facts = [] }, onFact, onReconnect, className, style, ref }: EnvironmentCardProps) {
  const say = useSay(), again = useAction(onReconnect), off = state === "lost" || state === "asleep";
  return <RailSection className={className} style={style} ref={ref} id="environment" title={say.environment} summary={state === "ready" ? name : say.places[state]} needed={state === "lost"}>
    <RailRows><RailRow icon={icon} label={name} detail={state === "ready" ? undefined : say.places[state]} tone={placeTones[state]} state={state} note={error} acting={off}
      actions={off && onReconnect && <IconButton size="xs" icon="refresh" label={say.reconnect} busy={again.busy} onClick={() => void again.run()} />}><Problem>{again.error}</Problem></RailRow></RailRows>
    {facts.length > 0 && <RailFacts facts={facts.map(({ id, label, value, copy, openable }) => ({
      id, label, value: openable && onFact ? <TextButton onClick={() => onFact(id)}>{value}</TextButton> : value, action: copy && <CopyButton size="xs" value={copy} label={say.copyFact(label)} />,
    }))} />}
  </RailSection>;
}

const marks: Record<NonNullable<ConversationChange["kind"]>, IconName> = { created: "filePlus", edited: "fileEdit", deleted: "trash", moved: "arrowRight" };
const total = (files: ConversationChange[]) => files.reduce((sum, { added = 0, removed = 0 }) => ({ added: sum.added + added, removed: sum.removed + removed }), { added: 0, removed: 0 });

function Delta({ added = 0, removed = 0 }: { added?: number; removed?: number }) {
  return <span className="du-conversation-delta">{added > 0 && <ins>+{added}</ins>}{removed > 0 && <del>−{removed}</del>}</span>;
}

export interface ChangesCardProps extends Pick<DetailHandlers, "onOpenChange" | "onReviewChanges" | "onOpenCheck">, RootProps<HTMLElement> { changes: ConversationChanges; /** 先列几个文件，其余点开再看。 */ most?: number }

export function ChangesCard({ changes: { files, since, checks = [] }, onOpenChange, onReviewChanges, onOpenCheck, most = 5, className, style, ref }: ChangesCardProps) {
  const say = useSay(), sum = total(files);
  return <RailSection className={className} style={style} ref={ref} id="changes" title={say.changes} hint={since} summary={since} count={files.length > 0 ? sum.added || sum.removed ? <ChangeCount {...sum} /> : say.files(files.length) : undefined}
    actions={files.length > 0 && onReviewChanges && <IconButton size="xs" icon="diff" label={say.allChanges} onClick={onReviewChanges} />}>
    {!files.length ? <Empty layout="line" title={say.noChanges} /> : <RailRows most={most} more={say.moreFiles(files.length - most)}>{files.map(({ path, kind = "edited", added, removed, note }) => {
      // The name is what is looked for; the folder only tells two of the same name apart.
      const cut = Math.max(path.lastIndexOf("/"), path.lastIndexOf("\\")) + 1;
      return <RailRow key={path} icon={marks[kind]} label={path.slice(cut)} detail={path.slice(0, Math.max(cut - 1, 0)) || undefined} hint={`${say.changeKinds[kind]}：${path}`} state={kind}
        figure={note ?? (added || removed ? <ChangeCount added={added ?? 0} removed={removed ?? 0} /> : undefined)} onOpen={onOpenChange && (() => onOpenChange(path))} />;
    })}</RailRows>}
    {checks.length > 0 && <RailRows>{checks.map(({ id, label, state, description }) => <RailRow key={id} mark={<StateMark state={state} label />} label={label} detail={description} state={state} tone={state === "failed" ? "danger" : "neutral"} onOpen={onOpenCheck && (() => onOpenCheck(id))} />)}</RailRows>}
  </RailSection>;
}

/** The words of the run centre said in the states a conversation knows. */
const stateOf = (phase: ConversationWork["phase"]): RunState => phase === "starting" || phase === "recovering" || phase === "stopping" ? "running" : phase;
const goes = ({ phase }: ConversationWork) => !(phase === "done" || phase === "failed" || phase === "stopped");

type WorkActs = Pick<DetailHandlers, "onOpenWork" | "onStopWork" | "onRestartWork" | "onDismissWork">;

function WorkRow({ work, onOpenWork, onStopWork, onRestartWork, onDismissWork }: { work: ConversationWork } & WorkActs) {
  const say = useSay(), words = useWords(), stop = useAction(onStopWork), again = useAction(onRestartWork), away = useAction(onDismissWork), { id, title, kind, phase, now, error, startedAt, endedAt, progress } = work, live = goes(work), state = stateOf(phase);
  return <RailRow mark={<StateMark state={state} label />} label={title} hint={title} detail={error ? undefined : now ?? (phase === "stopping" ? words.stopping : say.workKinds[kind])} note={error} state={state} tone={phase === "failed" ? "danger" : "neutral"}
    figure={progress && live ? words.of(progress.done, progress.total) : <Elapsed from={startedAt} to={endedAt} live={live && startedAt !== undefined} />} onOpen={onOpenWork && (() => onOpenWork(id))}
    actions={<>
      {live && onStopWork && <IconButton size="xs" icon="stop" label={say.stopWork(title)} busy={stop.busy || phase === "stopping"} onClick={() => void stop.run(id)} />}
      {!live && onRestartWork && kind !== "agent" && <IconButton size="xs" icon="refresh" label={say.restartWork(title)} busy={again.busy} onClick={() => void again.run(id)} />}
      {!live && onDismissWork && <IconButton size="xs" icon="close" label={say.dismissWork(title)} busy={away.busy} onClick={() => void away.run(id)} />}
    </>}><Problem>{stop.error ?? again.error ?? away.error}</Problem></RailRow>;
}

export interface BackgroundCardProps extends WorkActs, RootProps<HTMLElement> { work: readonly ConversationWork[] }

export function BackgroundCard({ work, className, style, ref, ...acts }: BackgroundCardProps) {
  const say = useSay(), live = work.filter(goes), broken = work.filter(({ phase }) => phase === "failed"), over = work.filter(({ phase }) => phase === "done" || phase === "stopped");
  // What went wrong stays in sight until someone has dealt with it. What ended well steps back.
  const shown = [...broken, ...live];
  return <RailSection className={className} style={style} ref={ref} id="work" title={say.work} needed={broken.length > 0} count={broken.length ? say.brokenWork(broken.length) : live.length ? say.inWork(live.length) : undefined}>
    {!work.length ? <Empty layout="line" title={say.noWork} /> : <RailRows most={shown.length} more={say.doneWork(over.length)}>{[...shown, ...over].map(one => <WorkRow key={one.id} work={one} {...acts} />)}</RailRows>}
  </RailSection>;
}

export interface ConversationDetailsProps extends DetailHandlers {
  environment?: ConversationEnvironment;
  changes?: ConversationChanges;
  work?: readonly ConversationWork[];
  /** 缩小了的面板，排在这几组下面。详情收起时，把同一份交给浮着的 `MinimizedPanels`。 */
  panels?: readonly ConversationPanel[];
  onRestorePanel?: (id: string) => void;
  onClosePanel?: (id: string) => void;
  /** 宿主和扩展自己的组，用 `RailSection` 写，排在内置的后面。 */
  children?: ReactNode;
  /** 收起了哪几组。内置的叫 `environment`、`changes`、`work`。换对话时不变。 */
  closed?: RailFolds;
  onClosedChange?: (folded: RailFolds) => void;
  onClose?: () => void;
  size?: ConversationSize;
  className?: string;
  words?: Partial<ConversationListWords>;
}

export function ConversationDetails({ environment, changes, work, panels = [], onRestorePanel, onClosePanel, children, closed, onClosedChange, onClose, size, className, words: changed, ...on }: ConversationDetailsProps) {
  const scale = useSize(size), own = useListWords(changed);
  const bare = !environment && !changes?.files.length && !work?.length && !panels.length && !children;
  return <Said value={own}><section className={cx("du-conversation du-conversation-details", className)} data-size={scale} aria-label={own.details}>
    <header><h3>{own.details}</h3>{onClose && <IconButton size="sm" icon="panelRight" label={own.hideDetails} onClick={onClose} />}</header>
    <div className="du-conversation-details-room">
      {bare ? <Empty title={own.nothingYet} description={own.nothingYetDetail} /> : <ContextRail label={own.details} closed={closed} onClosedChange={onClosedChange}>
        {environment && <EnvironmentCard environment={environment} onFact={on.onFact} onReconnect={on.onReconnect} />}
        {changes && <ChangesCard changes={changes} onOpenChange={on.onOpenChange} onReviewChanges={on.onReviewChanges} onOpenCheck={on.onOpenCheck} />}
        {!!work?.length && <BackgroundCard work={work} onOpenWork={on.onOpenWork} onStopWork={on.onStopWork} onRestartWork={on.onRestartWork} onDismissWork={on.onDismissWork} />}
        {children}
      </ContextRail>}
      {panels.length > 0 && onRestorePanel && <MinimizedPanels panels={panels} onRestore={onRestorePanel} onClose={onClosePanel} words={own} />}
    </div>
  </section></Said>;
}

export interface ConversationDetailsButtonProps extends Pick<ConversationDetailsProps, "environment" | "changes" | "work" | "words">, RootProps<HTMLButtonElement> { open: boolean; onToggle: () => void }

/** 标题栏里开关详情的按钮。详情收起时，它自己说出最要紧的一件：连接断了、后台出错、几件在做，或者改了多少。 */
export function ConversationDetailsButton({ environment, changes, work = [], open, onToggle, words, className, style, ref }: ConversationDetailsButtonProps) {
  const own = useListWords(words), broken = work.filter(({ phase }) => phase === "failed").length, live = work.filter(goes).length, sum = total(changes?.files ?? []), lost = environment?.state === "lost";
  const bad = lost ? own.places.lost : broken ? own.brokenWork(broken) : undefined, plain = live ? own.inWork(live) : undefined, label = open ? own.hideDetails : own.showDetails;
  const glance = open ? undefined : bad ? <span data-tone="danger">{bad}</span> : plain ? <span>{plain}</span> : sum.added || sum.removed ? <ChangeCount {...sum} /> : changes?.files.length ? <span>{own.files(changes.files.length)}</span> : undefined;
  if (!glance) return <IconButton className={className} style={style} ref={ref} size="sm" icon="panelRight" label={label} pressed={open} onClick={onToggle} />;
  return <Button style={style} ref={ref} size="sm" variant="ghost" icon="panelRight" hint={label} aria-pressed={open} aria-label={[label, bad ?? plain].filter(Boolean).join("，")} className={cx("du-conversation-details-button", className)} onClick={onToggle}>{glance}</Button>;
}
