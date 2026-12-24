// 这个目录里自带的每一句话。默认中文，另有英文；整套换或只改几句都走 AccessProvider。
import type { ConnectorDraft, LinkState } from "./core/types.ts";

const list = (names: readonly string[]) => names.join("、");
type Titles = Partial<Record<LinkState, (name: string) => string>>;

export const zh = {
  locale: "zh-CN",
  failed: "没有办成，请再试一次",
  common: { reveal: "显示完整内容", managedBy: (name: string) => `由${name}管理`, dismiss: "关掉这条提示", raw: "错误原文", cancel: "取消", list, about: (name: string, what: string) => `${name}：${what}` },
  states: {
    unchecked: "未检查", "signed-out": "未登录", "signing-in": "登录中", ready: "可用", renewing: "续期中", expiring: "快到期", expired: "已过期",
    revoked: "已失效", partial: "缺少权限", limited: "额度用完", unreachable: "连不上", failed: "出错", off: "已停用",
  } satisfies Record<LinkState, string> as Record<LinkState, string>,
  next: { "sign-in": "登录", reconnect: "重新登录", grant: "补上权限", check: "检查", enable: "启用" },
  secret: {
    change: "更换", placeholder: "粘贴密钥", broken: "里面有空白或中文，可能没有复制完整", storedIn: (place: string) => `存在${place}`, keep: "保留原来的",
    onceTitle: "请现在保存这个密钥", onceDetail: "它只显示这一次，关掉之后就看不到了。", copy: "复制", saved: "我已经保存好了", saveFirst: "请先复制或保存密钥", done: "完成",
  },
  fields: {
    required: "这一项必填", badUrl: "请填写 http 或 https 开头的完整地址", badPattern: "格式不对", pairNames: "名称不能为空，也不能重复",
    badNumber: (min: number | undefined, max: number | undefined) => (min !== undefined && max !== undefined ? `请填写 ${min} 到 ${max} 之间的数` : min !== undefined ? `不能小于 ${min}` : max !== undefined ? `不能大于 ${max}` : "请填写数字"),
    advanced: "更多设置", name: "名称", value: "值", kept: "已保存，留空就不变", hide: "隐藏这个值", hiddenStays: "已保存的隐藏值不能再显示，填入新值后可以改",
    pairName: (at: number) => `第 ${at} 行的名称`, pairValue: (name: string) => `${name} 的值`, dropPair: (name: string) => `移除 ${name}`, addPair: "添加一行",
  },
  signIn: {
    title: (name: string) => `连接${name}`, again: (name: string) => `重新登录“${name}”`, chooseMethod: "登录方式", noMethod: "这一家暂时没有可用的登录方式",
    code: "代码", openPage: "在任意一台设备上打开", openHere: "在这台打开", copyLink: "复制链接", enterCode: "输入这个代码", copyCode: "复制代码", scan: "或用手机扫码", scanLabel: "登录页面的二维码",
    waitingConfirm: "等你在网页上确认", codeLeft: (left: string) => `代码 ${left} 后过期`, codeExpired: "代码已过期", newCode: "换一个代码",
    waitingBrowser: "请在浏览器里完成登录", linkLeft: (left: string) => `${left} 后失效`, notOpened: "浏览器没有打开？", openAgain: "再打开一次", pasteCode: "粘贴网页给出的代码", submitCode: "提交",
    phases: { starting: "正在准备登录", waiting: "等你确认", checking: "正在核对", choosing: "请选择要用哪一个", done: "已连接", failed: "没有登录成功", expired: "等得太久，这次登录已失效" },
    starts: { browser: "在浏览器中登录", device: "获取代码", secret: "连接", form: "连接", command: "我已经登录好了", import: "使用这个登录" },
    secret: "密钥", copyCommand: "复制命令", found: "在这台设备上找到的登录", nothingFound: "这台设备上没有找到已有的登录。", chooseWhere: "要用哪一个工作区？", useThis: "使用这个",
    connected: "已连接", finish: "完成", tryAgain: "再试一次", startOver: "重新开始", otherWay: "换一种方式",
    searchProvider: "搜索厂家或登录方式", noProvider: "没有找到", clearSearch: "清除搜索", connectedCount: (count: number) => `已连 ${count} 个账号`, otherProvider: "选别的厂家", addTitle: "连接账号", addDetail: "选择厂家，再选择登录方式。",
  },
  accounts: {
    title: "账号", summary: (all: number, ready: number, waiting: number) => `${all} 个账号，${ready} 个可用${waiting ? `，${waiting} 个需要处理` : ""}`,
    add: "添加账号", addFirst: "连接第一个账号", addTo: (name: string) => `再连一个${name}账号`, empty: "还没有连接账号", emptyDetail: "可以用订阅登录，也可以用自己的密钥。",
    orderNote: "靠前的先用", grip: (name: string) => `调整“${name}”的顺序，按上下方向键移动`, moved: (name: string, at: number, count: number) => `${name}，第 ${at} 个，共 ${count} 个`,
    name: "账号名称", enable: (name: string) => `使用“${name}”`, more: (name: string) => `“${name}”的更多操作`, open: "查看详情", check: "检查状态", useFirst: "优先使用", signOut: "退出登录", remove: "移除",
    removeAsk: (name: string) => `移除“${name}”？`, removeDetail: "这台设备会忘记它的登录，过去的对话都会保留。", signOutAsk: (name: string) => `退出“${name}”？`, signOutDetail: "名称和顺序会保留，再次使用时要重新登录。",
    using: (count: number) => `${count} 件工作正在用`, usingNow: (count: number) => `有 ${count} 件工作正在用它，会停下来等待。`, freeAt: "额度恢复于", expiresAt: "到期于",
    method: "登录方式", owner: "归属", managed: "管理", expires: "有效期至", checked: "上次检查",
  },
  rules: {
    title: "在哪里用哪个账号", detail: "没有单独设置的地方沿用上一级。", auto: "自动选择", autoDetail: "按顺序用有余量的账号", none: "不使用", only: "只用一个账号", block: "停用",
    missing: "已移除的账号", inherit: (what: string) => `沿用上级：${what}`,
  },
  credentials: {
    title: "密钥", detail: "只显示结尾几位，完整内容不会再出现。", add: "添加密钥", addTitle: "添加密钥", addSubmit: "保存", empty: "还没有保存密钥", name: "密钥名称",
    check: "检查是否有效", replace: "更换密钥", remove: "删除", more: (name: string) => `“${name}”的更多操作`, newSecret: (name: string) => `“${name}”的新密钥`, saveNew: "换成这个",
    endsWith: (tail: string) => `结尾是 ${[...tail].join(" ")}`, storedIn: (place: string) => `存在${place}`, used: "上次使用", neverUsed: "还没用过", expires: "到期", usedBy: (names: readonly string[]) => `用于${list(names)}`,
    removeAsk: (name: string) => `删除“${name}”？`, removeDetail: "删除后不能恢复。厂家那边的密钥需要另外停用。", removeUsed: (names: readonly string[]) => `${list(names)}正在用它，删除后会连不上。厂家那边的密钥需要另外停用。`,
  },
  identity: {
    menu: "切换身份", current: (name: string) => `当前身份：${name}，切换或管理`, signedOut: "未登录", elsewhere: (count: number) => `其他身份有 ${count} 条新消息`, unread: (count: number) => `${count} 条未读`,
    personal: "个人", organization: "组织", title: "身份与组织", detail: "每个身份的对话、项目和账号互相分开。", here: "当前", preferred: "默认", prefer: "设为默认", switchTo: "切换", verify: "验证后进入", more: (name: string) => `“${name}”的更多操作`,
    manage: "管理账户", manageOrganization: "管理组织", add: "添加身份", signOut: "退出登录", members: (count: number) => `${count} 位成员`,
    invitations: "邀请", invitedTo: (name: string) => `邀请你加入“${name}”`, from: (name: string) => `来自${name}`, accept: (name: string) => `加入“${name}”`, acceptShort: "加入", decline: "谢绝", clear: "清除", inviteUntil: "有效期至", inviteGone: "邀请已过期",
    create: "新建组织", createDetail: "可以和别人共用项目、连接与额度。", createSubmit: "新建", join: "用邀请码加入", joinCode: "邀请码", joinHint: "向组织的管理员索取。", joinSubmit: "加入",
    leave: "离开组织", leaveAsk: (name: string) => `离开“${name}”？`, leaveDetail: "离开后看不到组织里的项目和对话，重新加入需要再次邀请。", soleOwner: "你是唯一的所有者，请先交给别人",
  },
  members: {
    title: "成员", count: (count: number) => `${count} 位成员`, seats: (used: number, total: number) => `席位 ${used} / ${total}`, invite: "邀请成员", search: "搜索姓名或邮箱", none: "没有符合的成员", you: "你", active: "正常", invited: "待接受", suspended: "已停用",
    sent: "邀请于", seen: "上次活动", roleOf: (name: string) => `${name}的角色`, more: (name: string) => `“${name}”的更多操作`, resend: "重新发送邀请", withdraw: "撤回邀请", suspend: "停用", resume: "恢复", remove: "移出组织",
    lastOwner: "至少要保留一位所有者", removeAsk: (name: string) => `把${name}移出组织？`, removeDetail: "对方会立刻失去访问权，留下的工作仍归组织。",
    inviteTitle: "邀请成员", handles: "邮箱", handlesHint: "可以一次粘贴多个。", role: "角色", send: (count: number) => (count > 1 ? `发送 ${count} 份邀请` : "发送邀请"),
    already: "已经在组织里了", needHandle: "请至少填写一个", fixHandle: "请先改好标红的几个", noSeats: (left: number) => `只剩 ${left} 个席位`,
  },
  profile: {
    title: "个人资料", name: "名字", needName: "名字不能为空", changePicture: "更换头像", choosePicture: "选择图片", clearPicture: "移除头像", joined: "加入于",
    methods: "登录方式", methodsDetail: "建议至少留两种，丢了一种还能用另一种进来。", addMethod: "添加方式", used: "上次使用", added: "添加于", removeMethod: "移除", lastMethod: "这是唯一的登录方式，请先添加另一种",
    removeMethodAsk: (name: string) => `移除“${name}”？`, removeMethodDetail: "以后不能再用它登录。", danger: "重要操作",
  },
  scopes: {
    title: "权限", presets: "常用组合", own: "自选", all: "全选", allOf: (group: string) => `全选“${group}”`, risks: { read: "查看", write: "会改动", admin: "影响大" }, required: "必需", added: "新增", removed: "收回",
    neededBy: (names: readonly string[]) => `去掉它会一并去掉${list(names)}。`, brings: (names: readonly string[]) => `会一并选上${list(names)}。`, nothing: "没有权限",
    counts: { read: (count: number) => `可看 ${count} 项`, write: (count: number) => `可改 ${count} 项`, admin: (count: number) => `影响大 ${count} 项` },
  },
  consent: {
    title: (who: string, what: string) => `${who}想使用${what}`, by: (name: string) => `由${name}提供`, verified: "来源已核实", unverified: "来源未核实", theySay: "对方的说明", choose: "具体权限",
    more: (count: number) => `比上次多要 ${count} 项权限。`, noMore: "没有新增的权限。", account: "使用的账号", pickAccount: "选择账号", needAccount: "请先选择账号", place: "使用范围", duration: "有效期", as: "对方会看到",
    grave: "其中有影响大的权限，给之前请确认你信得过对方。", canUndo: "以后可以随时收回", deny: "拒绝", keepOld: "保持原样", allow: (count: number) => (count ? `允许 ${count} 项` : "允许"),
  },
  tools: {
    title: "工具", count: (count: number) => `${count} 个工具`, allow: "直接用", ask: "先问我", deny: "不许用", read: "只查看", write: "会改动", search: "搜索工具", none: "没有符合的工具",
    allOf: (group: string) => `“${group}”的工具全部设为`, ruleOf: (name: string) => `${name}的使用方式`, lacks: (names: readonly string[]) => `还缺权限：${list(names)}`,
  },
  check: {
    idle: "还没有检查过", run: "检查连接", running: "正在检查", again: "再检查一次", passed: "一切正常", warned: "可以用，有几处要留意", failed: (count: number) => `有 ${count} 处没有通过`,
    states: { waiting: "等待", running: "进行中", passed: "通过", warned: "要留意", failed: "没通过", skipped: "跳过" },
  },
  connectors: {
    fields: "连接配置", places: "可用范围", everywhere: "所有地方", onlyIn: "只在选中的地方", nowhere: "一处都没选，现在哪里都不能用。", nowhereShort: "哪里都不能用",
    otherAccount: "换一个账号", signOut: "断开登录", remove: "移除连接", removeAsk: (name: string) => `移除“${name}”？`, removeDetail: "配置和授权会一起删除。对方那边留下的授权，需要到对方的设置里撤销。", more: (name: string) => `“${name}”的更多操作`,
    parts: { values: "连接配置", scopes: "权限", tools: "工具", places: "可用范围" } satisfies Record<keyof ConnectorDraft, string>, changed: (parts: readonly string[]) => `改了${list(parts)}，还没保存`,
    needConsent: (count: number, name: string) => `新增的 ${count} 项权限，要去${name}再确认一次。`, discard: "放弃修改", save: "保存",
    setup: (name: string) => `连接${name}`, stages: { fields: "填写配置", access: "选择权限", "sign-in": "登录", check: "检查" }, signedInAs: (name: string) => `已登录：${name}`, back: "上一步", next: "下一步", signInFirst: "请先完成登录", enable: "保存并启用", enableAnyway: "仍然保存",
  },
  devices: {
    title: "设备", detail: "登录着这个身份的设备。", add: "添加设备", name: "设备名称", here: "这台设备", trusted: "受信任", online: "在线", blocked: "已拦下", seen: "上次活动", running: (count: number) => `${count} 件工作正在进行`, more: (name: string) => `“${name}”的更多操作`,
    trust: "信任这台设备", trustDetail: "下次登录不用再确认", signOut: "退出这台设备", signOutAsk: (name: string) => `让“${name}”退出登录？`, signOutDetail: "再次使用时要重新登录。", runningThere: (count: number) => `上面还有 ${count} 件工作在进行，会停下来。再次使用时要重新登录。`,
    signOutOthers: "退出其他设备", signOutOthersAsk: (count: number) => `让其他 ${count} 台设备都退出？`, asking: "等待确认的设备", wantsIn: (name: string) => `“${name}”想登录`, onlyIfYou: "不是你本人在登录就拒绝。", approve: "是我，允许", deny: "拒绝", unblock: "解除拦截",
    asleep: (count: number, days: number) => `超过 ${days} 天没用的设备（${count}）`,
  },
  pairing: {
    side: "怎么配对", sides: { offer: "显示代码", join: "输入代码" }, offerDetail: "这台显示代码，在新设备上扫码或输入。", showCode: "显示配对代码", joinDetail: "在已经登录的设备上找到“添加设备”，把那里的代码填进来。", join: "配对", nearby: "附近的设备",
    code: "配对代码", copyCode: "复制代码", scanLabel: "配对用的二维码", scanOrType: "用新设备扫码，或在新设备上输入：", type: "在新设备上输入：", left: (left: string) => `${left} 后过期`, renew: "换一个代码", neverShare: "代码等于钥匙，不要发给别人。",
    sameNumber: "两台设备上的数字一样吗？", number: "核对数字", same: "一样", different: "不一样，中断", nameIt: "给它起个名字", may: "它可以", allow: "允许并完成", waitGrant: "数字已核对，请在另一台设备上选择权限", again: "重新配对", cancel: "取消配对", finish: "完成", device: "新设备",
    done: (name: string) => `已配对“${name}”`,
    phases: { starting: "正在准备", waiting: "等待另一台设备", matching: "请核对两边的数字", granting: "请选择新设备能做什么", finishing: "正在完成", done: "已配对", failed: "没有配对成功", expired: "代码已过期" },
  },
  reconnect: {
    title: "需要重新连接", allGood: "所有连接都正常", needYou: (count: number) => `${count} 个需要你处理`, noneNeedYou: "都会自己恢复，不用处理", waiting: (count: number) => `${count} 件工作在等`, resumes: (count: number) => `${count} 件工作停下来等它，恢复后自动继续。`, since: "断开于", stop: "。",
    useInstead: (name: string) => `改用${name}`, instead: "先改用别的", later: "稍后再说",
    titles: {
      expired: (name) => `“${name}”的登录已过期`, revoked: (name) => `“${name}”的授权已失效`, "signed-out": (name) => `“${name}”还没有登录`, expiring: (name) => `“${name}”的登录快到期了`,
      partial: (name) => `“${name}”缺少需要的权限`, limited: (name) => `“${name}”的额度用完了`, unreachable: (name) => `连不上“${name}”`, failed: (name) => `“${name}”出了问题`,
    } as Titles,
  },
  history: {
    title: "登录与授权记录", detail: "谁在什么时候登录、给了什么权限。", filter: "按类别筛选", empty: "没有记录", today: "今天", yesterday: "昨天", unusual: "和平时不一样，是你本人吗？", mine: "是我", notMine: "不是我", more: "更早的记录",
  },
  start: {
    title: "开始设置", stepOf: (at: number, all: number, name: string) => `第 ${at} 步，共 ${all} 步：${name}`, progress: (at: number, all: number) => `第 ${at} 步，共 ${all} 步`, optional: "可跳过", back: "上一步", next: "下一步", skip: "跳过", leave: "以后再说", finish: "开始使用",
    todo: "还可以做这些", ready: "必要的都好了", nextUp: (name: string) => `接下来：${name}`, progressLabel: "设置进度", doneOf: (done: number, all: number) => `${all} 项里完成了 ${done} 项`, done: "已完成", notDone: "还没做", go: "去设置", dismiss: "不再显示",
  },
};

export type AccessWords = typeof zh;

const and = (names: readonly string[]) => (names.length < 2 ? names.join("") : `${names.slice(0, -1).join(", ")} and ${names.at(-1)}`);
const some = (count: number, one: string, many = `${one}s`) => `${count} ${count === 1 ? one : many}`;

export const en: AccessWords = {
  locale: "en",
  failed: "That did not work. Try again",
  common: { reveal: "Show in full", managedBy: (name) => `Managed by ${name}`, dismiss: "Dismiss", raw: "Original error", cancel: "Cancel", list: (names) => names.join(", "), about: (name, what) => `${name}: ${what}` },
  states: { unchecked: "Not checked", "signed-out": "Signed out", "signing-in": "Signing in", ready: "Ready", renewing: "Renewing", expiring: "Expires soon", expired: "Expired", revoked: "Revoked", partial: "Missing access", limited: "Limit reached", unreachable: "Unreachable", failed: "Error", off: "Off" },
  next: { "sign-in": "Sign in", reconnect: "Sign in again", grant: "Grant access", check: "Check", enable: "Turn on" },
  secret: {
    change: "Replace", placeholder: "Paste the key", broken: "It contains spaces or unusual characters. It may not have been copied whole", storedIn: (place) => `Kept in ${place}`, keep: "Keep the current one",
    onceTitle: "Save this key now", onceDetail: "It is shown only once.", copy: "Copy", saved: "I have saved it", saveFirst: "Copy or save the key first", done: "Done",
  },
  fields: {
    required: "This is required", badUrl: "Enter a full address starting with http or https", badPattern: "The format is not right", pairNames: "Names must be filled in and different",
    badNumber: (min, max) => (min !== undefined && max !== undefined ? `Enter a number from ${min} to ${max}` : min !== undefined ? `Must be at least ${min}` : max !== undefined ? `Must be at most ${max}` : "Enter a number"),
    advanced: "More settings", name: "Name", value: "Value", kept: "Saved. Leave empty to keep it", hide: "Hide this value", hiddenStays: "A saved hidden value cannot be shown again. Enter a new one to change this",
    pairName: (at) => `Name in row ${at}`, pairValue: (name) => `Value of ${name}`, dropPair: (name) => `Remove ${name}`, addPair: "Add a row",
  },
  signIn: {
    title: (name) => `Connect ${name}`, again: (name) => `Sign in to “${name}” again`, chooseMethod: "How to sign in", noMethod: "No way to sign in is available here yet",
    code: "Code", openPage: "Open this on any device", openHere: "Open here", copyLink: "Copy link", enterCode: "Enter this code", copyCode: "Copy code", scan: "Or scan with a phone", scanLabel: "QR code for the sign-in page",
    waitingConfirm: "Waiting for you to confirm on the page", codeLeft: (left) => `Code expires in ${left}`, codeExpired: "The code has expired", newCode: "Get a new code",
    waitingBrowser: "Finish signing in in your browser", linkLeft: (left) => `Expires in ${left}`, notOpened: "Browser did not open?", openAgain: "Open again", pasteCode: "Paste the code from the page", submitCode: "Submit",
    phases: { starting: "Getting ready", waiting: "Waiting for you", checking: "Checking", choosing: "Choose which one to use", done: "Connected", failed: "Sign-in did not finish", expired: "This took too long and the sign-in has expired" },
    starts: { browser: "Sign in with browser", device: "Get a code", secret: "Connect", form: "Connect", command: "I have signed in", import: "Use this sign-in" },
    secret: "Key", copyCommand: "Copy command", found: "Sign-ins found on this device", nothingFound: "No existing sign-in was found on this device.", chooseWhere: "Which workspace should be used?", useThis: "Use this",
    connected: "Connected", finish: "Done", tryAgain: "Try again", startOver: "Start over", otherWay: "Use another way",
    searchProvider: "Search makers or ways to sign in", noProvider: "Nothing found", clearSearch: "Clear search", connectedCount: (count) => `${some(count, "account")} connected`, otherProvider: "Choose another maker", addTitle: "Connect an account", addDetail: "Choose a maker, then how to sign in.",
  },
  accounts: {
    title: "Accounts", summary: (all, ready, waiting) => `${some(all, "account")}, ${ready} ready${waiting ? `, ${waiting} need${waiting === 1 ? "s" : ""} attention` : ""}`,
    add: "Add account", addFirst: "Connect your first account", addTo: (name) => `Connect another ${name} account`, empty: "No accounts yet", emptyDetail: "Sign in with a subscription or use your own key.",
    orderNote: "Used from the top", grip: (name) => `Move “${name}” with the up and down arrow keys`, moved: (name, at, count) => `${name}, ${at} of ${count}`,
    name: "account name", enable: (name) => `Use “${name}”`, more: (name) => `More for “${name}”`, open: "Details", check: "Check now", useFirst: "Use first", signOut: "Sign out", remove: "Remove",
    removeAsk: (name) => `Remove “${name}”?`, removeDetail: "This device forgets its sign-in. Past conversations stay. ", signOutAsk: (name) => `Sign out of “${name}”?`, signOutDetail: "Its name and place are kept. You sign in again to use it. ",
    using: (count) => `In use by ${some(count, "task")}`, usingNow: (count) => `${some(count, "task")} using it will stop and wait.`, freeAt: "Limit resets", expiresAt: "Expires",
    method: "Signed in with", owner: "Belongs to", managed: "Managed", expires: "Valid until", checked: "Last checked",
  },
  rules: { title: "Which account is used where", detail: "Places with no setting of their own follow the one above.", auto: "Automatic", autoDetail: "The first in order with room left", none: "Do not use", only: "Only one account", block: "Off", missing: "a removed account", inherit: (what) => `Same as above: ${what}` },
  credentials: {
    title: "Keys", detail: "Only the last characters are shown. The whole key does not appear again.", add: "Add key", addTitle: "Add key", addSubmit: "Save", empty: "No keys saved", name: "key name",
    check: "Check it works", replace: "Replace key", remove: "Delete", more: (name) => `More for “${name}”`, newSecret: (name) => `New key for “${name}”`, saveNew: "Use this one",
    endsWith: (tail) => `Ends with ${[...tail].join(" ")}`, storedIn: (place) => `Kept in ${place}`, used: "Last used", neverUsed: "Never used", expires: "Expires", usedBy: (names) => `Used by ${and(names)}`,
    removeAsk: (name) => `Delete “${name}”?`, removeDetail: "This cannot be undone. Turn the key off with its maker as well.", removeUsed: (names) => `${and(names)} will lose the connection. Turn the key off with its maker as well.`,
  },
  identity: {
    menu: "Switch identity", current: (name) => `Signed in as ${name}. Switch or manage`, signedOut: "Signed out", elsewhere: (count) => `${count} new in other identities`, unread: (count) => `${count} unread`,
    personal: "Personal", organization: "Organizations", title: "Identities and organizations", detail: "Each keeps its own conversations, projects and accounts.", here: "Current", preferred: "Default", prefer: "Make default", switchTo: "Switch", verify: "Verify to enter", more: (name) => `More for “${name}”`,
    manage: "Manage account", manageOrganization: "Manage organization", add: "Add identity", signOut: "Sign out", members: (count) => some(count, "member"),
    invitations: "Invitations", invitedTo: (name) => `You are invited to “${name}”`, from: (name) => `From ${name}`, accept: (name) => `Join “${name}”`, acceptShort: "Join", decline: "Decline", clear: "Clear", inviteUntil: "Valid until", inviteGone: "Invitation expired",
    create: "New organization", createDetail: "Share projects, connections and usage with others.", createSubmit: "Create", join: "Join with a code", joinCode: "Invitation code", joinHint: "Ask the organization's administrator.", joinSubmit: "Join",
    leave: "Leave organization", leaveAsk: (name) => `Leave “${name}”?`, leaveDetail: "You lose its projects and conversations. Coming back needs a new invitation.", soleOwner: "You are the only owner. Hand it over first",
  },
  members: {
    title: "Members", count: (count) => some(count, "member"), seats: (used, total) => `${used} of ${total} seats`, invite: "Invite", search: "Search names or addresses", none: "No matching members", you: "You", active: "Active", invited: "Invited", suspended: "Suspended",
    sent: "Invited", seen: "Last active", roleOf: (name) => `Role of ${name}`, more: (name) => `More for “${name}”`, resend: "Send again", withdraw: "Withdraw invitation", suspend: "Suspend", resume: "Restore", remove: "Remove",
    lastOwner: "At least one owner has to stay", removeAsk: (name) => `Remove ${name}?`, removeDetail: "They lose access at once. Their work stays with the organization.",
    inviteTitle: "Invite members", handles: "Email addresses", handlesHint: "Paste several at once if you like.", role: "Role", send: (count) => (count > 1 ? `Send ${count} invitations` : "Send invitation"),
    already: "Already a member", needHandle: "Enter at least one", fixHandle: "Correct the marked ones first", noSeats: (left) => `Only ${some(left, "seat")} left`,
  },
  profile: {
    title: "Profile", name: "name", needName: "A name is needed", changePicture: "Change picture", choosePicture: "Choose a picture", clearPicture: "Remove picture", joined: "Joined",
    methods: "Ways to sign in", methodsDetail: "Keep at least two, so losing one does not lock you out.", addMethod: "Add a way", used: "Last used", added: "Added", removeMethod: "Remove", lastMethod: "This is the only way in. Add another first",
    removeMethodAsk: (name) => `Remove “${name}”?`, removeMethodDetail: "You can no longer sign in with it.", danger: "Serious actions",
  },
  scopes: {
    title: "Access", presets: "Common sets", own: "Custom", all: "All", allOf: (group) => `All of ${group}`, risks: { read: "Reads", write: "Makes changes", admin: "High impact" }, required: "Required", added: "New", removed: "Withdrawn",
    neededBy: (names) => `Removing it also removes ${and(names)}.`, brings: (names) => `Also turns on ${and(names)}.`, nothing: "No access",
    counts: { read: (count) => `Reads ${count}`, write: (count) => `Changes ${count}`, admin: (count) => `High impact ${count}` },
  },
  consent: {
    title: (who, what) => `${who} wants to use ${what}`, by: (name) => `By ${name}`, verified: "Verified source", unverified: "Source not verified", theySay: "In their words", choose: "What exactly",
    more: (count) => `Asks for ${count} more than last time.`, noMore: "Asks for nothing new.", account: "Account to use", pickAccount: "Choose an account", needAccount: "Choose an account first", place: "Where", duration: "For how long", as: "They will see",
    grave: "Some of this has high impact. Make sure you trust them.", canUndo: "You can withdraw this at any time", deny: "Deny", keepOld: "Keep as it is", allow: (count) => (count ? `Allow ${count}` : "Allow"),
  },
  tools: {
    title: "Tools", count: (count) => some(count, "tool"), allow: "Allow", ask: "Ask me", deny: "Block", read: "Read only", write: "Makes changes", search: "Search tools", none: "No matching tools",
    allOf: (group) => `Set all of “${group}” to`, ruleOf: (name) => `How ${name} may be used`, lacks: (names) => `Still needs: ${and(names)}`,
  },
  check: {
    idle: "Not checked yet", run: "Check connection", running: "Checking", again: "Check again", passed: "Everything works", warned: "Works, with a few things to note", failed: (count) => `${count} did not pass`,
    states: { waiting: "Waiting", running: "Running", passed: "Passed", warned: "Note", failed: "Failed", skipped: "Skipped" },
  },
  connectors: {
    fields: "Connection", places: "Where it can be used", everywhere: "Everywhere", onlyIn: "Only in chosen places", nowhere: "Nothing is chosen, so it cannot be used anywhere.", nowhereShort: "Nowhere",
    otherAccount: "Use another account", signOut: "Sign out", remove: "Remove connection", removeAsk: (name) => `Remove “${name}”?`, removeDetail: "Its settings and access are deleted here. Withdraw what is left in the other service's own settings.", more: (name) => `More for “${name}”`,
    parts: { values: "connection", scopes: "access", tools: "tools", places: "where it is used" }, changed: (parts) => `Changed ${and(parts)}, not saved`,
    needConsent: (count, name) => `${name} will ask you to confirm the ${count} added.`, discard: "Discard", save: "Save",
    setup: (name) => `Connect ${name}`, stages: { fields: "Settings", access: "Access", "sign-in": "Sign in", check: "Check" }, signedInAs: (name) => `Signed in as ${name}`, back: "Back", next: "Next", signInFirst: "Sign in first", enable: "Save and turn on", enableAnyway: "Save anyway",
  },
  devices: {
    title: "Devices", detail: "Where this identity is signed in.", add: "Add device", name: "device name", here: "This device", trusted: "Trusted", online: "Online", blocked: "Blocked", seen: "Last active", running: (count) => `${some(count, "task")} running`, more: (name) => `More for “${name}”`,
    trust: "Trust this device", trustDetail: "No extra confirmation next time", signOut: "Sign out this device", signOutAsk: (name) => `Sign out “${name}”?`, signOutDetail: "It has to sign in again to be used.", runningThere: (count) => `${some(count, "task")} running there will stop. It has to sign in again to be used.`,
    signOutOthers: "Sign out others", signOutOthersAsk: (count) => `Sign out the other ${count} devices?`, asking: "Devices waiting for approval", wantsIn: (name) => `“${name}” wants to sign in`, onlyIfYou: "Deny it unless this is you.", approve: "It is me, allow", deny: "Deny", unblock: "Unblock",
    asleep: (count, days) => `Not used for over ${days} days (${count})`,
  },
  pairing: {
    side: "How to pair", sides: { offer: "Show a code", join: "Enter a code" }, offerDetail: "This device shows a code. Scan or enter it on the new one.", showCode: "Show pairing code", joinDetail: "On a device that is signed in, choose “Add device” and enter its code here.", join: "Pair", nearby: "Nearby",
    code: "Pairing code", copyCode: "Copy code", scanLabel: "QR code for pairing", scanOrType: "Scan with the new device, or enter:", type: "Enter on the new device:", left: (left) => `Expires in ${left}`, renew: "Get a new code", neverShare: "The code is a key. Do not send it to anyone.",
    sameNumber: "Do both devices show this number?", number: "Number to compare", same: "Yes, the same", different: "No, stop", nameIt: "Name it", may: "It may", allow: "Allow and finish", waitGrant: "Numbers match. Choose its access on the other device", again: "Pair again", cancel: "Cancel pairing", finish: "Done", device: "New device",
    done: (name) => `“${name}” is paired`,
    phases: { starting: "Getting ready", waiting: "Waiting for the other device", matching: "Compare the numbers", granting: "Choose what the new device may do", finishing: "Finishing", done: "Paired", failed: "Pairing did not finish", expired: "The code has expired" },
  },
  reconnect: {
    title: "Needs reconnecting", allGood: "All connections work", needYou: (count) => `${count} need you`, noneNeedYou: "All will recover without you", waiting: (count) => `${some(count, "task")} waiting`, resumes: (count) => `${some(count, "task")} stopped for it and will go on by themselves.`, since: "Since", stop: ".",
    useInstead: (name) => `Use ${name}`, instead: "Use another for now", later: "Later",
    titles: {
      expired: (name) => `The sign-in for “${name}” has expired`, revoked: (name) => `Access for “${name}” was withdrawn`, "signed-out": (name) => `“${name}” is not signed in`, expiring: (name) => `The sign-in for “${name}” expires soon`,
      partial: (name) => `“${name}” lacks access it needs`, limited: (name) => `“${name}” has reached its limit`, unreachable: (name) => `“${name}” cannot be reached`, failed: (name) => `“${name}” has a problem`,
    },
  },
  history: { title: "Sign-in and access history", detail: "Who signed in, when, and what was granted.", filter: "Filter by kind", empty: "Nothing recorded", today: "Today", yesterday: "Yesterday", unusual: "This looks different from usual. Was it you?", mine: "It was me", notMine: "Not me", more: "Older" },
  start: {
    title: "Getting started", stepOf: (at, all, name) => `Step ${at} of ${all}: ${name}`, progress: (at, all) => `Step ${at} of ${all}`, optional: "Optional", back: "Back", next: "Next", skip: "Skip", leave: "Later", finish: "Start",
    todo: "A few more things", ready: "The essentials are done", nextUp: (name) => `Next: ${name}`, progressLabel: "Setup progress", doneOf: (done, all) => `${done} of ${all} done`, done: "Done", notDone: "Not done", go: "Set up", dismiss: "Do not show again",
  },
};
