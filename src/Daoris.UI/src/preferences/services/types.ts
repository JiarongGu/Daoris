import type { ReactNode } from "react";
import type { Moment } from "../../foundation/format.ts";
import type { Tone } from "../../foundation/utils.ts";

/* 一份读数。字段和道衍 VIEWS 里 extensions 那一行相同，宿主可以原样传进来。 */

/** follows 读已经放行的内容，谁也不用等它；takes 接过来办；intercepts 在别人读到之前先经手。 */
export type ServiceStance = "follows" | "takes" | "intercepts";

/** 一个服务此刻站着的一处。 */
export interface ServiceStand {
  does: ServiceStance;
  kinds: readonly string[];
  /** 这个服务自己手上的件数。 */
  inHand: number;
  /** 整个组还没有开始的件数。 */
  waiting: number;
  /** 本次启动以来整个组拿到的件数，只增不减。 */
  had: number;
  lastAt?: Moment;
}

export interface LayerNow {
  /** 连接还在。断开的服务哪里都不站。 */
  attached: boolean;
  stands: readonly ServiceStand[];
  /** 自己声明能处理，此刻却没有在接收的种类。 */
  untaken: readonly string[];
  /** 驱动此刻在几段会话里工作。 */
  turns?: number;
}

/** 插件带来的一层：平台、驱动、插件格式、服务、面板，或宿主自己的任何一种。 */
export interface PluginLayer {
  contract: string;
  name?: string;
  /** 服务自己报的最后一句话。 */
  says?: string;
  saidAt?: Moment;
  /** 此刻的情况。没有给，是没有人在看或这一层没有办法观察，不等于没有工作。 */
  now?: LayerNow;
}

/** running 参加了本次启动；failed 没能参加或中途停下；next 下次启动才参加；leaving 已关闭或移除，退出前仍在；off 已关闭。 */
export type PluginState = "running" | "failed" | "next" | "leaving" | "off";

/** 清单里的一条。运行中被更换或关闭的插件有两条：现在这一份，和下次启动的那一份。 */
export interface PluginEntry {
  name: string;
  version: string;
  state: PluginState;
  layers: readonly PluginLayer[];
  problem?: string;
}

/** 同一个插件的两条合在一起。 */
export interface PluginPair {
  name: string;
  now?: PluginEntry;
  next?: PluginEntry;
}

/** 指到哪里。layer 用 layerKey 得到，stand 用 standKey 得到；只写 plugin 就是整个插件。 */
export interface ServiceTarget {
  plugin: string;
  layer?: string;
  stand?: string;
}

export type PluginPhase = PluginState | "stopping" | "updating";

/**
 * unobserved 这一层的使用没有谁观察；unseen 可以观察，但现在没有读数；gone 连接没有了；
 * nowhere 在运行，没有登记任何位置；quiet 站着，还没有收到过；idle 驱动在，没有会话在用；served 收到过；busy 手上正有。
 */
export type LayerWork = "unobserved" | "unseen" | "gone" | "nowhere" | "quiet" | "idle" | "served" | "busy";

/* ---------- 需要留意的地方 ---------- */

interface Found { id: string; target: ServiceTarget }

/** 从一份读数里直接看得出来的问题。told 留给宿主：读数之外才知道的事。 */
export type ServiceFinding = Found & (
  | { what: "failed"; text?: string }
  | { what: "gone" }
  | { what: "untaken"; kinds: readonly string[] }
  | { what: "waiting"; waiting: number; inHand: number; does: ServiceStance; kinds: readonly string[] }
  | { what: "told"; title: ReactNode; note?: ReactNode; tone?: Tone }
);

/* ---------- 变化 ---------- */

interface Changed { id: string; at: Moment; target?: ServiceTarget }

/** 运行记录里的一件事，由宿主给。放行、改写、拒绝、代答的结论只在这里，读数里没有。 */
export type ServiceEvent = Changed & { what: "record"; title: ReactNode; note?: ReactNode; tone?: Tone };

/** 两份读数之间的一处差别，或运行记录里的一件事。 */
export type ServiceChange = ServiceEvent | Changed & (
  | { what: "listed"; phase: PluginPhase }
  | { what: "unlisted" }
  | { what: "phase"; from: PluginPhase; to: PluginPhase; text?: string }
  | { what: "attached" }
  | { what: "detached" }
  | { what: "stood" | "left"; does: ServiceStance; kinds: readonly string[] }
  | { what: "moved"; does: ServiceStance; kinds: readonly string[]; had: number; inHand: readonly [number, number]; waiting: readonly [number, number]; looks: number }
  | { what: "turns"; from: number; to: number }
  | { what: "said"; text: string }
  | { what: "recounted" }
  | { what: "watched" }
  | { what: "unwatched" }
);
