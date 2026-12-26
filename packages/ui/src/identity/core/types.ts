/*
  身份、接入与配置要用到的数据。全是平常的数据：不认识任何厂家、协议、钥匙串或宿主。
  组件画出此刻的处境，把人做的事作为事件交出去。登录、存密钥、授权、撤销都由宿主去做，做完再给新的数据。
*/
import type { IconSource } from "../../foundation/Icon.tsx";
import type { Tone } from "../../foundation/utils.ts";

export type { IconSource, Tone };
export type Moment = Date | number | string;

/* ---------------------------------------------------------------- 人做的事
   一件事一个回调，先说是哪一个，再说改成什么。返回 Promise 时，那个控件在完成前显示进行中；
   被拒绝时，把错误的 message 写在原处。没给的回调，对应的操作就不画出来。 */

/** 一条连接此刻的处境。账号、连接器、凭据共用。 */
export type LinkState =
  | "unchecked"
  | "signed-out"
  | "signing-in"
  | "ready"
  /** 正在自动续期，不需要人 */
  | "renewing"
  /** 还能用，但快到期了 */
  | "expiring"
  | "expired"
  /** 在厂家那边被收回，或密钥被停用 */
  | "revoked"
  /** 连着，但缺一部分权限 */
  | "partial"
  /** 额度用完，到点自己恢复 */
  | "limited"
  | "unreachable"
  | "failed"
  /** 人自己停用的 */
  | "off";

export interface Problem {
  /** 发生了什么，一句话。 */
  title: string;
  /** 接下来能做什么。 */
  description?: string;
  /** 错误原文，默认收起。宿主应先去掉密钥。 */
  raw?: string;
}

/** 这一项由别人定，例如组织。写了就锁住，并说明是谁定的。 */
export interface Managed {
  by: string;
  note?: string;
}

/* ---------------------------------------------------------------- 表单字段 */

export interface Pair {
  name: string;
  /** 已经存好的隐藏值不会交回来，写成 undefined。 */
  value: string | undefined;
  secret?: boolean;
}

export type FieldValues = Readonly<Record<string, unknown>>;
export type FieldKind = "text" | "url" | "secret" | "number" | "choice" | "switch" | "area" | "lines" | "pairs";

/** 宿主要人填的一格。登录方法、连接器、新建组织都用它描述，不必为每家写一个页面。 */
export interface FieldSpec {
  id: string;
  label: string;
  /** 默认 text。内置以外的名字由 renderers 画。 */
  kind?: FieldKind | (string & {});
  description?: string;
  hint?: string;
  placeholder?: string;
  required?: boolean;
  initial?: unknown;
  options?: readonly { value: string; label: string; description?: string; disabled?: boolean | string }[];
  min?: number;
  max?: number;
  unit?: string;
  /** 正则表达式的文字，整段匹配。 */
  pattern?: string;
  patternHint?: string;
  /** 另一格是这个值时才出现。没出现的不检查，也不交出去。 */
  when?: { field: string; is: unknown };
  /** 收进“更多设置”。 */
  advanced?: boolean;
  managed?: Managed;
  /** 已经存好的密钥的提示，例如“····9f2c”。不给出原文，留空就是保留它。 */
  saved?: string;
  /** 存在哪里，写在密钥下面。 */
  store?: string;
  /** 宿主自己的检查，返回说明就是不合格。 */
  check?: (value: unknown, all: FieldValues) => string | undefined;
}

/* ---------------------------------------------------------------- 厂家与登录方法 */

export type SignInKind = "browser" | "device" | "secret" | "form" | "command" | "import";

export interface SignInMethod {
  id: string;
  /**
   * 走哪种流程。browser 去浏览器，device 用设备码，secret 贴密钥，form 填几格，
   * command 在终端里运行一条命令，import 沿用这台设备上已有的登录。其他名字由 renderers 画。
   */
  kind: SignInKind | (string & {});
  title: string;
  description?: string;
  icon?: IconSource;
  /** 怎么计费之类的一小句，例如“用订阅额度”。由宿主给出，这里不推断。 */
  note?: string;
  /** 不能用的原因。 */
  unavailable?: string;
  fields?: readonly FieldSpec[];
  /** import：找到了哪些。 */
  found?: readonly SignInChoice[];
  /** command：要运行的命令。 */
  command?: string;
  /** 换掉开始按钮上的字。 */
  start?: string;
}

export interface Provider {
  id: string;
  name: string;
  icon?: IconSource;
  /** 记号的颜色，是基础层 --du-hue-1 到 --du-hue-8 的编号。不写就按名字挑。 */
  hue?: number;
  description?: string;
  /** 挑选时归到哪一组。 */
  group?: string;
  /** 搜得到但不显示的别名。 */
  aliases?: readonly string[];
  methods: readonly SignInMethod[];
  unavailable?: string;
}

export interface SignInChoice {
  id: string;
  title: string;
  description?: string;
  icon?: IconSource;
  unavailable?: string;
}

/** 一次正在进行的登录。由宿主推进，组件只画出它走到哪。 */
export interface SignInAttempt {
  id: string;
  provider: string;
  method: string;
  phase: "starting" | "waiting" | "checking" | "choosing" | "done" | "failed" | "expired" | "cancelled";
  /** 要打开的网页。 */
  url?: string;
  /** 已经带上代码的网页，二维码用它。 */
  fullUrl?: string;
  /** 设备码。 */
  code?: string;
  expiresAt?: Moment;
  /** 网页最后给出一段代码，要人贴回来。 */
  paste?: boolean;
  /** 登录后要选一个组织或工作区。 */
  choices?: readonly SignInChoice[];
  /** 正在做什么，代替默认的话。 */
  message?: string;
  error?: Problem;
  /** 连上的是谁。 */
  account?: { id?: string; name: string; handle?: string; plan?: string };
}

/** 开始登录要交出去的：哪一家、哪种方法、填了什么；给已有的账号重新登录时带上它的编号。 */
export interface SignInStart {
  provider: string;
  method: string;
  values?: FieldValues;
  account?: string;
}

export interface SignInHandlers {
  onStart: (start: SignInStart) => unknown;
  /** 请宿主打开网页。组件自己不打开，桌面应用可以交给系统浏览器。 */
  onOpenLink: (url: string) => unknown;
  onCode: (attempt: string, code: string) => unknown;
  onChoose: (attempt: string, choice: string) => unknown;
  onRenew: (attempt: string) => unknown;
  onCancel: (attempt: string) => unknown;
  onFinish: (attempt: string) => unknown;
}

/* ---------------------------------------------------------------- 账号 */

export interface Account {
  id: string;
  provider: string;
  name: string;
  /** 邮箱之类能认出人的字。开了遮挡就只露头尾。 */
  handle?: string;
  /** 怎么登录的，例如“订阅”“自带密钥”。 */
  method?: string;
  plan?: string;
  state: LinkState;
  /** 不写算启用。 */
  enabled?: boolean;
  /** 归谁所有，例如组织的名字。 */
  owner?: string;
  managed?: Managed;
  expiresAt?: Moment;
  /** 额度恢复的时刻，limited 时用。 */
  freeAt?: Moment;
  checkedAt?: Moment;
  error?: Problem;
  /** 正在用它的工作有几件。 */
  using?: number;
  /** 因为它不能用而停下的工作有几件。 */
  waiting?: number;
  facts?: readonly { term: string; value: string }[];
  /** 允许哪些操作。不写就是都可以；有 managed 时不写就只能登录和检查。 */
  can?: readonly AccountAct[];
}

export type AccountAct = "sign-in" | "sign-out" | "check" | "enable" | "rename" | "move" | "remove";

export interface AccountHandlers {
  onAdd?: (provider?: string) => unknown;
  onSignIn?: (account: string) => unknown;
  onSignOut?: (account: string) => unknown;
  onCheck?: (account: string) => unknown;
  onEnable?: (account: string, on: boolean) => unknown;
  onRename?: (account: string, name: string) => unknown;
  /** to 是在同一厂家里的新位置，从 0 数。 */
  onMove?: (account: string, to: number) => unknown;
  onRemove?: (account: string) => unknown;
}

/** 可以分别指定账号的地方：个人、组织、某个项目。 */
export interface Place {
  id: string;
  name: string;
  description?: string;
  icon?: IconSource;
  unavailable?: string;
}

/** inherit 沿用上级，auto 哪个有余量用哪个，only 只用这一个，none 在这里不用这家。 */
export interface AccountRule {
  place: string;
  provider: string;
  use: "inherit" | "auto" | "only" | "none";
  account?: string;
  managed?: Managed;
}

/* ---------------------------------------------------------------- 凭据 */

export interface Credential {
  id: string;
  name: string;
  provider?: string;
  /** 只给结尾几位，例如 9f2c。不要把原文交给界面。 */
  tail?: string;
  /** 种类，例如“API 密钥”。 */
  kind?: string;
  /** 存在哪里，例如“系统钥匙串”。 */
  store?: string;
  state: Extract<LinkState, "ready" | "unchecked" | "expiring" | "expired" | "revoked" | "failed" | "off">;
  createdAt?: Moment;
  usedAt?: Moment;
  expiresAt?: Moment;
  usedBy?: readonly string[];
  error?: Problem;
  managed?: Managed;
  can?: readonly CredentialAct[];
}

export type CredentialAct = "replace" | "check" | "rename" | "remove";

export interface CredentialHandlers {
  onAdd?: (values: FieldValues) => unknown;
  onReplace?: (credential: string, secret: string) => unknown;
  onCheck?: (credential: string) => unknown;
  onRename?: (credential: string, name: string) => unknown;
  onRemove?: (credential: string) => unknown;
}

/* ---------------------------------------------------------------- 身份与组织 */

export interface Identity {
  id: string;
  name: string;
  /** personal 是自己，organization 是和别人一起的。 */
  kind: "personal" | "organization";
  handle?: string;
  picture?: string;
  icon?: IconSource;
  role?: string;
  plan?: string;
  members?: number;
  /** 不能切过去的原因，例如需要重新验证。 */
  blocked?: string;
  /** 打开时默认用它。 */
  preferred?: boolean;
  unread?: number;
  managed?: Managed;
  /** 自己是唯一的所有者，不能直接离开。 */
  soleOwner?: boolean;
  can?: readonly IdentityAct[];
}

export interface Invitation {
  id: string;
  organization: string;
  icon?: IconSource;
  from?: string;
  role?: string;
  expiresAt?: Moment;
  members?: number;
}

export type IdentityAct = "switch" | "prefer" | "manage" | "verify" | "leave" | "sign-out";

export interface IdentityHandlers {
  onSwitch?: (identity: string) => unknown;
  /** 打开时默认用它。 */
  onPrefer?: (identity: string) => unknown;
  onManage?: (identity: string) => unknown;
  onVerify?: (identity: string) => unknown;
  onLeave?: (identity: string) => unknown;
  onSignOut?: (identity: string) => unknown;
  onAdd?: () => unknown;
  onCreate?: (values: FieldValues) => unknown;
  /** 用邀请码加入。 */
  onJoin?: (code: string) => unknown;
  onAccept?: (invitation: string) => unknown;
  onDecline?: (invitation: string) => unknown;
}

export interface Role {
  id: string;
  title: string;
  description?: string;
  /** 所有者。至少要留一个。 */
  owner?: boolean;
}

export interface Member {
  id: string;
  name: string;
  handle?: string;
  picture?: string;
  role: string;
  state?: "active" | "invited" | "suspended";
  self?: boolean;
  seenAt?: Moment;
  invitedAt?: Moment;
  managed?: Managed;
}

export interface MemberHandlers {
  onInvite?: (handles: readonly string[], role: string) => unknown;
  onRoleChange?: (member: string, role: string) => unknown;
  onResend?: (member: string) => unknown;
  onSuspend?: (member: string, on: boolean) => unknown;
  onRemove?: (member: string) => unknown;
}

export interface Profile {
  id: string;
  name: string;
  handle?: string;
  picture?: string;
  joinedAt?: Moment;
  managed?: Managed;
}

export interface ProfileHandlers {
  onRename?: (name: string) => unknown;
  /** 给 null 就是去掉。 */
  onPictureChange?: (file: File | null) => unknown;
}

/** 登录自己这个身份的一种办法。 */
export interface LinkedMethod {
  id: string;
  title: string;
  description?: string;
  icon?: IconSource;
  handle?: string;
  addedAt?: Moment;
  usedAt?: Moment;
  managed?: Managed;
}

export interface LinkedMethodHandlers {
  onAdd?: (option: string) => unknown;
  onRemove?: (method: string) => unknown;
}

/* ---------------------------------------------------------------- 授权范围与连接器 */

export type ScopeRisk = "read" | "write" | "admin";

export interface AccessScope {
  id: string;
  title: string;
  description?: string;
  risk?: ScopeRisk;
  group?: string;
  /** 少了它就连不上。 */
  required?: boolean;
  /** 要先有这些，选它时一并选上。 */
  requires?: readonly string[];
  unavailable?: string;
}

export interface ScopePreset {
  id: string;
  title: string;
  scopes: readonly string[];
}

export type ToolRule = "allow" | "ask" | "deny";

export interface ConnectorTool {
  id: string;
  name: string;
  description?: string;
  /** 只看不改，还是会改东西。 */
  effect?: "read" | "write";
  /** 需要这些授权范围。没给就用不了。 */
  scopes?: readonly string[];
  managed?: Managed;
}

export interface CheckStep {
  id: string;
  title: string;
  state: "waiting" | "running" | "passed" | "warned" | "failed" | "skipped";
  description?: string;
  /** 用了多少毫秒。 */
  took?: number;
  /** 能让人直接去修的地方。 */
  fix?: { id: string; label: string };
}

export interface Connector {
  id: string;
  name: string;
  icon?: IconSource;
  hue?: number;
  by?: string;
  description?: string;
  state: LinkState;
  error?: Problem;
  account?: { name: string; handle?: string };
  expiresAt?: Moment;
  checkedAt?: Moment;
  fields?: readonly FieldSpec[];
  methods?: readonly SignInMethod[];
  scopes?: readonly AccessScope[];
  presets?: readonly ScopePreset[];
  tools?: readonly ConnectorTool[];
  /** 可以在哪些地方使用。 */
  places?: readonly Place[];
  managed?: Managed;
}

/** 可以改的部分。places 为 null 是到处都能用。 */
export interface ConnectorDraft {
  values: FieldValues;
  scopes: readonly string[];
  tools: Readonly<Record<string, ToolRule>>;
  places: readonly string[] | null;
}

export interface ConnectorHandlers {
  onSave: (draft: ConnectorDraft, changed: readonly (keyof ConnectorDraft)[]) => unknown;
  onCheck?: (draft: ConnectorDraft) => unknown;
  /** 检查里给出的一步补救。 */
  onFix?: (step: string, fix: string) => unknown;
  onSignIn?: (scopes: readonly string[]) => unknown;
  onSignOut?: () => unknown;
  onRemove?: () => unknown;
}

/* ---------------------------------------------------------------- 设备与配对 */

export type DeviceKind = "desktop" | "laptop" | "phone" | "tablet" | "server" | "browser" | "other";

export interface Device {
  id: string;
  name: string;
  kind: DeviceKind;
  /** 系统与应用，例如“Windows 11 · 桌面版”。 */
  system?: string;
  /** 大致地点。由宿主决定给到多细。 */
  place?: string;
  /** 就是眼前这台。 */
  current?: boolean;
  state: "online" | "away" | "offline" | "pending" | "blocked";
  /** 下次登录不再另外确认。 */
  trusted?: boolean;
  seenAt?: Moment;
  addedAt?: Moment;
  /** 正在上面进行的工作。 */
  running?: number;
  /** 能在这台上做什么，已经写成人话。 */
  abilities?: readonly string[];
  managed?: Managed;
  can?: readonly DeviceAct[];
}

export type DeviceAct = "rename" | "trust" | "sign-out" | "unblock";

export interface DeviceHandlers {
  onAdd?: () => unknown;
  onRename?: (device: string, name: string) => unknown;
  onTrust?: (device: string, on: boolean) => unknown;
  onSignOut?: (device: string) => unknown;
  onSignOutOthers?: (devices: readonly string[]) => unknown;
  onApprove?: (device: string) => unknown;
  onDeny?: (device: string) => unknown;
  onUnblock?: (device: string) => unknown;
}

/** 一次配对。两边都看得到同一组数字，人确认一致之后才给权限。 */
export interface PairAttempt {
  id: string;
  /** offer 这台给出代码，join 这台输入对方的代码。 */
  side: "offer" | "join";
  phase: "starting" | "waiting" | "matching" | "granting" | "finishing" | "done" | "failed" | "expired";
  code?: string;
  url?: string;
  expiresAt?: Moment;
  /** 两边都显示的数字。 */
  match?: string;
  device?: { name: string; kind: DeviceKind; system?: string; place?: string };
  error?: Problem;
}

export interface PairHandlers {
  onStart: (side: PairAttempt["side"]) => unknown;
  onJoin: (code: string) => unknown;
  /** 接附近找到的那台，不用输代码。 */
  onJoinNearby?: (device: string) => unknown;
  /** 两边的数字一样不一样。 */
  onMatch: (attempt: string, same: boolean) => unknown;
  onGrant: (attempt: string, name: string, abilities: readonly string[]) => unknown;
  onRenew: (attempt: string) => unknown;
  onCancel: (attempt: string) => unknown;
  onFinish: (attempt: string) => unknown;
}

/* ---------------------------------------------------------------- 重连与记录 */

/** 一条要人处理的连接，不论它是账号、连接器还是设备。 */
export interface BrokenLink {
  id: string;
  name: string;
  /** 种类，例如“账号”“连接器”。 */
  kind?: string;
  icon?: IconSource;
  hue?: number;
  state: LinkState;
  since?: Moment;
  expiresAt?: Moment;
  freeAt?: Moment;
  error?: Problem;
  /** 停下来等它的工作。 */
  waiting?: number;
  /** 可以先改用谁。 */
  instead?: readonly { id: string; name: string; description?: string }[];
}

export interface ReconnectHandlers {
  onReconnect?: (link: string) => unknown;
  onCheck?: (link: string) => unknown;
  /** 先改用别的那一个。 */
  onSwitch?: (link: string, to: string) => unknown;
  /** 先放着。 */
  onLater?: (link: string) => unknown;
}

export interface AccessRecord {
  id: string;
  at: Moment;
  title: string;
  description?: string;
  /** 归到哪一类，筛选用。 */
  kind?: string;
  tone?: Tone;
  icon?: IconSource;
  /** 谁做的，在哪台设备上。 */
  by?: string;
  device?: string;
  place?: string;
  /** 不像平时的样子，请人看一眼。 */
  unusual?: boolean;
}
