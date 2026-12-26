// 运行与调度中心收什么、交出什么。全是普通数据和回调：不认识任何厂家、账号或宿主。
import type { IconSource } from "../foundation/Icon.tsx";
import type { HandoffData, Moment, Participant } from "../conversation/types.ts";

export type { HandoffData, Moment, Participant } from "../conversation/types.ts";

/**
 * 回调可以返回什么。返回 Promise 时，按下的地方一直显示进行中，直到它有结果；
 * 失败的原因就写在按下的地方，读的是 Error 的 message。
 */
export type Handled = unknown;

export type Tone = "neutral" | "accent" | "success" | "warning" | "danger" | "info";

/* ---------- 运行 ---------- */

/**
 * 一次运行此刻的处境。
 * limited 是额度用完在等重置，manual 是人接过去亲手做，moving 是正在搬到别处，recovering 是出错后自己在恢复。
 */
export type Phase =
  | "queued" | "starting" | "running" | "waiting" | "needs-you"
  | "pausing" | "paused" | "limited" | "manual" | "moving" | "recovering"
  | "stopping" | "done" | "failed" | "stopped";

export type PhaseGroup = "attention" | "active" | "held" | "finished";

export type RunAct = "start" | "pause" | "resume" | "stop" | "take-over" | "give-back" | "move" | "switch" | "retry" | "archive";

export interface Hold {
  /** 被什么拦住。 */
  reason: "limit" | "approval" | "answer" | "dependency" | "schedule" | "slot" | "person";
  /** 一句话：等谁、等什么。 */
  text: string;
  /** 知道什么时候能继续就写上，界面会倒数。 */
  until?: Moment;
}

export interface RunData {
  id: string;
  title: string;
  phase: Phase;
  who: Participant;
  /** 正在做的那一件事，一行。 */
  now?: string;
  project?: string;
  branch?: string;
  place?: PlaceData;
  /** 谁让它开始的。 */
  source?: "person" | "schedule" | "remote" | "agent";
  startedAt?: Moment;
  endedAt?: Moment;
  progress?: { done: number; total: number };
  hold?: Hold;
  error?: string;
  changes?: { files: number; added: number; removed: number };
  /** 花了多少，写成给人看的字：“18.4 万字”“约 ¥3.2”。 */
  spent?: string;
  unread?: boolean;
  /** 此刻能对它做什么。不给就是宿主给了回调的都能做。 */
  actions?: readonly RunAct[];
  /** 它下面同时在跑的后台任务与程序。 */
  background?: number;
}

/** 给了哪个回调，才画哪个按钮。 */
export interface RunHandlers {
  onOpen?: (run: string) => void;
  onStart?: (run: string) => Handled;
  /** step：做完手上这一步再停；now：立刻停，这一步算没做。 */
  onPause?: (run: string, when: "step" | "now") => Handled;
  /** note 是继续时交代的话，可以没有。 */
  onResume?: (run: string, note?: string) => Handled;
  onStop?: (run: string) => Handled;
  onTakeOver?: (run: string) => Handled;
  /** 交还需要写交代，由外面打开 GiveBackDialog。 */
  onGiveBack?: (run: string) => Handled;
  /** 由外面打开 MoveDialog。 */
  onMove?: (run: string) => Handled;
  /** 由外面打开 SwitchDialog。 */
  onSwitch?: (run: string) => Handled;
  onRetry?: (run: string) => Handled;
  onArchive?: (run: string) => Handled;
}

export interface Stage {
  id: string;
  title: string;
  state: "todo" | "now" | "done" | "failed" | "skipped" | "blocked";
  who?: Participant;
  description?: string;
  startedAt?: Moment;
  endedAt?: Moment;
}

export interface Checkpoint {
  id: string;
  title: string;
  at: Moment;
  /** 这之后改过的文件。 */
  changes?: { files: number; added: number; removed: number };
  /** 自动留的，还是人特意留的。 */
  kept?: boolean;
  /** 不能退回去的原因。 */
  locked?: string;
}

/** 退回时恢复什么。 */
export type RewindScope = "both" | "files" | "talk";

/* ---------- 后台 ---------- */

export interface BackgroundItem {
  id: string;
  /** agent 是派出去的帮手，program 是一直开着的程序，command 是跑完就结束的命令，watch 是盯着某件事。 */
  kind: "agent" | "program" | "command" | "watch";
  title: string;
  /** 真正执行的那一行。 */
  command?: string;
  phase: Extract<Phase, "queued" | "starting" | "running" | "waiting" | "needs-you" | "recovering" | "stopping" | "done" | "failed" | "stopped">;
  who?: Participant;
  /** 属于哪一次运行。 */
  run?: string;
  now?: string;
  startedAt?: Moment;
  endedAt?: Moment;
  progress?: { done: number; total: number };
  /** 最近几行输出。 */
  tail?: readonly string[];
  /** 前面还有多少行没给。 */
  omitted?: number;
  address?: string;
  exitCode?: number;
  restarts?: number;
  error?: string;
  unread?: boolean;
  load?: { cpu?: number; memory?: string };
}

export interface BackgroundHandlers {
  onOpen?: (id: string) => void;
  onStop?: (id: string) => Handled;
  onRestart?: (id: string) => Handled;
  onDismiss?: (id: string) => Handled;
  /** 打开程序给出的地址。没有这个回调，地址只是可以复制的字。 */
  onAddress?: (id: string, address: string) => void;
  /** 看完整输出。 */
  onOutput?: (id: string) => void;
}

/* ---------- 地点 ---------- */

/** 活在哪里干。 */
export interface PlaceData {
  id: string;
  kind: "folder" | "worktree" | "container" | "remote" | "cloud";
  name: string;
  /** 路径、机器名、区域。 */
  description?: string;
  state?: "ready" | "asleep" | "starting" | "busy" | "offline" | "failed";
  /** 选不了的原因。 */
  blocked?: string;
  error?: string;
  /** 几条要紧的事实：“16 核”“断网”“保留 7 天”。 */
  facts?: readonly string[];
  recommended?: boolean;
}

export interface SetupStep {
  id: string;
  title: string;
  state: "todo" | "running" | "done" | "failed" | "skipped";
  description?: string;
  startedAt?: Moment;
  endedAt?: Moment;
  output?: readonly string[];
}

/** 搬家之前逐项看过的事。 */
export interface MoveCheck {
  id: string;
  title: string;
  /** ok 照搬；note 需要知道；stop 不解决就搬不了；checking 还在看。 */
  state: "ok" | "note" | "stop" | "checking";
  description?: string;
  /** 能当场解决时，按钮上写什么。 */
  fix?: string;
}

/* ---------- 定时 ---------- */

/** 一次定时运行的结果。 */
export interface ScheduleOutcome {
  id: string;
  at: Moment;
  state: "done" | "failed" | "skipped" | "missed" | "stopped" | "running";
  took?: number;
  /** 一句话结果，或没有跑的原因。 */
  text?: string;
  run?: string;
}

/* ---------- 遥控 ---------- */

export interface RemoteDevice {
  id: string;
  name: string;
  kind: "phone" | "tablet" | "desktop" | "web" | "watch";
  /** 能做到哪一步：只看、能说话和批准、能完全操作。 */
  reach: "view" | "steer" | "full";
  state: "active" | "idle" | "offline";
  seenAt?: Moment;
  /** 就是正在用的这一台。 */
  own?: boolean;
  description?: string;
}

export interface Pairing {
  code: string;
  link?: string;
  expiresAt?: Moment;
}

export interface LinkState {
  state: "online" | "connecting" | "retrying" | "offline";
  /** 第几次重连。 */
  attempt?: number;
  /** 下一次重连的时刻。 */
  nextAt?: Moment;
  /** 断开之后攒下、还没送出去的话。 */
  queued?: number;
  since?: Moment;
  error?: string;
}

/* ---------- 编队 ---------- */

/** 一次交接，加上它在接力里的位置。 */
export interface BatonLeg {
  id: string;
  who: Participant;
  role: string;
  state: "done" | "now" | "next" | "returned" | "failed";
  /** 宿主对这一棒结果的说法，代替默认的那个词。 */
  said?: string;
  /** 这一棒做成了什么，或者要做什么。 */
  text?: string;
  startedAt?: Moment;
  endedAt?: Moment;
  handoff?: HandoffData;
}

/* ---------- 质量 ---------- */

export interface GateVerdict {
  id: string;
  who: Participant;
  /** 从哪个角度看：“事实”“代码”“读起来”。 */
  angle?: string;
  /** failed 是没看成，rejected 是看了觉得不行。 */
  state: "todo" | "running" | "passed" | "changes" | "rejected" | "failed" | "waived";
  /** 还没解决的问题有几个。 */
  open?: number;
  text?: string;
  /** 看完之后内容又改过，结论过时了。 */
  stale?: boolean;
  /** 还差这一位，不能放行。由宿主照自己的规矩算。 */
  holds?: boolean;
  required?: boolean;
  at?: Moment;
}

export interface RepairRound {
  id: string;
  /** 第几轮。 */
  number: number;
  who?: Participant;
  found: number;
  fixed: number;
  open: number;
  text?: string;
  at?: Moment;
}

/* ---------- 通知与恢复 ---------- */

export interface AlertData {
  id: string;
  kind: "needs-you" | "failed" | "done" | "limit" | "handoff" | "schedule" | "note";
  title: string;
  text?: string;
  at: Moment;
  from?: Participant;
  /** 属于哪次运行、哪个项目。 */
  source?: { id: string; name: string };
  read?: boolean;
  /** 到这个时刻再提醒。 */
  snoozedUntil?: Moment;
  actions?: readonly { id: string; label: string; primary?: boolean; danger?: boolean }[];
}

export interface RecoveryOption {
  id: string;
  title: string;
  /** 选它会发生什么，会丢什么。 */
  description?: string;
  icon?: IconSource;
  recommended?: boolean;
  danger?: boolean;
  disabled?: string;
}

export interface RecoveryAttempt {
  id: string;
  at: Moment;
  text: string;
  result: "failed" | "worked" | "running";
  description?: string;
}

export interface FailureData {
  id: string;
  title: string;
  /** 用平常的话说发生了什么。 */
  text: string;
  at?: Moment;
  who?: Participant;
  /** 哪些还在。让人先放心。 */
  kept?: readonly string[];
  /** 哪些没了。 */
  lost?: readonly string[];
  attempts?: readonly RecoveryAttempt[];
  /** 自己会再试的时刻。 */
  retryAt?: Moment;
  retries?: { done: number; total: number };
  options?: readonly RecoveryOption[];
  /** 原始报错，默认收起。 */
  raw?: string;
}
