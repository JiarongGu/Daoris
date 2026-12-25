import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { SearchField, Segmented } from "../../forms/index.ts";
import { Button } from "../../foundation/button.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Disclosure } from "../../foundation/disclosure.tsx";
import { Empty } from "../../foundation/empty.tsx";
import { useControlled, useRoving } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/icon.tsx";
import { cx, prefersStill } from "../../foundation/utils.ts";
import { ExtensionActions, type ExtensionAction } from "../extensions.tsx";
import { matchesPreference } from "../settings.tsx";
import type { ServiceLog } from "./changes.ts";
import { ServiceChanges } from "./ServiceChanges.tsx";
import { ServiceFindings } from "./Findings.tsx";
import { isWatched, kindRoutes, layersOf, pluginsOf, serviceFindings, shownEntry, standsOf } from "./model.ts";
import { KindRoutes } from "./Routes.tsx";
import { LayerMark, layerTitle, PhaseMark, PluginStages, ServiceLayer, stanceIcon } from "./Standing.tsx";
import type { PluginEntry, PluginLayer, PluginPair, ServiceEvent, ServiceFinding, ServiceStance, ServiceTarget } from "./types.ts";
import { useServiceWords } from "./words.tsx";
import "./services.css";

export interface ServiceDeskProps {
  /** 宿主给的最新一份读数。同一份保持同一个引用。 */
  plugins: readonly PluginEntry[];
  /** useServiceLog 的结果。给了才有变化和“从起点多了几件”。 */
  log?: ServiceLog;
  /** 运行记录里与插件有关的事，和变化排在一起。 */
  events?: readonly ServiceEvent[];
  /** 读数之外宿主才知道的问题，排在最前。 */
  findings?: readonly ServiceFinding[];
  /** 正在看哪里。不给就由这里自己记。 */
  target?: ServiceTarget;
  defaultTarget?: ServiceTarget;
  onTargetChange?: (target: ServiceTarget) => void;
  /** 宿主自己有搜索框时把词传进来，这里就不再放一个。 */
  query?: string;
  /** 能对这个插件做什么，例如启用、更新、移除。 */
  actions?: (plugin: PluginPair) => readonly ExtensionAction[];
  onAction?: (plugin: string, action: string) => void;
  /** 某一层能去的地方，例如打开它的面板、去看账号。 */
  layerActions?: (plugin: PluginPair, layer: PluginLayer) => ReactNode;
  /** 放在各层下面的内容，例如插件自己的面板。 */
  details?: (plugin: PluginPair) => ReactNode;
  className?: string;
}

const nothing: readonly never[] = [];
const stances: readonly ServiceStance[] = ["intercepts", "takes", "follows"];
const placed = (root: HTMLElement | null, place: string | undefined) =>
  place === undefined ? undefined : [...root?.querySelectorAll<HTMLElement>("[data-place]") ?? []].find((node) => node.dataset.place === place);

/**
 * 插件服务的检查台。左边按插件或按消息找，右边是选中的那个：装上、启用、在工作各到哪一步，每一层此刻在做什么，刚才变了什么。
 * 从问题、变化、消息去向都能走到具体的一处。只显示交进来的读数，不启动、不停下、也不拦截任何东西。
 */
export function ServiceDesk({ plugins: entries, log, events = nothing, findings: told = nothing, target, defaultTarget, onTargetChange, query: asked, actions, onAction, layerActions, details, className }: ServiceDeskProps) {
  const words = useServiceWords();
  const plugins = useMemo(() => pluginsOf(entries), [entries]), routes = useMemo(() => kindRoutes(entries), [entries]);
  const findings = useMemo(() => [...told, ...serviceFindings(entries)], [told, entries]);
  const changes = useMemo(() => [...events, ...log?.changes ?? []], [events, log?.changes]);
  const [at, setAt] = useControlled<ServiceTarget>(target, () => defaultTarget ?? findings[0]?.target ?? { plugin: plugins[0]?.name ?? "" }, onTargetChange);
  const [view, setView] = useState<"plugins" | "kinds">("plugins"), [typed, setQuery] = useState(""), [kind, setKind] = useState<string>();
  const query = asked ?? typed;
  const [jump, setJump] = useState<{ target: ServiceTarget; quiet?: boolean }>(), [kindJump, setKindJump] = useState<{ kind: string }>();
  const list = useRef<HTMLDivElement>(null), inspector = useRef<HTMLDivElement>(null);
  const roving = useRoving({ selector: "button", orientation: "vertical", loop: false });

  const locate = (next: ServiceTarget, quiet?: boolean) => { setAt(next); setJump({ target: next, quiet }); };
  const openKind = (next: string) => { setQuery(""); setView("kinds"); setKind(next); setKindJump({ kind: next }); };
  const back = () => {
    const root = list.current, node = root?.querySelector<HTMLElement>("[aria-current=true], [data-kind][data-current]") ?? root?.querySelector<HTMLElement>("nav button, [data-kind]");
    root?.scrollIntoView({ block: "start" });
    node?.focus({ preventScroll: true });
  };

  // 定位是人按出来的，读数自己更新时不动画面，也不抢焦点。
  useEffect(() => {
    const root = inspector.current;
    if (!jump || !root) return;
    const { layer, stand } = jump.target, stacked = !!list.current && root.offsetTop >= list.current.offsetTop + list.current.offsetHeight;
    const node = placed(root, layer && stand && `${layer} ${stand}`) ?? placed(root, layer) ?? root;
    node.scrollIntoView({ block: stacked && node === root ? "start" : "nearest", behavior: prefersStill() ? "auto" : "smooth" });
    if (!jump.quiet || stacked) node.focus({ preventScroll: true });
  }, [jump]);
  useEffect(() => {
    if (!kindJump) return;
    const node = [...list.current?.querySelectorAll<HTMLElement>("[data-kind]") ?? []].find((item) => item.dataset.kind === kindJump.kind);
    node?.scrollIntoView({ block: "nearest", behavior: prefersStill() ? "auto" : "smooth" });
    node?.focus({ preventScroll: true });
  }, [kindJump]);

  if (!plugins.length) return <div className={cx("du-preferences-services", className)}><Empty size="panel" title={words.none} /></div>;

  const watched = isWatched(entries) !== false, plugin = plugins.find(({ name }) => name === at.plugin);
  const shownPlugins = plugins.filter(({ name, now, next }) => matchesPreference(query, [name, ...[now, next].flatMap((entry) => entry?.layers.flatMap((layer) =>
    [layerTitle(words, layer), layer.contract, ...layer.now?.stands.flatMap(({ kinds }) => kinds) ?? [], ...layer.now?.untaken ?? []]) ?? [])]));
  const shownRoutes = routes.filter((route) => matchesPreference(query, [route.kind, ...[...stances.flatMap((does) => route[does]), ...route.declared].map(({ target: { plugin: name }, layer }) => `${name} ${layerTitle(words, layer)}`)]));
  const matched = view === "plugins" ? shownPlugins.length : shownRoutes.length;

  return <div className={cx("du-preferences-services", className)}>
    <ServiceFindings findings={findings} watched={watched} onLocate={locate} onOpenKind={openKind} />
    <div className="du-preferences-services-body">
      <div ref={list} className="du-preferences-services-list">
        <div className="du-preferences-services-find">
          {asked === undefined && <SearchField size="sm" aria-label={words.search} placeholder={words.search} value={query} onValueChange={setQuery} />}
          <Segmented size="sm" fill aria-label={words.desk} value={view} onValueChange={setView} options={[{ value: "plugins", label: words.byPlugin }, { value: "kinds", label: words.byKind }]} />
        </div>
        {!matched && <Empty size="line" title={query ? words.noMatch : words.unseenNote} actions={typed && <Button size="xs" onClick={() => setQuery("")}>{words.clear}</Button>} />}
        {view === "plugins" ? <nav aria-label={words.plugins} onKeyDown={roving}>{shownPlugins.map((item) => {
          const here = item.name === plugin?.name;
          return <section key={item.name} data-current={here || undefined}>
            <button type="button" aria-current={here && !at.layer || undefined} onClick={() => locate({ plugin: item.name }, true)}><strong>{item.name}</strong><PhaseMark plugin={item} /></button>
            {layersOf(shownEntry(item)).map(([key, layer]) => <button key={key} type="button" aria-current={here && at.layer === key || undefined} onClick={() => locate({ plugin: item.name, layer: key }, true)}>
              <span>{layerTitle(words, layer)}</span><LayerMark layer={layer} pending={!item.now} />
            </button>)}
          </section>;
        })}</nav> : <>
          <KindRoutes routes={shownRoutes} current={kind} onLocate={locate} />
          {matched > 0 && <p className="du-preferences-note">{words.routesNote}</p>}
        </>}
      </div>

      <div ref={inspector} className="du-preferences-inspector" tabIndex={-1} role="region" aria-label={at.plugin}>
        <Button className="du-preferences-services-back" size="xs" variant="ghost" icon="arrowUp" onClick={back}>{words.back}</Button>
        {plugin ? <Inspect key={plugin.name} plugin={plugin} at={at} log={log} onOpenKind={openKind}
          actions={onAction && actions && <ExtensionActions title={plugin.name} look="outline" actions={actions(plugin)} onAction={(action) => onAction(plugin.name, action)} />}
          layerActions={layerActions} details={details?.(plugin)} />
          : <Empty size="panel" title={`${at.plugin} · ${words.change.unlisted}`} />}
        {(log || events.length > 0) && <ServiceChanges changes={changes} since={log?.since} onMark={log?.mark} plugin={at.plugin} onLocate={locate} />}
      </div>
    </div>
    <Disclosure title={words.legend} icon="help" lazy>
      <div className="du-preferences-legend">
        <dl>{stances.map((does) => <div key={does}><dt><Icon name={stanceIcon[does]} size="sm" />{words.stances[does]}</dt><dd>{words.stanceAbout[does]}</dd></div>)}</dl>
        <ul>{words.legendNotes.map((note) => <li key={note}>{note}</li>)}</ul>
      </div>
    </Disclosure>
  </div>;
}

interface InspectProps {
  plugin: PluginPair;
  at: ServiceTarget;
  log?: ServiceLog;
  onOpenKind: (kind: string) => void;
  actions?: ReactNode;
  layerActions?: ServiceDeskProps["layerActions"];
  details?: ReactNode;
}

function Inspect({ plugin, at, log, onOpenKind, actions, layerActions, details }: InspectProps) {
  const words = useServiceWords(), entry = shownEntry(plugin), problem = plugin.now?.problem ?? plugin.next?.problem;
  const layers = layersOf(entry), aimed = layers.find(([key]) => key === at.layer)?.[1];
  // 没有读数时说不出那一处还在不在。
  const lost = at.layer !== undefined && (!aimed || at.stand !== undefined && !!aimed.now && !standsOf(aimed).some(([key]) => key === at.stand));
  return <>
    <header className="du-preferences-inspector-head">
      <h3>{plugin.name}<small>{entry.version}</small></h3>
      {actions && <div>{actions}</div>}
    </header>
    <PluginStages plugin={plugin} />
    {problem && <Callout tone={plugin.now?.state === "failed" ? "danger" : "warning"}>{problem}</Callout>}
    {lost && <p className="du-preferences-note" role="status">{words.moved}</p>}
    {layers.map(([key, layer]) => <ServiceLayer key={key} layer={layer} layerId={key} plugin={plugin.name} pending={!plugin.now} baseline={log?.baseline} current={at} onOpenKind={onOpenKind}
      actions={layerActions?.(plugin, layer)} />)}
    {details}
  </>;
}
