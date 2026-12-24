import type { LayerWork, PluginEntry, PluginLayer, PluginPair, PluginPhase, ServiceFinding, ServiceStance, ServiceStand, ServiceTarget } from "./types.ts";

/* 只把一份读数换个角度摆出来。谁能收到什么、要不要放行，都由内核决定，这里不推算。 */

/** 同样的键第二次出现时加上序号，两组站在一处也分得开。 */
function keyed<T>(list: readonly T[], keyOf: (item: T) => string): [key: string, item: T][] {
  const seen = new Map<string, number>();
  return list.map((item) => {
    const key = keyOf(item), count = (seen.get(key) ?? 0) + 1;
    seen.set(key, count);
    return [count > 1 ? `${key}#${count}` : key, item];
  });
}

export const layerKey = ({ contract, name }: Pick<PluginLayer, "contract" | "name">): string => `${contract}/${name ?? ""}`;
export const standKey = ({ does, kinds }: Pick<ServiceStand, "does" | "kinds">): string => `${does}:${kinds.join(" ")}`;
export const layersOf = (entry: PluginEntry | undefined) => keyed(entry?.layers ?? [], layerKey);
export const standsOf = (layer: PluginLayer | undefined) => keyed(layer?.now?.stands ?? [], standKey);

/** 把清单里同名的两条合成一个插件，先后不变。 */
export function pluginsOf(entries: readonly PluginEntry[]): PluginPair[] {
  const found = new Map<string, PluginPair>();
  for (const entry of entries) {
    const later = entry.state === "next" || entry.state === "off";
    found.set(entry.name, { ...found.get(entry.name), name: entry.name, [later ? "next" : "now"]: entry });
  }
  return [...found.values()];
}

export const shownEntry = ({ now, next }: PluginPair): PluginEntry => (now ?? next)!;

/** 运行中被关闭或更换的，要连下次启动的安排一起说。 */
export function phaseOf({ now, next }: PluginPair): PluginPhase {
  if (now?.state === "leaving" && next) return next.state === "off" ? "stopping" : "updating";
  return (now ?? next)!.state;
}
/** 还在清单上。拿掉之后退出前仍在运行的不算。 */
export const isListed = ({ now, next }: PluginPair): boolean => !!next || now?.state !== "leaving";
/** 下次启动会不会带上它。 */
export const startsNext = ({ now, next }: PluginPair): boolean => next ? next.state === "next" : !!now && now.state !== "leaving";

const unobserved = new Set(["platform", "formats", "displays"]);

export function workOf({ contract, now }: PluginLayer): LayerWork {
  if (!now) return unobserved.has(contract) ? "unobserved" : "unseen";
  if (!now.attached) return "gone";
  if (now.turns || now.stands.some((stand) => stand.inHand > 0)) return "busy";
  if (contract === "drivers") return "idle";
  if (!now.stands.length) return "nowhere";
  return now.stands.some((stand) => stand.had > 0) ? "served" : "quiet";
}

const telling: readonly LayerWork[] = ["gone", "busy", "unseen", "served", "quiet", "idle", "nowhere", "unobserved"];
/** 整个插件此刻最该说的一句。本次启动没有带上它，就没有。 */
export function pluginWork({ now }: PluginPair): LayerWork | undefined {
  const all = new Set(now?.layers.map(workOf));
  return telling.find((work) => all.has(work));
}

/** 有人在看此刻的情况吗。没有哪一层能观察时是 undefined。 */
export function isWatched(entries: readonly PluginEntry[]): boolean | undefined {
  const layers = entries.flatMap((entry) => entry.state === "running" || entry.state === "leaving" ? entry.layers : []).filter((layer) => workOf(layer) !== "unobserved");
  return layers.length ? layers.some((layer) => layer.now) : undefined;
}

/** 从读数里直接看得出来的问题，急的在前。没有读数就不作判断。 */
export function serviceFindings(entries: readonly PluginEntry[]): ServiceFinding[] {
  const urgent: ServiceFinding[] = [], open: ServiceFinding[] = [], held: ServiceFinding[] = [];
  for (const { name: plugin, now: entry } of pluginsOf(entries)) {
    if (entry?.state === "failed") urgent.push({ id: `${plugin} failed`, what: "failed", target: { plugin }, text: entry.problem });
    for (const [layer, item] of layersOf(entry)) {
      const { now } = item, id = `${plugin} ${layer}`;
      if (!now) continue;
      if (!now.attached) {
        if (entry!.state !== "failed") urgent.push({ id: `${id} gone`, what: "gone", target: { plugin, layer } });
        continue;
      }
      if (now.untaken.length) open.push({ id: `${id} untaken`, what: "untaken", target: { plugin, layer }, kinds: now.untaken });
      for (const [stand, { does, kinds, waiting, inHand }] of standsOf(item)) {
        if (waiting) held.push({ id: `${id} ${stand}`, what: "waiting", target: { plugin, layer, stand }, waiting, inHand, does, kinds });
      }
    }
  }
  return [...urgent, ...open, ...held];
}

/* ---------- 换成按消息看 ---------- */

export interface KindPlace {
  target: ServiceTarget;
  layer: PluginLayer;
  stand?: ServiceStand;
}

/** 一种消息和站在它那里的插件服务。种类照登记时的写法分开，通配符不展开。 */
export interface KindRoute extends Record<ServiceStance, readonly KindPlace[]> {
  kind: string;
  wild: boolean;
  /** 声明能处理，但没有在接收。 */
  declared: readonly KindPlace[];
}

export function kindRoutes(entries: readonly PluginEntry[]): KindRoute[] {
  const found = new Map<string, { [Key in ServiceStance | "declared"]: KindPlace[] }>();
  const at = (kind: string) => {
    let route = found.get(kind);
    if (!route) found.set(kind, route = { intercepts: [], takes: [], follows: [], declared: [] });
    return route;
  };
  for (const { name: plugin, now: entry } of pluginsOf(entries)) for (const [key, layer] of layersOf(entry)) {
    for (const [spot, stand] of standsOf(layer)) for (const kind of stand.kinds) at(kind)[stand.does].push({ target: { plugin, layer: key, stand: spot }, layer, stand });
    for (const kind of layer.now?.untaken ?? []) at(kind).declared.push({ target: { plugin, layer: key }, layer });
  }
  return [...found].map(([kind, route]) => ({ kind, wild: /[*?]/.test(kind), ...route }))
    .sort((a, b) => Number(a.wild) - Number(b.wild) || a.kind.localeCompare(b.kind, "en"));
}
