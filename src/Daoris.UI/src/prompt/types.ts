/*
  输入这一侧要用到的数据。全是平常的数据和回调：这里不认识任何厂家、宿主、账号或存储。
  消息、引用、参与者、许可与提问沿用对话目录的类型，同一份数据两边都能用。
*/
import type { ReactNode } from "react";
import type { IconName, IconSource } from "../foundation/icon.tsx";
import type { Attachment, Moment, Participant, Quote } from "../conversation/types.ts";

export type { Attachment, Handled, Moment, Participant, PermissionAnswer, PermissionChoice, PermissionData, QuestionAnswer, QuestionData, QuestionOption, Quote } from "../conversation/types.ts";

/* ---------------------------------------------------------------- 草稿 */

/** 夹在文字里的一枚标记：提到的文件、人、命令。整枚插入，整枚删除。 */
export interface PromptToken {
  id: string;
  /** file、person、command……由应用定，内置图标认识常见的几种。 */
  kind: string;
  /** 界面上显示的字。 */
  label: string;
  /** 交出去的原文，例如 @src/app.ts。 */
  text: string;
  detail?: string;
  icon?: IconName;
  /** 指的东西已经不在了：标记变成警示色，仍可发送。 */
  missing?: string;
  /** 命令后面还要写什么，光标停在后面时以浅字提示。 */
  args?: string;
}

export type PromptPart = string | PromptToken;

/** 一份草稿：文字与标记按先后排开。能直接存成 JSON。 */
export type PromptDraft = readonly PromptPart[];

export type DraftReason = "type" | "paste" | "insert" | "delete" | "undo" | "recall" | "clear" | "voice" | "outside";
/** 一份内容，和落笔时光标或选区在哪。撤销这样的跳动说不出在哪，就不写。 */
export interface DraftPoint { draft: PromptDraft; start?: number; end?: number }
export interface DraftMeta {
  reason: DraftReason;
  /** 这一笔是在哪一份上改的。应用手里的内容要是已经不同，用 rebaseDraft 只搬这一笔。 */
  from?: DraftPoint;
}

/* ---------------------------------------------------------------- 上下文 */

export type AttachmentForm = NonNullable<Attachment["kind"]> | "folder" | "paste" | "selection" | "screenshot" | "document" | "conversation" | "branch";

export interface PromptAttachment extends Omit<Attachment, "kind"> {
  kind?: AttachmentForm;
  /** 0 到 1。只在 state 为 loading 且知道进度时给。 */
  progress?: number;
  /** 名字下面的一行：第 12–40 行、main 分支、来自云盘。 */
  detail?: string;
  /** 粘贴与选区的开头几行，直接显示在卡片里。 */
  excerpt?: string;
  lines?: number;
  /** 大约占多少上下文。 */
  tokens?: number;
  /** 能用但要知道的事：这个模型不看图、只读前 2000 行。 */
  caution?: string;
  /** 每一轮都带着，不随这次发送离开。 */
  kept?: boolean;
  /** 这一张能做哪几样。不写时，给了回调的都能做。例如原文件已经不在手上的，只写 remove。 */
  acts?: readonly ("open" | "retry" | "unpack" | "remove")[];
}

export interface PromptQuote extends Quote {
  id: string;
  /** 对这段引用写的话。 */
  note?: string;
}

/* ---------------------------------------------------------------- @ 与 / */

export interface SuggestItem {
  id: string;
  label: string;
  detail?: string;
  icon?: IconSource;
  /** 行尾的浅字：快捷键、来源、时间。 */
  hint?: string;
  /** 同一来源里再分的小组。 */
  group?: string;
  keywords?: readonly string[];
  /** 不能选的原因。写了仍列出来，看得到为什么。 */
  unavailable?: string;
  /** 里面还有一层：文件夹、命令的子项。 */
  more?: boolean;
  /** 插入的标记，没写的字段按来源补齐。 */
  token?: Partial<PromptToken>;
  /** 不插标记，换成这段内容。 */
  insert?: string | PromptDraft;
  /** 命令的参数提示：[分支] [说明]。 */
  args?: string;
  /** 选中就做，不留在草稿里。 */
  run?: () => void;
}

export interface SuggestQuery {
  text: string;
  /** 已经走进的层，由外到内。 */
  path: readonly SuggestItem[];
  /** 查询过时后中止。 */
  signal: AbortSignal;
}

export interface PromptSource {
  id: string;
  title: string;
  /** 触发字符，通常是 @ 或 /。 */
  trigger: string;
  /** 视作同一个触发字符，例如中文输入法打出的 ＠ 和 、。 */
  aliases?: readonly string[];
  /** 出现在哪里才算：start 草稿开头，space 开头或空白之后，word 只要不接在英文单词后面。默认 @ 用 word，其余用 space。 */
  where?: "start" | "space" | "word";
  /** 数组由这里检索；函数自己检索，可以异步。 */
  items: readonly SuggestItem[] | ((query: SuggestQuery) => readonly SuggestItem[] | Promise<readonly SuggestItem[]>);
  /** 没有结果时说的话。 */
  empty?: string;
  /** 最多列几条，默认 8。其余要继续打字才出现，列表末尾会说明。 */
  limit?: number;
}

/* ---------------------------------------------------------------- 模型、力度、账号、预算 */

/** 一个模型能做什么。没有写的一项是没有报告，不是没有。 */
export interface ModelFacts {
  detail?: string | undefined;
  /** 上下文大小，令牌数。 */
  context?: number | undefined;
  /** 模型在调整设置、预留空间前所支持的上限。 */
  maxContext?: number | undefined;
  /** 除文字外还收什么。空数组是只收文字。 */
  accepts?: readonly ("image" | "audio" | "video" | "file")[] | undefined;
  /** 报告过的能力，短名照原样显示。 */
  features?: readonly string[] | undefined;
  /** 能调哪几档力度，从轻到重，写厂家自己的名字。没有报告时可以照着写，空数组是明确不能调。 */
  efforts?: readonly string[] | undefined;
  /** 不另外指定时用的那一档。 */
  defaultEffort?: string | undefined;
}

export interface ModelOption extends ModelFacts {
  id: string;
  name: string;
  /** 厂家自己的写法。和显示的名字不同就写在旁边，也搜得到。不写就是 id。 */
  code?: string | undefined;
  /** 分组标题，通常是厂家。 */
  maker?: string;
  icon?: IconSource;
  tags?: readonly string[];
  /** 选它需要的账号。不写则任何账号都行。 */
  accounts?: readonly string[];
  /** 说法和上面不一样的账号，各写完整的一份。上面写的是自动选择时都算数的。 */
  byAccount?: Readonly<Record<string, ModelFacts>> | undefined;
  /** 不能选的原因。 */
  unavailable?: string;
  /** 应用给的计费或额度说明，原样显示，这里不推算。 */
  cost?: string;
  /** 排到那一家的最后，放在“更多模型”下面。 */
  minor?: boolean;
  /** 选它会带来什么，选中时说出来：换了一家，账号要重新选。 */
  caution?: string;
}

/** 一家厂商。模型还没有报告时也列出来，说明为什么空着。 */
export interface ModelMaker {
  /** 与 `ModelOption.maker` 相同。 */
  name: string;
  /** 不写就用名字画一枚。 */
  icon?: IconSource;
  /** 没有列出模型的原因。 */
  note?: string;
  /** 没有列出来的模型，可以照着写它的名字。 */
  named?: boolean;
}

export interface EffortOption {
  id: string;
  name: string;
  detail?: string;
}

/** 速度档：同一个模型的不同服务档。 */
export interface TierOption {
  id: string;
  name: string;
  detail?: string;
  icon?: IconName;
  unavailable?: string;
}

/** 一段额度。每段各说各的，不合并，不推算没有报告的数。 */
export interface UsageWindow {
  id: string;
  label: string;
  /** 0 到 1，可以超过 1。没有报告就不写，也就不画进度。 */
  used?: number;
  /** 厂家原来的说法：142 / 500 次。 */
  value?: string;
  resets?: Moment;
  readAt?: Moment;
}

export type AccountState = "unchecked" | "signed-out" | "signing-in" | "ready" | "expired" | "limited" | "off";

export interface AccountOption {
  id: string;
  name: string;
  maker?: string;
  icon?: IconSource;
  plan?: string;
  state: AccountState;
  windows?: readonly UsageWindow[];
  note?: string;
}

/** 想要的配置。account 为空是自动选择，effort 不写是用模型自己的默认。 */
export interface RunChoice {
  model: string;
  effort?: string;
  account?: string | null;
  tier?: string;
}

/** 实际用上的。没有报告的字段留空，界面写“未报告”，不拿想要的顶替。 */
export interface RunReport {
  model?: string;
  effort?: string;
  account?: string;
  tier?: string;
  /** 与想要的不同时，原因是什么。 */
  reason?: string;
  at?: Moment;
}

export interface BudgetUnit {
  id: string;
  name: string;
  presets: readonly number[];
  min?: number;
  max?: number;
  step?: number;
  format?: (value: number) => string;
}

/** null 是不设上限。 */
export type BudgetValue = { unit: string; limit: number } | null;

/* ---------------------------------------------------------------- 权限与地点 */

export interface PermissionMode {
  id: string;
  name: string;
  detail: string;
  icon?: IconName;
  tone?: "neutral" | "accent" | "warning" | "danger";
  /** 切过去之前再问一次。Shift+Tab 轮换时会跳过它。 */
  confirm?: { title: string; detail: string; action: string };
  unavailable?: string;
}

export interface SwitchOption {
  id: string;
  label: string;
  detail?: string;
  icon?: IconName;
  on: boolean;
  unavailable?: string;
}

export interface PlaceOption {
  id: string;
  name: string;
  detail?: string;
  /** 所在的路径。名字右边浅浅地写到上一级，整条都搜得到，停在上面能看全。 */
  path?: string;
  /** 选着这一项等于还没选：按钮上改写这句，请人来选。读屏仍读出现在是什么。 */
  ask?: string;
  icon?: IconName;
  unavailable?: string;
  /** 相邻的同组选项共用一个小标题。 */
  group?: string;
}

/* ---------------------------------------------------------------- 发送、排队、送达 */

/** 现在能不能说话。running 是对方正在做事。 */
export type ComposerActivity = "idle" | "running" | "stopping" | "offline";

/**
 * 怎么送出去。
 *   send       平常发送
 *   queue      等这一轮做完再送
 *   steer      不打断，在下一个空隙递进去
 *   interrupt  停下手上的，马上听这句
 */
export type SendHow = "send" | "queue" | "steer" | "interrupt";

export interface PromptSubmission {
  draft: PromptDraft;
  /** 标记已换成原文。 */
  text: string;
  attachments: readonly PromptAttachment[];
  quotes: readonly PromptQuote[];
  how: SendHow;
  /** 命令行、记一笔等输入方式；平常为空。 */
  mode?: string;
  /** 定时发送的时刻。 */
  at?: number;
}

/** 首字符切换的输入方式：! 直接运行命令，# 记一笔。 */
export interface PromptMode {
  id: string;
  prefix: string;
  name: string;
  icon?: IconName;
  placeholder?: string;
  code?: boolean;
}

export interface SendLater { id: string; label: string; at: number; detail?: string }

export interface QueuedPrompt {
  id: string;
  text: string;
  attachments?: number;
  to?: Participant;
  /** waiting 按次序等；steering 已递过去、还没读到；held 有原因停着。 */
  state: "waiting" | "steering" | "sending" | "held" | "failed";
  problem?: string;
  at?: Moment;
  /** 定时发送。 */
  due?: Moment;
}

/** 一句话走到哪里了。 */
export type DeliveryStage = "sent" | "delivered" | "read" | "accepted";

export interface Delivery {
  id: string;
  to: Participant;
  /** 已经确认走到的一步。none 是还没离开这里。 */
  stage: DeliveryStage | "none";
  at?: Partial<Record<DeliveryStage, Moment>>;
  /** 停在这一步的原因。 */
  problem?: string;
  /** 对方收下时回的话。 */
  reply?: string;
}

/* ---------------------------------------------------------------- 建议与历史 */

export interface StarterPrompt {
  id: string;
  title: string;
  detail?: string;
  icon?: IconSource;
  category?: string;
  /** 点了以后填进草稿的内容，不写就用标题。 */
  draft?: string | PromptDraft;
}

export interface PromptRecord {
  id: string;
  draft: string | PromptDraft;
  at?: Moment;
  /** 在哪里说的。 */
  where?: string;
  pinned?: boolean;
}

export interface PromptTemplate {
  id: string;
  title: string;
  detail?: string;
  /** 空格用 {{名称}}，带默认值 {{名称=默认}}，给选项 {{名称:甲|乙}}。 */
  body: string;
  category?: string;
  icon?: IconSource;
}

/* ---------------------------------------------------------------- 上下文用量 */

export interface ContextPart {
  id: string;
  label: string;
  tokens: number;
  /** 分类色 1 到 8。 */
  hue?: 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;
}

export interface ContextUse {
  /** 不知道就不写，圆环画成虚线。 */
  used?: number;
  limit: number;
  parts?: readonly ContextPart[];
  /** 到这个比例会自动压缩。 */
  compactsAt?: number;
  compacting?: boolean;
}

/* ---------------------------------------------------------------- 语音 */

export type VoicePhase = "off" | "asking" | "connecting" | "listening" | "paused" | "finishing" | "thinking" | "speaking" | "reconnecting" | "ended" | "failed";
export type VoiceProblem = "denied" | "no-device" | "busy-device" | "network" | "unsupported" | "silent" | "other";

export interface VoiceCaption {
  id: string;
  who: "person" | "agent";
  text: string;
  done: boolean;
}

export interface VoiceState {
  phase: VoicePhase;
  /** 已经定下来的字。 */
  text: string;
  /** 还会改的字。 */
  partial: string;
  muted: boolean;
  captions: readonly VoiceCaption[];
  problem?: VoiceProblem;
  problemText?: string;
  /** 之前累计的毫秒数，暂停时不走。 */
  spent: number;
  /** 这一段从何时开始走。 */
  since?: number;
}

/** 宿主把麦克风、识别与通话的进展翻成这些事件送进来。组件从不自己打开麦克风。 */
export type VoiceEvent =
  | { type: "ask" }
  | { type: "connect" }
  | { type: "listen"; at: number }
  | { type: "partial"; text: string }
  | { type: "final"; text: string }
  | { type: "pause"; at: number }
  | { type: "finish"; at: number }
  | { type: "think" }
  | { type: "speak" }
  | { type: "caption"; caption: VoiceCaption }
  | { type: "mute"; muted: boolean }
  | { type: "reconnect" }
  | { type: "end"; at: number }
  | { type: "fail"; problem: VoiceProblem; text?: string; at?: number }
  | { type: "reset" };

/** 音量 0 到 1。走订阅，不经过 React 状态，每秒几十次也不会重画界面。 */
export interface LevelSource {
  subscribe: (listener: (level: number) => void) => () => void;
}

export interface VoiceDevice { id: string; name: string; detail?: string }

/* ---------------------------------------------------------------- 菜单 */

interface EntryBase {
  id: string;
  label: string;
  detail?: string;
  icon?: IconSource;
  unavailable?: string;
}

export type ToolEntry =
  | (EntryBase & { type?: "action"; shortcut?: string; danger?: boolean; onSelect: () => void })
  | (EntryBase & { type: "switch"; on: boolean; onChange: (on: boolean) => void })
  | (EntryBase & { type: "choice"; value: string; options: readonly { id: string; label: string; detail?: string; unavailable?: string }[]; onChange: (value: string) => void })
  | (EntryBase & { type: "menu"; entries: readonly ToolEntry[]; badge?: ReactNode })
  | { type: "line"; id: string }
  | { type: "heading"; id: string; label: string };
