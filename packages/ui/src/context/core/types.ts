/** 回调可以直接返回，也可以返回 Promise。返回 Promise 时组件显示进行中；拒绝时说明原因并留住已经写下的内容。 */
export type Awaitable<T = void> = T | Promise<T>;

/** ISO 字符串、毫秒数或 Date。 */
export type TimeInput = string | number | Date;

/** foundation 的八个分类色，只用来区分，不表达好坏。 */
export type Hue = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;

/** 列表从宿主取数据时的状态。已有内容时 loading 不会清空画面。 */
export type LoadStatus = "ready" | "loading" | "error";

export interface Actor {
  id: string;
  name: string;
  /** 人是圆形头像，智能体是圆角方形。默认 person。 */
  kind?: "person" | "agent";
  /** 职责或所用模型，例如「校对」。 */
  role?: string;
  avatarUrl?: string;
  hue?: Hue;
}

/** 一条内容管到哪里。everywhere 是所有项目；path 是项目内的某些文件。 */
export type ScopeKind = "everywhere" | "project" | "role" | "task" | "conversation" | "path";

export interface Scope {
  kind: ScopeKind;
  id?: string;
  /** 具体的名字，例如项目名、角色名或路径。 */
  label?: string;
}

export type OriginKind =
  | "conversation" | "person" | "agent" | "task" | "file" | "web" | "setting" | "decision" | "memory" | "import" | "review";

/** 一条内容从哪里来。给了 id 或 href 就能追过去。 */
export interface Origin {
  id: string;
  kind: OriginKind;
  title: string;
  /** 原话。会按引文显示。 */
  quote?: string;
  /** 位置，例如「第 12 条消息」「第 3 页」。 */
  locator?: string;
  /** 这一步做了什么，例如「由此提炼」「确认」。 */
  note?: string;
  at?: TimeInput;
  by?: Actor;
  href?: string;
  /** 原始内容已经不在，只剩记录。 */
  missing?: boolean;
}

export type RevisionAction = "created" | "corrected" | "confirmed" | "merged" | "withdrawn" | "restored" | "moved";

/** 一次修订。新的在前。 */
export interface Revision {
  id: string;
  /** 这一版的全文；撤回时可以留空。 */
  text: string;
  action: RevisionAction;
  at: TimeInput;
  by?: Actor;
  reason?: string;
  origin?: Origin;
  /** 用过这一版的工作数。 */
  used?: number;
}

/** 每个公开组件的根元素都接收这些。 */
export interface RootProps {
  className?: string;
  id?: string;
}
