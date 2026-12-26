import type { ReactNode } from "react";
import { Badge } from "../../foundation/status.tsx";
import { toTime, type Moment } from "../../foundation/format.ts";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import type { ExtensionItem } from "../extensions.tsx";
import { gained } from "./changes.ts";
import { isListed, layerKey, layersOf, phaseOf, pluginWork, shownEntry, standsOf, startsNext, workOf } from "./model.ts";
import type { LayerWork, PluginEntry, PluginLayer, PluginPair, PluginPhase, ServiceStance, ServiceTarget } from "./types.ts";
import { serviceWords, useServiceWords, type ServiceWords } from "./words.tsx";
import "./services.css";

interface Look { icon: IconName; tone: Tone }

const workLook: Record<LayerWork, Look> = {
  gone: { icon: "failure", tone: "danger" }, busy: { icon: "circleDot", tone: "accent" }, served: { icon: "success", tone: "success" },
  quiet: { icon: "circle", tone: "neutral" }, idle: { icon: "circle", tone: "neutral" }, nowhere: { icon: "circleDashed", tone: "neutral" },
  unseen: { icon: "eyeOff", tone: "neutral" }, unobserved: { icon: "circleMinus", tone: "neutral" },
};
const phaseLook: Record<PluginPhase, Look> = {
  running: { icon: "success", tone: "success" }, failed: { icon: "failure", tone: "danger" }, off: { icon: "circleMinus", tone: "neutral" },
  next: { icon: "clock", tone: "warning" }, leaving: { icon: "clock", tone: "warning" }, stopping: { icon: "clock", tone: "warning" }, updating: { icon: "clock", tone: "warning" },
};
export const stanceIcon: Record<ServiceStance, IconName> = { intercepts: "shield", takes: "inbox", follows: "eye" };

export function Mark({ icon, tone, children }: Look & { children: ReactNode }) {
  return <span className="du-preferences-mark" data-tone={tone}><Icon name={icon} size="sm" /><span>{children}</span></span>;
}

/** “服务 tide”。没有名字的只说是哪一层。 */
export const layerTitle = (words: ServiceWords, { contract, name }: Pick<PluginLayer, "contract" | "name">) =>
  [words.contracts[contract] ?? contract, name].filter(Boolean).join(" ");
/** 只剩一个键时用它还原，例如那个服务已经不在读数里。 */
export function titleOfKey(words: ServiceWords, key: string) {
  const cut = key.indexOf("/");
  return layerTitle(words, { contract: key.slice(0, cut), name: key.slice(cut + 1).replace(/#\d+$/, "") });
}

function sayWork(words: ServiceWords, layers: readonly PluginLayer[], work: LayerWork) {
  if (work !== "busy") return words.work[work];
  const turns = layers.reduce((sum, { now }) => sum + (now?.turns ?? 0), 0);
  const holding = layers.reduce((sum, { now }) => sum + (now?.stands.reduce((held, { inHand }) => held + inHand, 0) ?? 0), 0);
  return [holding && words.holding(holding), turns && words.turns(turns)].filter(Boolean).join(" · ");
}

/** 一层此刻在做什么，一个记号加一句话。 */
export function LayerMark({ layer, pending }: { layer: PluginLayer; pending?: boolean }) {
  const words = useServiceWords(), work = workOf(layer);
  return pending ? <Mark {...phaseLook.next}>{words.pending}</Mark> : <Mark {...workLook[work]}>{sayWork(words, [layer], work)}</Mark>;
}

/** 插件在清单里的一句话：启用到哪一步。不说明它有没有真的在工作。 */
export function PhaseMark({ plugin }: { plugin: PluginPair }) {
  const words = useServiceWords(), phase = phaseOf(plugin);
  return <Mark {...phaseLook[phase]}>{words.phases[phase]}</Mark>;
}

export interface PluginStagesProps extends RootProps<HTMLOListElement> {
  plugin: PluginPair;
}

/** 装上、启用、在工作，三件事各说各的。前两件来自清单，第三件来自此刻的读数，没有读数就照实说没有。 */
export function PluginStages({ plugin, className, style, ref }: PluginStagesProps) {
  const words = useServiceWords(), { now, next } = plugin, phase = phaseOf(plugin), listed = isListed(plugin), work = pluginWork(plugin);
  const layers = now?.layers ?? [], gone = work === "gone" && layers.find((layer) => workOf(layer) === "gone");
  const last = layers.flatMap((layer) => layer.now?.stands ?? []).reduce<Moment | undefined>((latest, { lastAt }) =>
    lastAt !== undefined && (latest === undefined || toTime(lastAt) > toTime(latest)) ? lastAt : latest, undefined);
  const present = now && (now.state !== "failed" || work);
  return <ol style={style} ref={ref} className={cx("du-preferences-stages", className)}>
    <li><span>{words.stages.installed}</span>
      <Mark icon={listed ? "success" : "circleMinus"} tone={listed ? "success" : "neutral"}>{listed ? words.listed : words.unlisted}</Mark></li>
    <li><span>{words.stages.enabled}</span>
      <Mark {...phaseLook[phase]}>{words.phases[phase]}{phase === "updating" && next && <small>{words.replacedBy(next.version)}</small>}</Mark></li>
    <li><span>{words.stages.working}</span>
      {present ? <Mark {...workLook[work ?? "unobserved"]}>
        {gone ? words.gone(layerTitle(words, gone)) : sayWork(words, layers, work ?? "unobserved")}
        {last !== undefined && (work === "served" || work === "busy") && <small>{words.last} <Timestamp at={last} /></small>}
      </Mark> : <Mark icon="circleMinus" tone="neutral">{words.absent}</Mark>}</li>
  </ol>;
}

export function KindCode({ kind, onOpen }: { kind: string; onOpen?: (kind: string) => void }) {
  const words = useServiceWords();
  return onOpen ? <button type="button" className="du-preferences-kind" title={words.whoTakes} onClick={() => onOpen(kind)}>{kind}</button>
    : <code className="du-preferences-kind">{kind}</code>;
}

export interface ServiceStandsProps extends RootProps<HTMLUListElement> {
  layer: PluginLayer;
  /** 这一层在哪个插件里。和 baseline 一起给，件数旁边才写得出从起点到现在多了几件。 */
  plugin?: string;
  layerId?: string;
  baseline?: readonly PluginEntry[];
  /** 正定位到的位置。 */
  current?: string;
  onOpenKind?: (kind: string) => void;
}

/** 一个服务站着的每一处：怎么站、哪些消息、手上和在等的各有几件。 */
export function ServiceStands({ layer, plugin = "", layerId = layerKey(layer), baseline, current, onOpenKind, className, style, ref }: ServiceStandsProps) {
  const words = useServiceWords(), stands = standsOf(layer);
  return stands.length > 0 && <ul style={style} ref={ref} className={cx("du-preferences-stands", className)}>
    {stands.map(([key, { does, kinds, inHand, waiting, had, lastAt }]) => {
      const more = gained(baseline, plugin, layerId, key, had);
      return <li key={key} data-place={`${layerId} ${key}`} data-does={does} data-current={current === key || undefined} tabIndex={-1}>
        <span className="du-preferences-stance" title={words.stanceAbout[does]}><Icon name={stanceIcon[does]} size="sm" />{words.stances[does]}</span>
        <span className="du-preferences-kinds">{kinds.map((kind) => <KindCode key={kind} kind={kind} onOpen={onOpenKind} />)}</span>
        <dl className="du-preferences-counts">
          <div data-tone={inHand ? "accent" : undefined}><dt>{words.inHand}</dt><dd>{inHand}</dd></div>
          <div data-tone={waiting ? "warning" : undefined}><dt>{words.waiting}</dt><dd>{waiting}</dd></div>
          <div><dt>{words.had}</dt><dd>{had}{!!more && <b title={words.sinceMark(more)}>+{more}</b>}</dd></div>
          <div><dt>{words.last}</dt><dd>{lastAt === undefined ? words.never : <Timestamp at={lastAt} />}</dd></div>
        </dl>
      </li>;
    })}
  </ul>;
}

export interface ServiceLayerProps extends Omit<ServiceStandsProps, "current" | "ref">, RootProps<HTMLElement> {
  /** 下次启动才参加。 */
  pending?: boolean;
  current?: ServiceTarget;
  /** 这一层能去的地方，例如打开它的面板。 */
  actions?: ReactNode;
}

/** 插件带来的一层。有没有界面都用同一张，说清它声明了什么、此刻在做什么。 */
export function ServiceLayer({ layer, plugin, layerId = layerKey(layer), pending, current, actions, baseline, onOpenKind, className, style, ref }: ServiceLayerProps) {
  const words = useServiceWords(), { contract, name, says, saidAt, now } = layer, work = workOf(layer), here = current?.layer === layerId;
  const note = pending ? undefined : work === "gone" ? words.goneNote : work === "unseen" ? words.unseenNote : undefined;
  return <section style={style} ref={ref} className={cx("du-preferences-layer", className)} data-place={layerId} data-current={here && !current?.stand || undefined} tabIndex={-1} aria-label={layerTitle(words, layer)}>
    <header>
      <Badge size="sm" variant="outline">{words.contracts[contract] ?? contract}</Badge>
      {name && <strong>{name}</strong>}
      <LayerMark layer={layer} pending={pending} />
      {actions && <div className="du-preferences-layer-actions">{actions}</div>}
    </header>
    {says && <p className="du-preferences-says">{says}{saidAt !== undefined && <Timestamp at={saidAt} />}</p>}
    {note && <p className="du-preferences-note">{note}</p>}
    <ServiceStands layer={layer} plugin={plugin} layerId={layerId} baseline={baseline} current={here ? current?.stand : undefined} onOpenKind={onOpenKind} />
    {!!now?.untaken.length && <div className="du-preferences-untaken" data-tone={now.attached ? "warning" : undefined}>
      <span>{words.untaken}</span>{now.untaken.map((kind) => <KindCode key={kind} kind={kind} onOpen={onOpenKind} />)}
    </div>}
  </section>;
}

const cardTone = { success: "success", warning: "warning", danger: "danger" } as const;

/**
 * 把一个插件变成扩展目录里的一张卡。卡上的状态只说启用到哪一步，每一层自己说此刻在做什么。
 * 作者、简介、可做的操作由宿主补上：{ ...pluginItem(plugin), author, actions }。
 */
export function pluginItem(plugin: PluginPair, words: ServiceWords = serviceWords.zh): ExtensionItem {
  const entry = shownEntry(plugin), phase = phaseOf(plugin), { tone } = phaseLook[phase];
  return {
    id: plugin.name, title: plugin.name, version: entry.version, installed: isListed(plugin), enabled: startsNext(plugin),
    kinds: [...new Set(entry.layers.map(({ contract }) => words.contracts[contract] ?? contract))],
    status: { label: words.phases[phase], tone: tone in cardTone ? cardTone[tone as keyof typeof cardTone] : "neutral" },
    error: plugin.now?.error ?? plugin.next?.error,
    contributions: layersOf(entry).map(([id, layer]) => ({
      id, title: layerTitle(words, layer), hint: plugin.now ? sayWork(words, [layer], workOf(layer)) : words.pending, description: <ServiceStands layer={layer} />,
    })),
    actions: [],
  };
}
