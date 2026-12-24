// What the conversation components are given. Plain data and callbacks only: nothing here knows a host, a store or an account.
import type { ReactNode } from "react";

/** 时刻：毫秒数、ISO 文字或 Date。 */
export type Moment = number | string | Date;

export type ConversationSize = "small" | "medium" | "large";

/** 回调可以返回什么。返回 Promise 时按钮一直转圈到有结果；失败原因显示在按下的地方。 */
export type Handled = unknown;

export type ParticipantTone = 1 | 2 | 3 | 4 | 5 | 6;

export interface Participant {
  id: string;
  name: string;
  /** 不写就是智能体。 */
  kind?: "person" | "agent" | "system";
  /** 在这里的分工，例如主笔、审阅。 */
  role?: string;
  maker?: string;
  model?: string;
  avatar?: ReactNode;
  /** 有自己样子的一位，例如有头像的伙伴。整张脸由 ConversationProvider 的 faces 来画，换了头像处处跟着换。 */
  face?: string;
  /** 不写就按编号算出来，同一位在各处颜色一致。 */
  tone?: ParticipantTone;
}

/** 运行、工具、步骤、成员和对话共用的一套状态。 */
export type RunState = "queued" | "running" | "waiting" | "needs-you" | "done" | "failed" | "stopped" | "idle";

export interface Attachment {
  id: string;
  /** 这份文件在收件会话中的版本号。 */
  revision?: number | undefined;
  name: string;
  /** 字节数。 */
  size?: number;
  kind?: "file" | "image" | "text" | "link";
  /** 附件里显示的小图地址。 */
  preview?: string;
  /** 没有现成的小图时怎么取。附件第一次进入视野才取，取不到就画类型图标。同一张图每次给同一个函数，换了函数会重新取。 */
  loadPreview?: () => Promise<string | undefined>;
  state?: "ready" | "loading" | "failed";
  problem?: string;
  /** 里面的文字。给了，查找就找得到附件里写了什么。会话流里不显示它。 */
  text?: string;
}

export interface Quote {
  text: string;
  from?: string;
  /** 引自哪条消息，点它能回到原处。说不准是哪一条时不写。 */
  message?: string;
}

export interface Given {
  /** 这是什么，例如“任务说明”。写在它上面；和 `from` 的名字一样时只写一次。 */
  as: string;
  /** 智能体要回应它，所以和人的提问一样，从这里开始新的一轮。只是让这一轮接着做下去时不写。 */
  asks?: boolean;
  /** 它是一条回信时，写它回的是哪一条内容，例如派活的那张卡片。中间隔了别的提问，也能归到原来那一问。知道是回信、却说不准回的是哪一条时写 `null`，这样哪一问都不算；不是回信就不写，它接着上面的往下做。 */
  answers?: string | null;
  /** 它回的那件事叫什么，写在这一行上。 */
  about?: string;
}

export interface MessageData {
  id: string;
  from: Participant;
  text: string;
  at?: Moment;
  /** 不写就是已完成。 */
  state?: "sending" | "queued" | "streaming" | "done" | "stopped" | "failed";
  /** 没送到或没写完的原因。 */
  problem?: string;
  /** 只对某一位说时写明对谁说。 */
  to?: Participant;
  /** 从别处交到智能体手里的话：任务说明、另一处对话发来的消息、接手时的交代。它不是这里的人说的，也不是回答，所以单独画成一块。 */
  given?: Given;
  attachments?: Attachment[];
  quote?: Quote | readonly Quote[];
  edited?: boolean;
  /** 现在看的是第几个版本，从 1 数起。 */
  version?: { current: number; count: number };
}

export interface ReasoningData {
  id: string;
  from?: Participant;
  text?: string;
  /** `withheld` 表示模型提供方不公开推理内容。 */
  state: "running" | "done" | "stopped" | "withheld";
  startedAt?: Moment;
  endedAt?: Moment;
}

export type ToolKind = "read" | "edit" | "create" | "delete" | "command" | "search" | "web" | "agent" | "tool";

export interface DiffText {
  type: "diff";
  /** 统一格式的补丁，可以包含多个文件。 */
  patch?: string;
  /** 或者给前后两份文字，由组件比较。 */
  before?: string;
  after?: string;
  path?: string;
}

export type ToolOutput =
  | { type: "text"; text: string; language?: string; path?: string; omitted?: number }
  | { type: "terminal"; text: string; omitted?: number }
  | DiffText
  | { type: "matches"; matches: { path: string; line?: number; text?: string }[]; total?: number }
  | { type: "links"; links: { title: string; url: string; text?: string }[] }
  | { type: "image"; src: string; alt: string }
  /** `text` 是画出来的文字，给了才找得到。 */
  | { type: "custom"; render: () => ReactNode; text?: string };

export interface ToolCallData {
  id: string;
  kind: ToolKind;
  /** 工具自己的名字，种类说不清时用。 */
  name?: string;
  target?: string;
  /** 位置只供显示，打开文件和匹配操作仍用原路径。 */
  line?: number;
  /** 一次动了几个文件，`target` 是其中第一个。只有一个时不写。 */
  files?: number;
  state: "queued" | "running" | "needs-you" | "done" | "failed" | "stopped" | "refused";
  startedAt?: Moment;
  endedAt?: Moment;
  delta?: { added: number; removed: number };
  input?: string | Record<string, unknown>;
  output?: ToolOutput | ToolOutput[];
  problem?: string;
  exitCode?: number;
}

export interface WorkData {
  id: string;
  from?: Participant;
  calls: ToolCallData[];
}

export interface PermissionChoice {
  id: string;
  label: string;
  /** 选了它，以后会怎样。 */
  detail?: string;
  effect: "allow" | "refuse";
}

export interface PermissionData {
  id: string;
  from: Participant;
  /** 用一句话说清要做什么。 */
  title: string;
  /** 智能体为什么要这样做。 */
  reason?: string;
  call?: Pick<ToolCallData, "kind" | "name" | "target" | "input" | "output">;
  risk?: "low" | "high";
  /** 风险在哪里。`high` 时显示。 */
  warning?: string;
  /** 不写就是：允许一次、这个对话里都允许、不允许。 */
  choices?: PermissionChoice[];
  state: "waiting" | "pending" | "allowed" | "refused" | "expired" | "ended";
  /** 实际处理结果。用户的选择单独保留在 answer。 */
  outcome?: string;
  /** 到这时还没回答就失效，卡片上显示剩余时间。 */
  deadline?: Moment;
  /** 选了什么，由谁选的。 */
  answer?: { label: string; by?: string; at?: Moment; note?: string };
}

export interface PermissionAnswer {
  choice: string;
  effect: "allow" | "refuse";
  note?: string;
}

export interface QuestionOption {
  id: string;
  label: string;
  detail?: string;
  recommended?: boolean;
  /** 不能选的原因。填了就不能选。 */
  disabled?: string;
}

export interface QuestionData {
  id: string;
  from: Participant;
  title: string;
  /** Markdown 文字。 */
  detail?: string;
  options: QuestionOption[];
  multiple?: boolean;
  /** 允许人自己写答案。 */
  open?: boolean;
  /** 允许人交给智能体决定。 */
  delegable?: boolean;
  state: "waiting" | "answered" | "withdrawn";
  answer?: { options: string[]; text?: string; delegated?: boolean; at?: Moment };
}

export interface QuestionAnswer {
  options: string[];
  text?: string;
  delegated?: boolean;
}

export interface HandoffItem {
  id: string;
  kind: "file" | "context" | "decision" | "open" | "branch";
  label: string;
  detail?: string;
}

export interface HandoffData {
  id: string;
  from: Participant;
  to: Participant;
  /** 交接什么，几个字说清。 */
  title: string;
  /** 只是问一句，等的是答复，不是把事情交出去。说法跟着换成“问”和“已答复”。 */
  asks?: boolean;
  /** 同一位接着做，只换了背后的模型。两边写的是厂家和型号，不是名字，说法也跟着换。 */
  relay?: boolean;
  reason?: string;
  note?: string;
  items?: HandoffItem[];
  /** `waiting` 是有人接手、但现在停着等别的事。 */
  state: "offered" | "accepted" | "working" | "waiting" | "needs-you" | "returned" | "declined" | "failed";
  /** 交回的结果，或没成的原因。Markdown 文字。 */
  outcome?: string;
  /** 这一次能做什么。不写就按状态给出合适的几个。 */
  acts?: HandoffAct[];
  progress?: { done: number; total: number };
  at?: Moment;
  endedAt?: Moment;
}

export type HandoffAct = "accept" | "decline" | "recall" | "reassign" | "retry" | "open";

export interface HandoffCandidate {
  participant: Participant;
  availability?: "free" | "busy" | "full" | "off";
  /** 什么时候有空，或者为什么接不了。 */
  detail?: string;
  /** 为什么适合这件事。 */
  suits?: string;
}

export interface HandoffDraft {
  to: string;
  note: string;
  items: string[];
}

export interface HandoffStop {
  id: string;
  who: Participant;
  title?: string;
  state: RunState;
  startedAt?: Moment;
  endedAt?: Moment;
}

export interface PlanItem {
  id: string;
  title: string;
  state: RunState;
  /** 这一项此刻在做什么。 */
  now?: string;
}

export interface ActivityStep {
  id: string;
  title: string;
  detail?: string;
  state: RunState;
  who?: Participant;
  startedAt?: Moment;
  endedAt?: Moment;
  children?: ActivityStep[];
}

export interface ActivityData {
  id: string;
  who?: Participant;
  state: "running" | "waiting" | "needs-you" | "reconnecting" | "stopping" | "done" | "failed" | "stopped";
  /** 此刻在做什么，一行说清。 */
  now: string;
  startedAt?: Moment;
  endedAt?: Moment;
  plan?: PlanItem[];
  steps?: ActivityStep[];
  /** 发出去、智能体还没看的消息数。 */
  queued?: number;
  problem?: string;
}

export interface TurnData {
  id: string;
  from?: Participant;
  state: "done" | "failed" | "stopped";
  startedAt?: Moment;
  endedAt?: Moment;
  /** 实际运行的模型，不是请求的那个。 */
  ran?: string;
  /** 实际的和选的不一样时，选的是什么。写了它，这一行把不同标出来。 */
  wanted?: string;
  changes?: { path: string; added: number; removed: number }[];
  facts?: { label: string; value: ReactNode }[];
  problem?: string;
}

/** 对话里单独一行的事，例如换了模型、程序退出。`problem` 一直在下面，`facts` 点开才看。 */
export interface StepData {
  title: string;
  /** 这一行说的是谁自己做的事。写了它，这一位接着说时不再署名，前后也算同一段过程。 */
  from?: Participant;
  state?: RunState;
  problem?: string;
  facts?: TurnData["facts"];
}

export interface TeamMember {
  id: string;
  who: Participant;
  state: RunState;
  /** 负责哪一部分。 */
  part?: string;
  /** 最近说的话，或正在做的事。 */
  latest?: string;
  /** 被什么卡住。 */
  held?: string;
  since?: Moment;
  progress?: { done: number; total: number };
  unread?: number;
}

export interface ExchangeLine {
  id: string;
  from: Participant;
  to?: Participant;
  kind?: "ask" | "answer" | "finding" | "note";
  text: string;
  at?: Moment;
}

export interface ExchangeData {
  id: string;
  topic: string;
  lines: ExchangeLine[];
  state: "open" | "settled";
  /** 最后怎么定的，一句话。 */
  outcome?: string;
}

export interface Finding {
  id: string;
  weight: "must" | "should" | "note";
  title: string;
  /** Markdown 文字。 */
  detail?: string;
  where?: string;
  state: "open" | "fixing" | "fixed" | "dismissed";
  /** 做的人怎么答复，或为什么不改。 */
  reply?: string;
}

export interface ReviewData {
  id: string;
  from: Participant;
  subject: string;
  /** failed 是查的人没能查完。stopped 是被叫停的，superseded 是要查的东西变了、这一次不再算数，都不是失败。 */
  state: "running" | "passed" | "changes" | "failed" | "stopped" | "superseded";
  summary?: string;
  findings: Finding[];
  /** 查过哪些方面。没有问题时，也能看出查了什么。 */
  covered?: string[];
  at?: Moment;
}

export type FindingAct = "show" | "fix" | "dismiss" | "reopen";

export interface ComparedAnswer {
  id: string;
  from: Participant;
  text: string;
  state?: "streaming" | "done" | "failed";
  problem?: string;
  /** 与别的回答有什么不同，一行说清。 */
  gist?: string;
  duration?: number;
}

export interface CompareData {
  id: string;
  question: string;
  answers: ComparedAnswer[];
  picked?: string;
}

interface EntryBase {
  id: string;
  at?: Moment;
}

/** 会话流里的一条内容。 */
export type ConversationEntry =
  | (EntryBase & { kind: "message"; message: MessageData })
  | (EntryBase & { kind: "reasoning"; reasoning: ReasoningData })
  | (EntryBase & { kind: "work"; work: WorkData })
  | (EntryBase & { kind: "permission"; permission: PermissionData })
  | (EntryBase & { kind: "question"; question: QuestionData })
  | (EntryBase & { kind: "handoff"; handoff: HandoffData })
  | (EntryBase & { kind: "exchange"; exchange: ExchangeData })
  | (EntryBase & { kind: "review"; review: ReviewData })
  | (EntryBase & { kind: "compare"; compare: CompareData })
  | (EntryBase & { kind: "turn"; turn: TurnData })
  | (EntryBase & { kind: "step" } & StepData)
  | (EntryBase & { kind: "custom"; from?: Participant; render: () => ReactNode; /** 里面的文字，例如交付的名字和内容。给了才找得到。 */ text?: string });

/** 找到的文字原本是什么：说的话、思考、做的事和它的结果、附件、交付，或者哪一种卡片。 */
export type HitSource = "said" | "thought" | "act" | "result" | "attachment" | "made" | "permission" | "question" | "handoff" | "exchange" | "review" | "compare" | "turn" | "step";

/** 对话里的一处文字。可以存下来，换个时候、换个窗口再去同一处。 */
export interface ConversationPlace {
  /** 哪一条内容，或哪条消息。 */
  entry: string;
  /** 这一条里的哪一部分，例如 `call/编号/output/0`、`attachment/编号/text`。不写就在整条里找。 */
  part?: string;
  /** 要找的字。不写就停在这一部分的开头。 */
  text?: string;
  /** 同一行里，它前后的几个字。同样的字出现几次时，用来认出是哪一次。 */
  before?: string;
  after?: string;
}

/** 某个对话里命中的一处。点它就打开那个对话，并停在这一处。 */
export interface ConversationHit {
  id: string;
  conversation: string;
  /** 命中的是哪一条，交给 `ConversationFlow` 的 `toEntry`。 */
  entry: string;
  /** 命中处的几个字。没有 `place` 时可以是整条的文字，列表自己取前后几个字。 */
  text: string;
  who?: string;
  at?: Moment;
  source?: HitSource;
  /** 在哪个文件、哪条命令或哪份附件里。 */
  about?: string;
  /** 命中的确切位置，交给 `ConversationFlow` 的 `toPlace`。 */
  place?: ConversationPlace;
}

/** 人在会话流里能做的全部操作。给了回调才显示对应的按钮。 */
export interface ConversationHandlers {
  /** 引用选中的文字或整条消息。 */
  onQuote?: (quote: Quote) => void;
  /** 改自己说过的话。 */
  onEdit?: (message: string, text: string) => Handled;
  /** 重发，或者让智能体重新回答。 */
  onRetry?: (message: string) => Handled;
  /** 从这条消息分出新对话。 */
  onBranch?: (message: string) => Handled;
  /** 取消还在排队的消息。 */
  onCancel?: (message: string) => Handled;
  /** 切换到这条消息的另一个版本。 */
  onVersion?: (message: string, version: number) => void;
  /** 打开附件。 */
  onOpenAttachment?: (attachment: Attachment, message: string) => void;
  /** 点了正文里的网址或文件路径。不写时网址在新标签页打开，路径只是文字。 */
  onLink?: (href: string) => void;
  /** 停下正在运行的工具。 */
  onStopCall?: (call: string) => Handled;
  /** 再运行一次。 */
  onRetryCall?: (call: string) => Handled;
  /** 打开工具读写的文件。 */
  onOpenTarget?: (target: string, call: string) => void;
  /** 回答许可询问。 */
  onPermission?: (permission: string, answer: PermissionAnswer) => Handled;
  /** 回答问题。 */
  onAnswer?: (question: string, answer: QuestionAnswer) => Handled;
  /** 对交接做一个操作。 */
  onHandoff?: (handoff: string, act: HandoffAct) => Handled;
  /** 处理审阅里的一个问题。 */
  onFinding?: (review: string, finding: string, act: FindingAct, note?: string) => Handled;
  /** 选定几份回答中的一份。 */
  onPickAnswer?: (compare: string, answer: string) => Handled;
  /** 点了某一位的头像或名字。 */
  onOpenParticipant?: (participant: Participant) => void;
  /** 审阅一个文件的改动。从做事的过程里点的，还会说是哪一次调用。 */
  onOpenChange?: (path: string, call?: string) => void;
}

export interface ConversationSummary {
  id: string;
  title: string;
  /** 最近说的话。 */
  preview?: string;
  at?: Moment;
  state?: RunState;
  unread?: number;
  /** 里面有写好还没发的话。 */
  draft?: boolean;
  pinned?: boolean;
  archived?: boolean;
  project?: string;
  participants?: Participant[];
}
