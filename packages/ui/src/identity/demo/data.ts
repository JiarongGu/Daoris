// 示例里的人、厂家、密钥和设备全是编的，地址都用 example 域名。
import type {
  AccessRecord, AccessScope, Account, AccountRule, CheckStep, Connector, ConnectorDraft, Credential, Device, FieldSpec, Identity, Invitation, LinkedMethod, Member, Place, Profile, Provider, Role,
} from "../index.ts";

export const MINUTE = 60_000, HOUR = 60 * MINUTE, DAY = 24 * HOUR;

export const providers: readonly Provider[] = [
  {
    id: "songyan", name: "松烟", hue: 6, description: "长文与改稿", group: "订阅与密钥", aliases: ["songyan"],
    methods: [
      { id: "browser", kind: "browser", title: "用浏览器登录", description: "已有订阅的话选这个。", note: "用订阅额度" },
      { id: "device", kind: "device", title: "用设备码", description: "在手机或另一台电脑上确认。", note: "用订阅额度" },
      { id: "secret", kind: "secret", title: "自带密钥", description: "从松烟的控制台复制一个。", note: "按用量计费", fields: [
        { id: "secret", label: "密钥", kind: "secret", required: true, store: "系统钥匙串", hint: "示例里以 sy- 开头的都能通过，其他的会被拒绝。" },
        { id: "budget", label: "每月最多花", kind: "number", unit: "元", min: 0, advanced: true },
      ] },
      { id: "import", kind: "import", title: "沿用已有的登录", description: "这台电脑上别的应用已经登录过。", found: [
        { id: "terminal", title: "终端里的松烟", description: "lin@example.com · 昨天用过", icon: "terminal" },
        { id: "old", title: "旧的编辑器", unavailable: "它的登录已经过期" },
      ] },
    ],
  },
  {
    id: "kestrel", name: "Kestrel", hue: 2, description: "代码与终端", group: "订阅与密钥",
    methods: [
      { id: "browser", kind: "browser", title: "用浏览器登录", description: "网页最后会给一段代码，贴回来就好。" },
      { id: "command", kind: "command", title: "在终端里登录", description: "没有浏览器的机器用这个。", command: "kestrel login --link 7F3A-Q2" },
      { id: "sso", kind: "form", title: "公司统一登录", description: "用公司的域名找到入口。", fields: [
        { id: "domain", label: "公司域名", required: true, placeholder: "studio.example.com", pattern: "[\\w-]+(\\.[\\w-]+)+", patternHint: "写成 studio.example.com 这样" },
        { id: "region", label: "数据放在", kind: "choice", initial: "near", options: [{ value: "near", label: "离我最近" }, { value: "eu", label: "欧洲" }] },
      ] },
      { id: "passkey", kind: "browser", title: "通行密钥", unavailable: "这台设备没有安全芯片" },
    ],
  },
  {
    id: "gateway", name: "自建网关", icon: "cloud", description: "接到自己的服务上", group: "自己的服务",
    methods: [{ id: "form", kind: "form", title: "填地址和密钥", fields: [
      { id: "url", label: "地址", kind: "url", required: true, placeholder: "https://gateway.example.com" },
      { id: "secret", label: "密钥", kind: "secret", store: "系统钥匙串" },
      { id: "headers", label: "请求头", kind: "pairs", description: "可以一次粘贴多行。", advanced: true },
      { id: "timeout", label: "最多等", kind: "number", unit: "秒", initial: 60, min: 1, max: 600, advanced: true },
    ] }],
  },
  { id: "local", name: "本机模型", icon: "monitor", description: "不用账号，也不用联网", group: "自己的服务", methods: [{ id: "find", kind: "find", title: "在这台电脑上找", description: "看看有没有已经装好的模型。" }] },
  { id: "heron", name: "Heron", hue: 5, group: "订阅与密钥", unavailable: "北窗工作室没有开放这一家", methods: [] },
];

export const recognize = (secret: string) => (secret.startsWith("sy-") ? { label: "是松烟的密钥" } : secret.startsWith("ks-") ? { label: "这是 Kestrel 的密钥，不是松烟的", wrong: true } : undefined);

const studio = { by: "北窗工作室", note: "由工作室统一付费。要调整请找苏禾。" };

export const accounts = (now: number): Account[] => [
  { id: "private", provider: "songyan", name: "私人订阅", handle: "lin@example.com", method: "订阅", plan: "专业版", state: "ready", using: 2, checkedAt: now - 4 * MINUTE, facts: [{ term: "续费", value: "每月 8 日" }] },
  { id: "studio", provider: "songyan", name: "工作室", handle: "lin@studio.example.com", method: "订阅", plan: "团队版", owner: "北窗工作室", managed: studio, state: "limited", freeAt: now + 2 * HOUR + 10 * MINUTE, checkedAt: now - 9 * MINUTE },
  { id: "spare", provider: "songyan", name: "备用密钥", method: "自带密钥", state: "ready", enabled: false },
  { id: "kestrel", provider: "kestrel", name: "Kestrel 团队", handle: "build@studio.example.com", method: "订阅", state: "expired", waiting: 3, checkedAt: now - 20 * MINUTE, error: { title: "登录过期了。", description: "重新登录之后，停下的工作会接着做。", raw: "401 session_expired\nrequest: req_示例_0193" } },
  { id: "room", provider: "gateway", name: "机房", method: "地址和密钥", state: "ready", using: 1, checkedAt: now - MINUTE },
];

export const places: readonly Place[] = [
  { id: "me", name: "个人", description: "没有另外指定的地方都按这里", icon: "person" },
  { id: "studio", name: "北窗工作室", description: "工作室里的所有项目", icon: "people" },
  { id: "handbook", name: "展览手册", description: "只管这一个项目", icon: "folder" },
];

export const rules: readonly AccountRule[] = [
  { place: "me", provider: "songyan", use: "auto" },
  { place: "studio", provider: "songyan", use: "only", account: "studio", managed: studio },
  { place: "studio", provider: "kestrel", use: "only", account: "kestrel" },
  { place: "handbook", provider: "gateway", use: "none" },
];

export const credentials = (now: number): Credential[] => [
  { id: "c1", name: "备用密钥", provider: "songyan", tail: "9f2c", kind: "API 密钥", store: "系统钥匙串", state: "ready", usedAt: now - 3 * DAY, usedBy: ["备用密钥"] },
  { id: "c2", name: "机房网关", provider: "gateway", tail: "41be", kind: "访问令牌", store: "系统钥匙串", state: "expiring", usedAt: now - MINUTE, expiresAt: now + 5 * DAY, usedBy: ["机房", "夜间构建"] },
  { id: "c3", name: "工作室密钥", provider: "songyan", tail: "c07a", kind: "API 密钥", state: "ready", usedAt: now - HOUR, managed: studio },
];
export const credentialFields: readonly FieldSpec[] = [
  { id: "name", label: "名字", required: true, placeholder: "例如 夜间构建" },
  { id: "provider", label: "给谁用", kind: "choice", initial: "songyan", options: [{ value: "songyan", label: "松烟" }, { value: "gateway", label: "自建网关" }] },
  { id: "secret", label: "密钥", kind: "secret", required: true },
];

export const identities: readonly Identity[] = [
  { id: "me", name: "林未", kind: "personal", handle: "lin@example.com", plan: "专业版", preferred: true },
  { id: "studio", name: "北窗工作室", kind: "organization", role: "所有者", plan: "团队版", members: 5, unread: 2, soleOwner: true },
  { id: "press", name: "临江出版", kind: "organization", role: "成员", members: 48, blocked: "这家要求每 7 天验证一次", managed: { by: "临江出版" } },
];
export const invitations = (now: number): Invitation[] => [
  { id: "i1", organization: "潮汐影像馆", from: "阿树", role: "成员", members: 12, expiresAt: now + 3 * DAY },
];
export const organizationFields: readonly FieldSpec[] = [
  { id: "name", label: "名字", required: true, placeholder: "例如 南坡读书会" },
  { id: "share", label: "把现在的项目也搬过去", kind: "switch", description: "可以以后再搬。" },
];
export const roles: readonly Role[] = [
  { id: "owner", title: "所有者", description: "管理账单、成员和一切设置", owner: true },
  { id: "admin", title: "管理员", description: "管理成员与连接，不能动账单" },
  { id: "member", title: "成员", description: "使用已经接好的账号与连接器" },
  { id: "viewer", title: "只看", description: "能看项目，不能发起工作" },
];
export const members = (now: number): Member[] => [
  { id: "m1", name: "林未", handle: "lin@studio.example.com", role: "owner", self: true, seenAt: now },
  { id: "m2", name: "苏禾", handle: "suhe@studio.example.com", role: "admin", seenAt: now - 2 * HOUR },
  { id: "m3", name: "Ines Moreau", handle: "ines@studio.example.com", role: "member", seenAt: now - 2 * DAY },
  { id: "m4", name: "陈默", handle: "chen@studio.example.com", role: "member", state: "suspended", seenAt: now - 40 * DAY },
  { id: "m5", name: "yu@studio.example.com", handle: "yu@studio.example.com", role: "viewer", state: "invited", invitedAt: now - DAY },
];
export const profile = (now: number): Profile => ({ id: "me", name: "林未", handle: "lin@example.com", joinedAt: now - 420 * DAY });
export const linked = (now: number): LinkedMethod[] => [
  { id: "mail", title: "邮箱", icon: "mail", handle: "lin@example.com", usedAt: now - 6 * DAY },
  { id: "key", title: "通行密钥", icon: "key", description: "书房的电脑", usedAt: now - HOUR },
];

const libraryScopes: readonly AccessScope[] = [
  { id: "read", title: "查看文档与文件夹", group: "文档", required: true },
  { id: "search", title: "搜索全部内容", description: "包括别人分享给你的。", group: "文档" },
  { id: "edit", title: "修改文档", description: "每次改动都留有版本。", group: "文档", risk: "write", requires: ["read"] },
  { id: "comment", title: "以你的名义留言", group: "文档", risk: "write" },
  { id: "people", title: "查看成员名单", group: "团队" },
  { id: "share", title: "更改谁能看到", description: "可以把文档公开。", group: "团队", risk: "admin", requires: ["people", "edit"] },
];
export const library = (now: number): Connector => ({
  id: "library", name: "北窗资料库", icon: "book", hue: 4, by: "北窗工作室", description: "文档、文件夹和留言", state: "partial", account: { name: "林未", handle: "lin@studio.example.com" }, checkedAt: now - HOUR,
  error: { title: "少一项授权。", description: "没有“搜索全部内容”，只能按文件夹翻。" },
  methods: [{ id: "browser", kind: "browser", title: "用浏览器登录" }],
  fields: [
    { id: "url", label: "地址", kind: "url", required: true },
    { id: "secret", label: "访问令牌", kind: "secret", saved: "····81be", store: "系统钥匙串" },
    { id: "folders", label: "只看这些文件夹", kind: "lines", description: "一行一个，不写就是全部。" },
    { id: "cache", label: "在本机留一份", kind: "switch", description: "断网时还能查。", advanced: true },
  ],
  scopes: libraryScopes,
  presets: [{ id: "look", title: "只看", scopes: ["search"] }, { id: "work", title: "看和改", scopes: ["search", "edit", "comment"] }],
  tools: [
    { id: "find", name: "查找文档", effect: "read", scopes: ["search"] }, { id: "open", name: "打开文档", effect: "read", scopes: ["read"] },
    { id: "write", name: "改写段落", description: "直接写进文档", effect: "write", scopes: ["edit"] }, { id: "note", name: "留言", effect: "write", scopes: ["comment"] },
    { id: "publish", name: "公开文档", effect: "write", scopes: ["share"], managed: { by: "北窗工作室" } },
  ],
  places,
});
export const libraryDraft: ConnectorDraft = { values: { url: "https://library.example.com", folders: ["展览", "合同/2026"], cache: true }, scopes: ["read", "edit"], tools: { note: "allow", publish: "deny" }, places: ["studio", "handbook"] };

export const tickets: Connector = {
  id: "tickets", name: "票务台", icon: "calendar", hue: 8, by: "潮汐影像馆", description: "场次、余票与预约", state: "signed-out",
  fields: [
    { id: "how", label: "怎么连", kind: "choice", initial: "remote", options: [{ value: "remote", label: "网络地址" }, { value: "local", label: "这台电脑上的程序" }] },
    { id: "url", label: "地址", kind: "url", required: true, initial: "https://tickets.example.com", when: { field: "how", is: "remote" } },
    { id: "command", label: "启动命令", required: true, placeholder: "tickets-server --stdio", when: { field: "how", is: "local" } },
    { id: "env", label: "环境变量", kind: "pairs", advanced: true },
  ],
  methods: [{ id: "browser", kind: "browser", title: "用浏览器登录" }, { id: "device", kind: "device", title: "用设备码" }],
  scopes: [
    { id: "shows", title: "查看场次与余票", required: true }, { id: "guests", title: "查看预约的人", description: "包括姓名和电话。" }, { id: "book", title: "代为预约和取消", risk: "write", requires: ["guests"] },
  ],
  tools: [{ id: "list", name: "列出场次", effect: "read", scopes: ["shows"] }, { id: "book", name: "预约", effect: "write", scopes: ["book"] }],
  places,
};
export const checkSteps: readonly CheckStep[] = [
  { id: "reach", title: "找到服务", state: "waiting" }, { id: "login", title: "登录有效", state: "waiting" }, { id: "scopes", title: "授权够用", state: "waiting" }, { id: "tools", title: "列出工具", state: "waiting" },
];

export const abilities: readonly AccessScope[] = [
  { id: "watch", title: "查看对话和进度", required: true },
  { id: "reply", title: "回复和批准", risk: "write" },
  { id: "start", title: "在这台电脑上开始新工作", description: "会用到这里的文件和账号。", risk: "write", requires: ["reply"] },
  { id: "manage", title: "管理账号与设备", risk: "admin" },
];
export const devices = (now: number): Device[] => [
  { id: "study", name: "书房的电脑", kind: "desktop", system: "桌面版", current: true, state: "online", seenAt: now, running: 2 },
  { id: "phone", name: "手机", kind: "phone", system: "手机版", place: "苏州", state: "online", trusted: true, seenAt: now, abilities: ["查看", "回复"] },
  { id: "studio", name: "工作室服务器", kind: "server", system: "命令行版", state: "away", seenAt: now - 25 * MINUTE, running: 1, managed: { by: "北窗工作室" } },
  { id: "tablet", name: "旧平板", kind: "tablet", system: "网页版", state: "offline", seenAt: now - 64 * DAY },
  { id: "cafe", name: "咖啡馆的浏览器", kind: "browser", system: "网页版", place: "杭州", state: "pending", seenAt: now - 2 * MINUTE },
];

export const records = (now: number): AccessRecord[] => [
  { id: "r1", at: now - 2 * MINUTE, title: "一台新设备想登录", description: "网页版，还没有放行。", kind: "登录", icon: "globe", tone: "warning", device: "咖啡馆的浏览器", place: "杭州", unusual: true },
  { id: "r2", at: now - 20 * MINUTE, title: "Kestrel 团队的登录过期了", kind: "账号", icon: "lock", tone: "danger" },
  { id: "r3", at: now - 5 * HOUR, title: "允许北窗资料库修改文档", kind: "授权", icon: "shieldCheck", by: "林未", device: "书房的电脑" },
  { id: "r4", at: now - DAY - 2 * HOUR, title: "换了机房网关的密钥", kind: "密钥", icon: "key", by: "林未", device: "书房的电脑" },
  { id: "r5", at: now - 4 * DAY, title: "接入了手机", kind: "设备", icon: "plug", by: "林未", device: "手机", place: "苏州" },
];
