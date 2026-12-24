import { createContext, use, useMemo, type ReactNode } from "react";
import type { KindLook } from "./types.ts";

/** 组件自己会说的话。中文先写，英文有同样的键；应用可以逐句替换。 */
export const chineseArtifacts = {
  common: {
    actionsOf: (name: string) => `${name}的更多动作`, back: "返回", cancel: "取消", clear: "清空", close: "关闭", copied: "已复制", copy: "复制", copyFailed: "没复制成", done: "完成",
    failed: "没办成，再试一次", less: (name: string) => `减小${name}`, more: (name: string) => `增大${name}`, moreActions: "更多", open: "打开", remove: "删除", rename: "重命名", required: "这一项要填", retry: "重试", save: "保存",
  },
  kinds: { document: "文档", code: "代码", page: "网页", app: "应用", image: "图片", diagram: "图示", slides: "幻灯片", sheet: "表格", data: "数据", audio: "音频", video: "视频" },
  /** 网页元素的叫法，点选时显示。 */
  elements: {
    h1: "大标题", h2: "标题", h3: "小标题", h4: "小标题", p: "段落", a: "链接", button: "按钮", img: "图片", svg: "图形", canvas: "画布", input: "输入框", textarea: "输入框", select: "选择框", ul: "列表", ol: "列表", li: "列表项",
    table: "表格", nav: "导航", header: "页头", footer: "页脚", section: "区块", article: "卡片", aside: "侧栏", form: "表单", label: "标签", main: "主体", body: "整页", figure: "图", video: "视频", div: "容器", span: "文字", strong: "重点", small: "小字",
  },
  card: {
    blocked: "现在不能预览", failed: "没有做成", generating: "正在写", outdated: "已有更新的版本", progressOf: (name: string) => `${name}的进度`, resume: "继续", retry: "重新生成", stop: "停下", stopped: "写到一半停了",
  },
  stage: {
    blocked: "这里不能显示", blockedText: "当前的设置不允许预览这类内容。", clearProblems: "清掉这些报错", copyDetail: "复制报错", detail: "完整报错", empty: "还没有内容", emptyText: "写好之后会显示在这里。",
    failed: "没有做成", failedText: "生成时出了问题，原来的版本都还在。", fallback: "回到上一个能用的版本", line: (n: number) => `第 ${n} 行`, loading: "正在载入", noCall: "这个预览没有提供这项能力", strayed: "这一页想自己跳去别的地址，已经拦下了。", strayedBack: "回到原来的页面", partial: "写到一半停了", repair: "让助手修好", repairAll: "一起修好",
    repairNote: "补一句情况，可以不写", resume: "接着写", retry: "重新生成", runtime: (n: number) => `运行时有 ${n} 个报错`, stopped: "写到一半停了", stoppedText: "可以接着写，也可以从头再来。",
  },
  version: {
    all: (n: number) => `全部 ${n} 个版本`, changes: (added: number, removed: number) => `增加 ${added} 行，减少 ${removed} 行`, compareLatest: "和最新的比", comparePrevious: "和上一版比", duplicate: "另存成新的产物", earlier: "更早的版本",
    latest: "最新", name: "给这一版起名字", next: "后一版", none: "还没有版本", noneText: "每改一次，这里就多一版。", nowOf: (n: number, all: number) => `第 ${n} 版，共 ${all} 版`, number: (n: number) => `版本 ${n}`, previous: "前一版", published: "正在分享",
    rename: "改名字", restore: "恢复这一版", restoreHint: "会新建一版，现在的内容还在历史里", restoredFrom: (n: number) => `从版本 ${n} 恢复`, title: "版本历史", toLatest: "看最新的", viewingOld: (n: number, latest: number) => `正在看版本 ${n}，最新的是版本 ${latest}`,
  },
  compare: { changes: "逐行改动", close: "结束比较", divider: "两版的分界", from: "旧的一版", layout: "怎么摆", same: "选两个不同的版本来比。", side: "并排", swap: "对调", swipe: "叠在一起", title: "比较版本", to: "新的一版" },
  source: {
    clearLines: "取消选择", copyFile: "复制全部", copyLines: "复制这几行", discard: "放弃改动", edit: "直接修改", empty: "没有源代码", emptyText: "这个产物没有可以看的源文件。", files: "文件", line: (n: number) => `第 ${n} 行`,
    lines: (from: number, to: number) => (from === to ? `选中第 ${from} 行` : `选中第 ${from}–${to} 行`), save: "存成新版本", tabHint: "先按 Esc，再按 Tab 离开编辑区", unsaved: "有没保存的改动", view: "回到查看", wrap: "自动换行",
  },
  workbench: {
    close: "关闭工作台", closeSide: "收起侧栏", closeTab: (name: string) => `关闭${name}`, copy: "复制内容", copyMore: "复制与导出", expand: "放大", label: (name: string) => `产物：${name}`, open: "打开的产物", others: "切换产物", refresh: "重新载入",
    resizeSide: "调整侧栏宽度", share: "分享", shared: "分享中", shrink: "缩回去", views: "查看方式",
  },
  ask: {
    annotate: "加批注", edit: "请求修改", more: "更多改法", pick: "点选一处来改", pickingStop: "结束点选", placeholder: "想怎么改", queue: "加到后面", quote: "带到对话里", region: "框选一块区域", regionHint: "拖出一块区域，按 Esc 取消",
    removeTarget: (name: string) => `去掉${name}`, send: "发送", stop: "停下", targets: (n: number) => `选中的 ${n} 处`, title: "请求修改选中的内容", toolbar: "选中内容的动作", whole: "描述想改的地方",
  },
  revision: { cancel: "取消", cancelled: "已取消", done: "改好了", failed: "没改成", none: "还没有请求过修改。选中内容，或在下面写一句。", open: "看这一版", queued: "排队中", retry: "再试一次", stop: "停下", undo: "撤回", working: "正在改" },
  note: {
    add: "写批注", allDone: "都处理完了。", include: (n: number) => `带上第 ${n} 条`, lost: "指着的内容已经不在了", none: "还没有批注", noneText: "点选页面上的一处，写下想法。", open: "待处理", pin: (n: number, text: string) => `批注 ${n}：${text}`,
    placeholder: (name: string) => `对“${name}”说点什么`, remove: "删除批注", reopen: "重新打开", replies: (n: number) => `${n} 条回复`, reply: "回复", replySubmit: "回复", resolve: "标为解决", resolved: "已解决", sendAll: (n: number) => `把 ${n} 条交给助手`,
    sendOne: "交给助手去改", sent: "已交给助手", submit: "添加", thread: "批注讨论", title: "批注",
  },
  tweak: { askMore: "再给几个可以调的", changed: (n: number) => `调了 ${n} 处`, ownColor: "自选颜色", reset: "复原", resetOne: (name: string) => `复原${name}`, save: "存成新版本" },
  share: {
    title: (name: string) => `分享“${name}”`, who: "谁能看", how: "怎么分享", link: "链接", embed: "嵌入", copyLink: "复制链接", open: "打开链接", people: "指定的人", since: "开始分享于",
    audience: { private: "只有我", people: "指定的人", team: "团队里的人", link: "有链接的人", public: "所有人" },
    about: { private: "没有分享，别人打不开", people: "只有你邀请的人能打开", team: "同一个团队的人都能打开", link: "拿到链接就能看，不会出现在搜索里", public: "任何人都能找到并打开" },
    update: (n: number) => `更新到版本 ${n}`, behind: (shared: number, latest: number) => `对方看到的是版本 ${shared}，你这里已经是版本 ${latest}。`,
    follow: "总是显示最新版本", followLatest: "你改了，对方看到的也跟着变", followFixed: (n: number) => `对方一直看到版本 ${n}`, remix: "允许别人改成自己的", remixAbout: "对方会得到一份副本，你的不受影响",
    canView: "可以查看", canComment: "可以批注", canEdit: "可以修改", invite: "邀请", invitee: "名字或邮箱", role: "权限", roleOf: (name: string) => `${name}的权限`, removePerson: (name: string) => `不再分享给${name}`, noPeople: "还没有邀请人。", pending: "等待接受",
    domains: "允许嵌入的网站", domainsAbout: "只有这些网站能嵌入。", noDomains: "还没有允许任何网站，嵌入后不会显示。", addDomain: "添加网站", removeDomain: (name: string) => `去掉${name}`, wrongDomain: "这不像一个网站地址，例如 example.com。",
  },
  published: { home: "回到首页", remix: "改成我的", remixHint: "复制一份到你这里，原来的不变", report: "举报", unverified: "这是别人做的内容，没有经过核实。不要在里面填写密码或付款信息。" },
  export: {
    title: "导出", format: "格式", name: "文件名", place: "存到", start: "导出", running: "正在导出", cancel: "取消导出", retry: "再试一次", done: "导出好了", again: "再导出一份", more: "更多选项",
  },
  saveAs: {
    title: "另存为", place: "位置", conflict: "同名文件怎么办", exists: (name: string) => `这里已经有“${name}”。`, keepBoth: "两个都留着", keepBothAbout: "新的会自动加上编号", replace: "换掉原来的", replaceAbout: "原来那个文件的内容会被覆盖", cleaned: (name: string) => `会存成“${name}”，有些符号不能用在文件名里。`,
  },
  app: {
    gate: (name: string) => `“${name}”想用到这些`, required: "必需", remember: "记住这次选择", lacking: "少了必需的一项，打不开。", later: "先不打开", open: "允许并打开", nothing: "不需要任何权限", nothingText: "这个应用只用到页面自己的内容。",
    willAsk: "用到时会问你", denied: "不允许", allowed: "允许", used: "上次使用", reset: "恢复成都要问", usedOf: (used: string, all: string) => `用了 ${used}，共 ${all}`, space: "存储空间", whose: "谁的数据", mine: "只有我", shared: "大家共用",
    noData: "没有存下任何数据。", deleteEntry: (name: string) => `删除${name}`, exportData: "导出数据", clear: "清空", clearMine: "确认清空我的", clearShared: "所有人的都会没有，确认",
  },
  live: { title: "数据来源", fresh: "数据是新的", refreshing: "正在取", stale: "数据旧了", failed: "没取来，显示上次的", paused: "不自动更新", every: "多久更新一次", refresh: "现在更新" },
  leave: { title: "要离开这里吗", text: "产物里的一个链接想打开外面的网页。", stay: "留下", go: "打开", trust: (host: string) => `以后打开 ${host} 不再问` },
  library: {
    title: "产物", search: "搜索产物", sort: "排序", recent: "最近改过", name: "名字", kind: "种类", layout: "排列方式", grid: "格子", list: "列表", create: "新建", filter: "筛选", all: "全部", pinned: "收藏", shared: "分享中", pin: "收藏", unpin: "取消收藏",
    failed: "没能取来产物", loading: "正在取产物", empty: "还没有产物", emptyText: "在对话里请助手做一个文档、网页或小应用，它就会出现在这里。", noMatch: "没有符合的产物", clearFilters: "清掉条件", more: "更多", choose: (name: string) => `选择${name}`,
    chosen: (n: number) => `选了 ${n} 个`, chooseAll: "全选", clearChosen: "取消选择",
  },
  template: {
    title: "模板", search: "搜索模板", category: "分类", own: "我们的", blank: "从空白开始", failed: "没能取来模板", noMatch: "没有合适的模板", noMatchText: "换个说法试试，或者直接说你想要什么。", use: "用这个模板", start: "开始", discuss: "先聊聊", by: "作者", needs: "会用到",
    startTitle: "想做点什么？", startPlaceholder: "说说你想要的东西", form: "做成什么",
  },
  slides: {
    all: "所有页", layout: "查看方式", page: "单页", overview: "总览", notes: "备注", notesPlaceholder: "讲这一页时想说的话", noNotes: "这一页没有备注。", resizeNotes: "调整备注高度", previous: "上一页", next: "下一页", present: "放映", presentHow: "放映方式", presenter: "讲者视图",
    presenterAbout: "看得到备注、下一页和用时", fromStart: "从头放映", add: "加一页", addAfter: "在后面加一页", duplicate: "复制这一页", hide: "放映时跳过", unhide: "恢复放映", up: "往前挪", down: "往后挪", lastOne: "至少要留一页", ask: "请助手改这一页", empty: "还没有页面",
    failed: "这一页没做成", making: (n: number) => `正在做第 ${n} 页`, jump: (n: number, all: number) => `跳到第几页，现在是第 ${n} 页，共 ${all} 页`, pageOf: (n: number, title: string, hidden: boolean) => `第 ${n} 页，${title}${hidden ? "，放映时跳过" : ""}`,
    showing: (name: string) => `正在放映：${name}`, ended: "放完了，再按一下离开。", black: "已黑屏", blackout: "黑屏", stop: "结束放映", nextUp: "下一页", lastPage: "这是最后一页", pauseClock: "暂停计时", resumeClock: "继续计时", resetClock: "重新计时",
  },
  browser: {
    title: "浏览器", tabs: "标签页", newTab: "新标签页", closeTab: (name: string) => `关闭${name}`, untitled: "未命名", controlled: "助手在用", waiting: "等你确认", back: "后退", forward: "前进", reload: "刷新", stop: "停止加载", home: "主页", address: "地址", placeholder: "输入地址",
    copyAddress: "复制地址", openExternal: "在系统浏览器里打开", suggestions: "地址建议", loading: "正在加载页面", security: { local: "本机的页面", secure: "连接已加密", insecure: "连接没有加密", blocked: "被策略拦下" },
    viewport: "画面大小", device: "设备", devices: { phone: "手机", tablet: "平板", laptop: "笔记本", desktop: "桌面" }, custom: "自定义", fill: "铺满", width: "宽度", height: "高度", rotate: "转个方向", zoom: "缩放", zoomFit: "适合窗口", panels: "开发面板", closePanel: "收起面板",
  },
  inspect: {
    console: "控制台", level: "级别", all: "全部", warnings: "警告以上", errors: "只看报错", filter: "筛选", sendErrors: "交给助手", copyAll: "复制全部", clear: "清空", noConsole: "控制台是空的。", noMatch: "没有符合的。", network: "网络请求", onlyFailed: "只看失败的", noNetwork: "还没有请求。",
    address: "地址", status: "状态", kind: "类型", size: "大小", time: "用时", pending: "还没回来", element: "选中的元素", path: "所在层级", reveal: "在页面里指给我看", source: "看源代码", copyLocator: "复制选择器", noShots: "还没有截图。", attach: "带到对话里",
    styles: { color: "文字颜色", "background-color": "底色", "font-size": "字号", "font-weight": "粗细", "line-height": "行高", padding: "内边距", margin: "外边距", "border-radius": "圆角", display: "排布", gap: "间隔" },
  },
  server: { none: "还没有配置预览服务。", stopped: "没启动", starting: "正在启动", running: "运行中", failed: "没启动起来", unhealthy: "没有回应", start: "启动", stop: "停下", restart: "重启", logs: "看日志", configure: "设置预览服务" },
  agent: {
    assistant: "助手", states: { working: (name: string) => `${name}正在操作`, waiting: (name: string) => `${name}在等你`, handed: () => "现在由你操作", done: (name: string) => `${name}做完了` }, takeOver: "我来操作", handBack: "交还给助手", stop: "叫停",
    activity: "助手做过的事", noActions: "还没有动作", waiting: "等你确认", denied: "你没有允许", openShot: "看当时的画面",
    kinds: { open: "打开", click: "点击", type: "输入", select: "选择", scroll: "滚动", read: "阅读", shot: "截图", wait: "等待", submit: "提交", upload: "上传", download: "下载", script: "运行脚本", tab: "切换标签" },
  },
  site: {
    asks: (host: string, title: string) => `需要确认：在 ${host} 上${title}`, sends: "会发出去的内容", files: "会上传的文件", why: "为什么不行，可以不写", deny: "不允许", myself: "我自己来", howLong: "允许多久", left: (time: string) => `还剩 ${time}`, show: (name: string) => `显示${name}`, hide: (name: string) => `遮住${name}`,
    allow: { purchase: "确认付款", delete: "确认删除", other: "允许" }, checked: { purchase: "我核对过金额和内容，付款后可能退不回来", delete: "我知道删掉之后找不回来", other: "我核对过内容，这一步撤不回来" },
    allowance: { once: () => "只这一次", session: () => "这次对话里都允许", always: (host: string) => `${host} 总是允许` }, settled: { allowed: "已允许", denied: "没有允许", expired: "过时了", superseded: "已经不需要" },
    kinds: { open: "打开网站", read: "读取内容", click: "点击", type: "填写", submit: "提交", upload: "上传", download: "下载", login: "登录", purchase: "付款", delete: "删除", publish: "公开发布", script: "运行脚本" },
    planAbout: "同意后，计划之内的步骤不再逐个问；付款、删除这类仍会单独问。", planSites: "会用到的网站", planAvoids: "不会做", planApprove: "按计划做", planEdit: "改一改计划",
    rules: { ask: "每次都问", allow: "直接允许", block: "不许去" }, ruleOf: (host: string) => `${host}的规矩`, addSite: "添加网站", removeRule: (host: string) => `去掉${host}`, noRules: "还没有单独设过的网站，都会先问你。", locked: "由管理员设定",
  },
};

type Loose<T> = T extends string ? string : T extends (...args: infer A) => string ? (...args: A) => string : { [K in keyof T]: Loose<T[K]> };
type Some<T> = T extends string | ((...args: never[]) => string) ? T : { [K in keyof T]?: Some<T[K]> };
export type ArtifactWords = Loose<typeof chineseArtifacts>;
export type ArtifactWordChanges = Some<ArtifactWords>;

function blend<T extends object>(base: T, changes: Some<T> | undefined): T {
  if (!changes) return base;
  const next = { ...base } as Record<string, unknown>;
  for (const [key, value] of Object.entries(changes)) {
    const from = next[key];
    if (value !== undefined) next[key] = typeof value === "object" && value !== null && typeof from === "object" && from !== null ? blend<object>(from, value) : value;
  }
  return next as T;
}

export interface ArtifactSettings {
  words: ArtifactWords;
  kinds: Readonly<Record<string, KindLook>>;
}

const Settings = createContext<ArtifactSettings>({ words: chineseArtifacts, kinds: {} });

export interface ArtifactsProviderProps {
  /** 逐句替换，没写的用外层的。换整套语言时给 englishArtifacts。 */
  words?: ArtifactWordChanges | undefined;
  /** 登记应用自己的产物种类，也能改内置种类的图标和叫法。 */
  kinds?: Readonly<Record<string, KindLook>> | undefined;
  children: ReactNode;
}

/** 不放也能用，默认中文。 */
export function ArtifactsProvider({ words, kinds, children }: ArtifactsProviderProps) {
  const outer = use(Settings);
  const value = useMemo<ArtifactSettings>(() => ({ words: blend<ArtifactWords>(outer.words, words), kinds: kinds ? { ...outer.kinds, ...kinds } : outer.kinds }), [outer, words, kinds]);
  return <Settings value={value}>{children}</Settings>;
}

export const useArtifactSettings = (): ArtifactSettings => use(Settings);
export const useArtifactWords = (): ArtifactWords => use(Settings).words;
