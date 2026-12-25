import { createContext, use, useMemo, type ReactNode } from "react";
import type { LayerWork, PluginPhase, ServiceStance } from "./types.ts";

/** 服务实况这一组自己说的话。时间写法和关闭、重试这类公用的在 foundation 的词表里。 */
export interface ServiceWords {
  /** 契约的名字。不认识的原样显示。 */
  contracts: Record<string, string>;
  stances: Record<ServiceStance, string>;
  stanceAbout: Record<ServiceStance, string>;
  stages: { installed: string; enabled: string; working: string };
  listed: string;
  unlisted: string;
  phases: Record<PluginPhase, string>;
  replacedBy: (version: string) => string;
  work: Record<LayerWork, string>;
  /** 本次启动没有它，或它没能参加。 */
  absent: string;
  pending: string;
  turns: (count: number) => string;
  holding: (count: number) => string;
  inHand: string;
  waiting: string;
  had: string;
  last: string;
  never: string;
  sinceMark: (count: number) => string;
  unseenNote: string;
  untaken: string;
  findings: string;
  allWell: string;
  unknownYet: string;
  failed: (plugin: string) => string;
  failedNote: string;
  gone: (layer: string) => string;
  goneNote: string;
  untakenBy: (layer: string) => string;
  untakenNote: (kinds: string) => string;
  held: (count: number) => string;
  heldNote: (inHand: number) => string;
  locate: string;
  whoTakes: string;
  desk: string;
  plugins: string;
  byPlugin: string;
  byKind: string;
  search: string;
  noMatch: string;
  clear: string;
  none: string;
  back: string;
  moved: string;
  nobody: Record<ServiceStance, string>;
  declared: string;
  wild: string;
  orderUnknown: string;
  routesNote: string;
  changes: string;
  changesNote: string;
  since: string;
  mark: string;
  hold: string;
  release: (fresh: number) => string;
  only: string;
  everyone: string;
  noChanges: string;
  earlier: (count: number) => string;
  record: string;
  legend: string;
  legendNotes: readonly string[];
  change: {
    listed: string; unlisted: string; attached: string; detached: string; stood: string; left: string;
    received: (stance: string, count: number) => string;
    settled: (stance: string, count: number) => string;
    queued: (stance: string) => string;
    /** 手上少了，却不知道结果。 */
    outcome: string;
    passed: string;
    looks: (count: number) => string;
    turns: (from: number, to: number) => string;
    recounted: string; recountedNote: string; watched: string; unwatched: string; unwatchedNote: string;
  };
}

/** 名字以西文结尾时，和后面的汉字之间空一格。 */
const before = (name: string) => /[\w)]$/.test(name) ? `${name} ` : name;

export const serviceChinese: ServiceWords = {
  contracts: { platform: "系统", drivers: "驱动", formats: "插件格式", services: "服务", displays: "面板" },
  stances: { intercepts: "拦截", takes: "接收", follows: "旁听" },
  stanceAbout: {
    intercepts: "在别人读到之前先经手，可以放行、改写、代答、拒绝或暂缓",
    takes: "接过来办，一件只交给组里的一个，办完答复",
    follows: "读已经放行的内容，谁也不用等它",
  },
  stages: { installed: "装上", enabled: "启用", working: "在工作" },
  listed: "在清单上",
  unlisted: "已从清单移除",
  phases: {
    running: "本次启动已启用", failed: "没能运行", next: "下次启动才启用", off: "已关闭",
    leaving: "已移除，退出前仍在用", stopping: "已关闭，退出前仍在用", updating: "退出前仍用这一版",
  },
  replacedBy: (version) => `之后换成 ${version}`,
  work: {
    unobserved: "已生效，用没用到看不出来", unseen: "暂时没有读数", gone: "没有在运行", nowhere: "在运行，还没有登记位置",
    quiet: "在岗，还没有收到过", idle: "在岗，没有会话在用", served: "在岗", busy: "正在工作",
  },
  absent: "本次启动没有在运行",
  pending: "下次启动后才会运行",
  turns: (count) => `正在 ${count} 段会话里工作`,
  holding: (count) => `手上正有 ${count} 件`,
  inHand: "手上",
  waiting: "在等",
  had: "本次启动",
  last: "最近",
  never: "还没有",
  sinceMark: (count) => `从起点到现在多了 ${count} 件`,
  unseenNote: "现在没有人在看，所以没有读数。不等于它停了。",
  untaken: "声明能处理，现在没有接收",
  findings: "需要留意",
  allWell: "这份读数里没有看到问题",
  unknownYet: "还没有读数，现在说不出有没有问题",
  failed: (plugin) => `${before(plugin)}没能运行`,
  failedNote: "没有说明原因。",
  gone: (layer) => `${before(layer)}没有在运行`,
  goneNote: "插件已经启用，但这个服务的连接没有了，现在没有任何内容经过它。",
  untakenBy: (layer) => `${before(layer)}有声明了却没接收的`,
  untakenNote: (kinds) => `它说自己能处理 ${kinds}，现在没有在任何地方接收。`,
  held: (count) => `${count} 件在等`,
  heldNote: (inHand) => inHand ? `手上正有 ${inHand} 件，后面的要等它。` : "手上没有正在办的，这几件还没有开始。",
  locate: "定位",
  whoTakes: "看这种消息的去向",
  desk: "插件与服务",
  plugins: "插件",
  byPlugin: "按插件",
  byKind: "按消息",
  search: "找插件、服务或消息种类",
  noMatch: "没有符合的插件或消息",
  clear: "清除搜索",
  none: "还没有装上插件",
  back: "回到清单",
  moved: "当时的位置现在不在了，下面是它所在的地方。",
  nobody: { intercepts: "没有插件拦截", takes: "没有插件接收", follows: "没有插件旁听" },
  declared: "声明能处理，没有接收",
  wild: "通配",
  orderUnknown: "几个拦截谁先谁后，读数里没有",
  routesNote: "只列插件带来的服务，道衍自带的不在内。所以这里没有接收的，不等于没有谁答复。种类按登记时的写法分开，通配的一行可能也包括别的行。",
  changes: "看到的变化",
  changesNote: "比较前后两份读数得来。标着“记录”的来自运行记录。",
  since: "起点",
  mark: "从现在重新比",
  hold: "停在这里看",
  release: (fresh) => fresh ? `看最新，多了 ${fresh} 条` : "继续更新",
  only: "只看这个插件",
  everyone: "全部",
  noChanges: "从起点到现在还没有变化",
  earlier: (count) => `再看更早的 ${count} 条`,
  record: "记录",
  legend: "这些词和数字是什么意思",
  legendNotes: [
    "“手上”是这个服务自己拿着的。“在等”和“本次启动”按整个接收组计算，同组别的成员办的也在内。",
    "读数隔一会儿看一次。两次之间来了又走的，只在“本次启动”的件数里看得出来。",
    "拦截之后是放行、改写还是拒绝，读数里没有，要看运行记录。",
    "关掉面板不会停下服务。启用或关闭插件，要到下次启动才生效。",
  ],
  change: {
    listed: "出现在清单上", unlisted: "不在清单上了", attached: "连上了", detached: "连接没有了", stood: "登记了", left: "撤下了",
    received: (stance, count) => `${stance}收到 ${count} 件`,
    settled: (stance, count) => `${stance}手上少了 ${count} 件`,
    queued: (stance) => `${stance}的件数变了`,
    outcome: "读数不说明结果。",
    passed: "两次读数之间已经离手。",
    looks: (count) => `${count} 次变化合在一起。`,
    turns: (from, to) => `工作中的会话 ${from} → ${to}`,
    recounted: "件数重新算起", recountedNote: "换了一次启动，此前的件数不再相比。",
    watched: "开始有读数", unwatched: "读数停了", unwatchedNote: "从这里到下次有读数之间，变化看不见。",
  },
};

export const serviceEnglish: ServiceWords = {
  contracts: { platform: "System", drivers: "Driver", formats: "Plugin format", services: "Service", displays: "Panel" },
  stances: { intercepts: "Intercepts", takes: "Takes", follows: "Follows" },
  stanceAbout: {
    intercepts: "Has it before anyone else reads it, and can let it on, change it, answer it, refuse it or hold it",
    takes: "Works on it and answers. Each one goes to a single member of the group",
    follows: "Reads what was let on. Nobody waits for it",
  },
  stages: { installed: "Installed", enabled: "Turned on", working: "At work" },
  listed: "On the list",
  unlisted: "Taken off the list",
  phases: {
    running: "In this start", failed: "Could not run", next: "From the next start", off: "Turned off",
    leaving: "Removed, in use until closing", stopping: "Turned off, in use until closing", updating: "This version until closing",
  },
  replacedBy: (version) => `then ${version}`,
  work: {
    unobserved: "In force. Its use is not observed", unseen: "No reading right now", gone: "Not running", nowhere: "Running, registered nowhere yet",
    quiet: "In place, nothing received yet", idle: "In place, no conversation uses it", served: "In place", busy: "Working",
  },
  absent: "Not running in this start",
  pending: "Runs after the next start",
  turns: (count) => count === 1 ? "At work in 1 conversation" : `At work in ${count} conversations`,
  holding: (count) => `${count} in hand now`,
  inHand: "In hand",
  waiting: "Waiting",
  had: "This start",
  last: "Last",
  never: "None yet",
  sinceMark: (count) => `${count} more since the starting point`,
  unseenNote: "Nobody is looking, so there is no reading. It may well be running.",
  untaken: "Says it can answer, takes it nowhere now",
  findings: "Needs a look",
  allWell: "Nothing wrong in this reading",
  unknownYet: "No reading yet, so there is no telling",
  failed: (plugin) => `${plugin} could not run`,
  failedNote: "It gave no reason.",
  gone: (layer) => `${layer} is not running`,
  goneNote: "The plugin is turned on, but this service has no connection. Nothing passes through it.",
  untakenBy: (layer) => `${layer} declares what it does not take`,
  untakenNote: (kinds) => `It says it can answer ${kinds}, and takes it nowhere now.`,
  held: (count) => `${count} waiting`,
  heldNote: (inHand) => inHand ? `${inHand} in hand now. The rest wait behind it.` : "Nothing is in hand. These have not been started.",
  locate: "Go there",
  whoTakes: "See where these go",
  desk: "Plugins and services",
  plugins: "Plugins",
  byPlugin: "By plugin",
  byKind: "By message",
  search: "Find a plugin, service or message kind",
  noMatch: "No plugin or message matches",
  clear: "Clear the search",
  none: "No plugins yet",
  back: "Back to the list",
  moved: "That place is gone. This is where it was.",
  nobody: { intercepts: "No plugin intercepts", takes: "No plugin takes", follows: "No plugin follows" },
  declared: "Declared, not taken",
  wild: "Pattern",
  orderUnknown: "The reading does not say which intercepts first",
  routesNote: "Only services that plugins brought are listed, so nobody taking a kind here does not mean nobody answers it. Kinds stand as they were registered. A pattern may cover other rows too.",
  changes: "Changes seen",
  changesNote: "From comparing one reading with the next. Those marked “Record” come from the run's own record.",
  since: "Since",
  mark: "Compare from now",
  hold: "Hold this view",
  release: (fresh) => fresh ? `Show the latest, ${fresh} more` : "Resume",
  only: "This plugin",
  everyone: "All",
  noChanges: "Nothing has changed since the starting point",
  earlier: (count) => `Show ${count} earlier`,
  record: "Record",
  legend: "What these words and numbers mean",
  legendNotes: [
    "In hand is what this service holds itself. Waiting and This start belong to the whole group, other members included.",
    "A reading is taken every so often. What comes and goes between two of them shows only in the count for this start.",
    "The reading does not say whether an interceptor let a message on, changed it or refused it. The record does.",
    "Closing a panel stops no service. Turning a plugin on or off takes effect at the next start.",
  ],
  change: {
    listed: "Joined the list", unlisted: "Left the list", attached: "Connected", detached: "Lost its connection", stood: "Registered:", left: "Withdrew:",
    received: (stance, count) => `${stance}: ${count} received`,
    settled: (stance, count) => `${stance}: ${count} fewer in hand`,
    queued: (stance) => `${stance}: numbers changed`,
    outcome: "The reading does not say how it ended.",
    passed: "Already out of hand between two readings.",
    looks: (count) => `${count} changes in one.`,
    turns: (from, to) => `Conversations at work ${from} → ${to}`,
    recounted: "Counting starts over", recountedNote: "This is another start. Earlier counts are not compared with it.",
    watched: "Readings began", unwatched: "Readings stopped", unwatchedNote: "Changes from here to the next reading cannot be seen.",
  },
};

const WordsContext = createContext<ServiceWords>(serviceChinese);

export interface ServiceWordsProviderProps {
  /** 在外层的词表上覆盖这些句子。整套英文用 serviceEnglish。 */
  words: Partial<ServiceWords>;
  children: ReactNode;
}

export function ServiceWordsProvider({ words, children }: ServiceWordsProviderProps) {
  const outer = use(WordsContext);
  const merged = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return <WordsContext value={merged}>{children}</WordsContext>;
}

export const useServiceWords = (): ServiceWords => use(WordsContext);
