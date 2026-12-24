// 这个示例里的“宿主”：一段本地脚本。它决定每一步之后读数和运行记录各写什么，界面只负责显示。
// 真实的读数由内核给出，经道衍的 VIEWS 送来；换成真实宿主时，去掉这个文件，把 extensions 那一行交给 ServiceDesk。
import { layerKey, standKey, type LayerNow, type PluginEntry, type ServiceEvent, type ServiceStand, type ServiceTarget } from "../../../src/preferences/index.ts";

export const tidePlugin = "潮汐观测台", logPlugin = "夜航日志", birdPlugin = "鸟鸣识别", chartPlugin = "海图";
const tide = "act.tide@1", calibrate = "act.calibrate@1", nightlog = "act.nightlog@1", listen = "act.listen@1";

interface Count { had: number; lastAt?: number }
export interface Station {
  /** 清单上的开关，下次启动才生效。 */
  enabled: boolean;
  /** 本次启动带上了它。 */
  running: boolean;
  /** 采集服务的连接。 */
  attached: boolean;
  calibrating: boolean;
  busy: boolean;
  hand?: number;
  queue: readonly number[];
  /** 已经记下的是第几次观测。 */
  kept: readonly number[];
  sent: number;
  gate: Count;
  desk: Count;
  log: Count;
  noted: { count: number; at: number };
  /** 补上了声音模型。下次启动才会再试，所以和有没有跑起来分开记。 */
  repaired: boolean;
  listening: boolean;
  restarted: boolean;
  events: readonly ServiceEvent[];
  /** 这一步之后看哪里。 */
  tip: string;
}

export type Step = "send" | "repeat" | "busy" | "calibrate" | "drop" | "restart" | "toggle" | "repair";

const beginning = new Date(2026, 4, 14, 9, 0).getTime();
export const levelAt = (n: number) => Number((1.64 + 0.42 * Math.sin((n - 1) / 2.1)).toFixed(2));
export const timeOf = (n: number) => beginning + n * 600_000;

const service = layerKey({ contract: "services", name: "tide" });
const spot = (does: ServiceStand["does"], kind = tide): ServiceTarget => ({ plugin: tidePlugin, layer: service, stand: standKey({ does, kinds: [kind] }) });
const gateAt = spot("intercepts"), deskAt = spot("takes"), serviceAt: ServiceTarget = { plugin: tidePlugin, layer: service };

type Told = [title: string, note?: string, tone?: ServiceEvent["tone"], target?: ServiceTarget];
const tell = (station: Station, at: number, tip: string, ...told: Told[]): Station => ({
  ...station, tip, events: [...station.events, ...told.map(([title, note, tone, target], n): ServiceEvent => ({ id: `record-${station.events.length + n}`, what: "record", at, title, note, tone, target }))],
});
const more = ({ had }: Count, at: number, by = 1): Count => ({ had: had + by, lastAt: at });
const nth = (n: number) => `第 ${n} 次观测`;

export function create(now: number): Station {
  const before = now - 4 * 60_000, count = { had: 4, lastAt: before };
  return tell({
    enabled: true, running: true, attached: true, calibrating: false, busy: false, queue: [], kept: [1, 2, 3, 4], sent: 4,
    gate: count, desk: count, log: count, noted: { count: 4, at: before }, repaired: false, listening: false, restarted: false, events: [], tip: "",
  }, before, "先重发一次上一条观测。它会经过拦截，但不会到接收那里。",
  ["采集服务注册了自己", "先登记拦截和接收，再开始读。面板是另一件贡献，不影响它。", "accent", serviceAt],
  [`记下了前 4 次观测`, undefined, "success", deskAt]);
}

export function step(old: Station, what: Step, at: number): Station {
  const { attached, running, queue, hand } = old;
  switch (what) {
    case "send": {
      const n = old.sent + 1;
      if (!running) return tell(old, at, "插件没有启用，请求会马上被退回，不会一直等。", [`${nth(n)}被退回`, `没有谁接收 ${tide}。`, "warning", { plugin: tidePlugin }]);
      const sent = { ...old, sent: n, log: more(old.log, at), noted: { count: old.noted.count + 1, at } };
      if (!attached) return tell({ ...sent, queue: [...queue, n] }, at, "没有服务在接收，读数里也看不到它在等。重启道衍后再看。", [`${nth(n)}没有人接`, "采集服务的连接没有了，请求留在接收组里等它回来。", "warning", serviceAt]);
      const through: Told = [`拦截放行了${nth(n)}`, undefined, undefined, gateAt], gate = more(old.gate, at);
      if (!old.busy) return tell({ ...sent, gate, desk: more(old.desk, at), kept: [...old.kept, n] }, at, "拦截、接收、旁听各多了 1 件。夜航日志没有界面，也一样收到了。", through, [`采集服务记下了${nth(n)}`, `${levelAt(n)} 米`, "success", deskAt]);
      if (hand === undefined) return tell({ ...sent, gate, desk: more(old.desk, at), hand: n }, at, "接收的“手上”变成 1。再发一次，看它后面排起来。", through, [`采集服务接过了${nth(n)}`, "仪器占着，还没有办完。", undefined, deskAt]);
      return tell({ ...sent, gate, queue: [...queue, n] }, at, "“需要留意”里多了一条在等的。点“定位”看是谁拿着前一件。", through);
    }
    case "repeat": return tell({ ...old, gate: more(old.gate, at) }, at, "拦截多了 1 件，接收和旁听都没有变，趋势图也没有多出一个点。",
      [`拦截代答了重复的${nth(old.sent)}`, "这个编号已经收过。没有往下送，也没有写第二遍。", "warning", gateAt]);
    case "busy": {
      if (!old.busy) return tell({ ...old, busy: true }, at, "仪器占住了，但读数里还没有变化。发两次观测再看。", ["仪器占住了", undefined, undefined, serviceAt]);
      const done = [...hand === undefined ? [] : [hand], ...queue];
      return tell({ ...old, busy: false, hand: undefined, queue: [], kept: [...old.kept, ...done], desk: queue.length ? more(old.desk, at, queue.length) : old.desk }, at, done.length ? "在等的都办完了，那条提醒也跟着消失。" : "仪器空出来了，这期间没有观测。",
        ["仪器空出来了", done.length ? `依次记下了第 ${done.join("、")} 次观测。` : undefined, done.length ? "success" : undefined, done.length ? deskAt : serviceAt]);
    }
    case "calibrate": return tell({ ...old, calibrating: true }, at, "“声明能处理却没有接收”的提醒消失了。插件运行中也能给自己加位置，不用重启。", ["采集服务又登记了校准接收", "它在运行中自己加了一处。", "accent", spot("takes", calibrate)]);
    case "drop": return tell({ ...old, attached: false, busy: false, hand: undefined, queue: hand === undefined ? queue : [hand, ...queue] }, at, "插件仍写着“已启用”，“在工作”那一栏却变了。这是两件事。",
      ["采集服务的连接断开了", hand === undefined ? undefined : `手上的${nth(hand)}退回接收组，等它回来。`, "danger", serviceAt]);
    case "toggle": return tell({ ...old, enabled: !old.enabled }, at, running === !old.enabled ? "和本次启动一致，下次启动不会有变化。" : "开关改了，正在运行的没有变。重启道衍后才生效。",
      [old.enabled ? `关闭了${tidePlugin}` : `启用了${tidePlugin}`, "下次启动生效。", undefined, { plugin: tidePlugin }]);
    case "repair": return tell({ ...old, repaired: true }, at, "文件补上了，但它要到下次启动才会再试。", ["补上了声音模型文件", undefined, undefined, { plugin: birdPlugin }]);
    case "restart": {
      const waiting = [...hand === undefined ? [] : [hand], ...queue], back = old.enabled, again = { had: 0 };
      const told: Told[] = [["道衍重新启动了", "所有件数从头算起。"]];
      if (waiting.length) told.push(back ? [`采集服务回来，先办完了第 ${waiting.join("、")} 次观测`, undefined, "success", deskAt] : [`第 ${waiting.join("、")} 次观测被退回`, `${tidePlugin}已经关闭，没有谁接收。`, "warning", { plugin: tidePlugin }]);
      return tell({
        ...old, running: back, attached: back, busy: false, hand: undefined, queue: [], restarted: true, listening: old.repaired, gate: again, log: again,
        desk: back && waiting.length ? more(again, at, waiting.length) : again, kept: back ? [...old.kept, ...waiting] : old.kept,
      }, at, `件数重新算起，之前的不再拿来比。${old.restarted ? "" : "海图也从这次启动开始运行。"}`, ...told);
    }
  }
}

/** 此刻的读数。没有人在看时不给 now，启用到哪一步仍然知道。 */
export function readingOf(station: Station, looking: boolean): PluginEntry[] {
  const { running, enabled, attached, calibrating, restarted, listening } = station;
  const seen = (now: LayerNow) => (looking ? now : undefined);
  const stand = (does: ServiceStand["does"], kind: string, count: Count = { had: 0 }, inHand = 0, waiting = 0): ServiceStand => ({ does, kinds: [kind], ...count, inHand, waiting });
  const tideNow: LayerNow = !attached ? { attached, stands: [], untaken: [tide, calibrate] } : {
    attached, untaken: calibrating ? [] : [calibrate],
    stands: [stand("intercepts", tide, station.gate), stand("takes", tide, station.desk, station.hand === undefined ? 0 : 1, station.queue.length), ...calibrating ? [stand("takes", calibrate)] : []],
  };
  const later = [{ contract: "platform" }, { contract: "services" }, { contract: "displays" }];
  return [
    ...running ? [{ name: tidePlugin, version: "2.2", state: enabled ? "running" as const : "leaving" as const, layers: [
      { contract: "services", name: "tide", says: `已记下 ${station.kept.length} 次观测，最近一次 ${levelAt(station.kept.at(-1) ?? 1)} 米。`, now: seen(tideNow) },
      { contract: "platform" }, { contract: "displays", name: "tide" },
    ] }] : [],
    ...!running || !enabled ? [{ name: tidePlugin, version: "2.2", state: enabled ? "next" as const : "off" as const, layers: later }] : [],
    { name: logPlugin, version: "1.0", state: "running", layers: [{ contract: "services", name: "nightlog", says: `日志里有 ${station.noted.count} 条。`, saidAt: station.noted.at,
      now: seen({ attached: true, stands: [stand("takes", nightlog), stand("follows", tide, station.log)], untaken: [] }) }] },
    listening ? { name: birdPlugin, version: "0.4", state: "running", layers: [{ contract: "services", name: "birds", now: seen({ attached: true, stands: [stand("takes", listen)], untaken: [] }) }] }
      : { name: birdPlugin, version: "0.4", state: "failed", layers: [], problem: "没有找到声音模型文件，所以没有启动。" },
    restarted ? { name: chartPlugin, version: "3.1", state: "running", layers: [{ contract: "services", name: "chart", now: seen({ attached: true, stands: [], untaken: [] }) }, { contract: "displays", name: "chart" }] }
      : { name: chartPlugin, version: "3.1", state: "next", layers: [{ contract: "services" }, { contract: "displays" }] },
  ];
}
