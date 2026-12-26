// 组件自己会说的每一句话。先写中文，英文同样的键；应用可以通过 Provider 逐句替换。
import { isEveryDay, isWorkdays, type ScheduleProblem, type ScheduleRule } from "./core/schedule.ts";
import type { CrewIssue, CrewLoad, CrewTurn } from "./core/crew.ts";
import type { LoopFinding } from "./core/loops.ts";
import type { Weekday } from "./core/dates.ts";
import type { AlertData, BackgroundItem, BatonLeg, GateVerdict, LinkState, MoveCheck, Phase, PhaseGroup, PlaceData, RecoveryAttempt, RemoteDevice, RewindScope, RunAct, ScheduleOutcome, SetupStep, Stage } from "./types.ts";
import type { Attempt } from "./core/loops.ts";
import type { CarryWay } from "./core/carry.ts";
import type { RelayNext, RelayStep } from "./switching/relay.tsx";

interface Span { d: number; h: number; m: number; s: number }
const week = ["日", "一", "二", "三", "四", "五", "六"];
const ordered = (days: readonly Weekday[]) => [...days].sort((a, b) => (a + 6) % 7 - (b + 6) % 7);

function zhRule(rule: ScheduleRule): string {
  const days = (own: readonly Weekday[] | undefined) => isEveryDay(own) ? "每天" : isWorkdays(own) ? "工作日" : `每周${ordered(own!).map((day) => week[day]).join("、")}`;
  switch (rule.kind) {
    case "manual": return "手动开始";
    case "event": return `${rule.label}时`;
    case "once": return `${Number(rule.at.slice(5, 7))}月${Number(rule.at.slice(8, 10))}日 ${rule.at.slice(11)}，只一次`;
    case "daily": return `${days(rule.weekdays)} ${[...rule.times].sort().join("、")}`;
    case "monthly": return `每月${[...rule.days].sort((a, b) => (a < 0 ? 99 : a) - (b < 0 ? 99 : b)).map((day) => (day < 0 ? "最后一天" : `${day}日`)).join("、")} ${[...rule.times].sort().join("、")}`;
    case "interval": {
      const every = rule.minutes % 60 ? `每 ${rule.minutes} 分钟` : rule.minutes === 60 ? "每小时" : `每 ${rule.minutes / 60} 小时`;
      const whole = !rule.from && !rule.until || rule.from === "00:00" && (!rule.until || rule.until === "24:00");
      return [isEveryDay(rule.weekdays) ? "" : days(rule.weekdays), whole ? "" : `${rule.from ?? "00:00"} 到 ${rule.until ?? "24:00"}`, every].filter(Boolean).join(" ");
    }
  }
}

/** 汉字挨着数字或拉丁字母时留一个空格：“4:00 后继续”“Meadow 的额度”。 */
const after = (text: string) => (/[!-~]$/.test(text) ? `${text} ` : text), before = (text: string) => (/^[!-~]/.test(text) ? ` ${text}` : text), both = (text: string) => before(after(text));

export const zh = {
  failed: "没办成，再试一次", cancel: "取消", close: "关闭", save: "保存", optional: "可选", recommended: "推荐", more: "更多", moreFor: (title: string) => `对“${title}”的更多操作`, loading: "正在加载",
  unread: "有新内容", soon: "马上", took: "用了", progress: "进度", of: (done: number, total: number) => `${done} / ${total}`, showOutput: "看输出", hideOutput: "收起输出",
  ago: (minutes: number) => (minutes < 1 ? "刚刚" : minutes < 60 ? `${minutes} 分钟前` : `${Math.floor(minutes / 60)} 小时前`),
  span: ({ d, h, m, s }: Span) => (d ? `${d} 天${h ? ` ${h} 小时` : ""}` : h ? `${h} 小时${m ? ` ${m} 分` : ""}` : m ? `${m} 分${s && m < 10 ? ` ${s} 秒` : "钟"}` : `${s} 秒`),
  size: (count: number) => (count >= 10_000 ? `${Number((count / 10_000).toFixed(1))} 万字元` : `${count} 字元`),
  weekday: (day: Weekday) => `周${week[day]}`, files: (count: number) => `${count} 个文件`,
  changes: (files: number | undefined, added: number, removed: number) => `${files === undefined ? "" : `${files} 个文件，`}增加 ${added} 行，删去 ${removed} 行`,

  // 运行
  phases: {
    queued: "排队中", starting: "正在开始", running: "进行中", waiting: "在等", "needs-you": "等你", pausing: "做完这步就停", paused: "已暂停", limited: "等额度", manual: "你在做", moving: "正在搬",
    recovering: "正在恢复", stopping: "正在停下", done: "完成", failed: "没做成", stopped: "已停下",
  } satisfies Record<Phase, string>,
  groups: { attention: "需要你", active: "进行中", held: "等着", finished: "已结束" } satisfies Record<PhaseGroup, string>,
  acts: { start: "现在开始", pause: "暂停", resume: "继续", stop: "停下", "take-over": "我来做", "give-back": "交还", move: "搬到别处", switch: "换人做", retry: "再做一次", archive: "收起来" } satisfies Record<RunAct, string>,
  actDetails: {
    start: "不等前面的，马上开始", pause: "做完手上这一步再停", resume: "从停下的地方接着做", stop: "做完的留着，手上这一步作废", "take-over": "它先停住，由你亲手做", "give-back": "告诉它你做了什么，让它接着做",
    move: "换一台机器或搬到云端接着做", switch: "换一个帮手，带上来龙去脉", retry: "从头再做一次", archive: "从列表里收起来",
  } satisfies Record<RunAct, string>,
  pauseNow: "马上停", pauseNowDetail: "手上这一步不要了", answer: "去回答", controls: "对这次运行的操作", rename: "改名", stages: "阶段", runs: "所有运行", overview: "总数", batch: "对选中的几个",
  attentionNow: (count: number) => `现在有 ${count} 件事需要你`, goesOnIn: (time: string) => `${after(time)}后继续`, pick: (title: string) => `选中“${title}”`, picked: (count: number) => `已选 ${count} 个`, unpick: "不选了",
  someFailed: (bad: number, all: number) => `${all} 个里有 ${bad} 个没办成`, findRun: "找一次运行", noRuns: "现在没有在做的事", noRunsDetail: "交代一件事，它就会出现在这里。", noMatch: (query: string) => `没有找到“${query}”`, clearSearch: "清掉搜索",
  stageStates: { todo: "还没开始", now: "正在做", done: "做完了", failed: "没做成", skipped: "跳过了", blocked: "被拦住了" } satisfies Record<Stage["state"], string>,
  rewind: {
    title: "可以退回的地方", note: "每做完一步都会留一个", none: "还没有可以退回的地方", noneDetail: "做完第一步之后就会有。", kept: "特意留的", keep: "留住它", unkeep: "不用特意留", compare: "看这之后改了什么", here: "现在在这里", go: "退回到这里",
    ask: (title: string) => `退回到“${title}”`, askDetail: "这之后做的会撤下来。撤下来的也会留一个地方，还能再回去。", scope: "退回什么", undoes: "会撤掉",
    scopes: { both: "文件和对话都退回", files: "只退回文件", talk: "只退回对话" } satisfies Record<RewindScope, string>,
    scopeDetails: { both: "就当后面的没发生过", files: "对话还在，它知道自己做过什么", talk: "文件保持现在的样子，换个说法重新谈" } satisfies Record<RewindScope, string>,
  },

  // 后台
  background: {
    title: "后台", count: (count: number) => `${count} 件在后台`, asks: (count: number) => `${count} 件要你看`, none: "后台没有东西在跑", noneDetail: "派出去的帮手和一直开着的程序会列在这里。", live: "正在跑", over: "已经结束",
    stopAll: "全部停下", clear: "清掉", omitted: (count: number) => `前面还有 ${count} 行`, all: "看全部", output: "输出", outputOf: (title: string) => `${title}的输出`, silent: "还没有输出", latest: "跟到最新",
    kinds: { agent: "帮手", program: "程序", command: "命令", watch: "盯着" } satisfies Record<BackgroundItem["kind"], string>, exit: (code: number) => (code ? `出错结束，退出码 ${code}` : "正常结束"), restarts: (count: number) => `重启过 ${count} 次`,
    stop: (title: string) => `停下${title}`, restart: (title: string) => `重新启动${title}`, dismiss: (title: string) => `移走${title}`, copyAddress: "复制地址", copyCommand: "复制命令", cpu: (percent: number) => `处理器 ${Math.round(percent)}%`, memory: (text: string) => `内存 ${text}`, openTalk: "看它的对话", openItem: "打开",
  },

  // 地点
  place: {
    choose: "在哪里做", none: "还没选地方", find: "找一个地方", kinds: { folder: "这台电脑", worktree: "单独一份副本", container: "容器", remote: "别的机器", cloud: "云端" } satisfies Record<PlaceData["kind"], string>,
    about: { folder: "直接在你的文件夹里改", worktree: "不碰你正在用的文件", container: "和电脑其余部分隔开", remote: "在另一台机器上做", cloud: "关掉电脑也接着做" } satisfies Record<PlaceData["kind"], string>,
    states: { ready: "就绪", asleep: "睡着了", starting: "正在启动", busy: "忙", offline: "连不上", failed: "出错了" } satisfies Record<NonNullable<PlaceData["state"]>, string>,
  },
  setup: { title: "准备环境", ready: "准备好了", stuck: (step: string) => `停在“${step}”`, retry: "从这步再试", skip: "跳过这步", states: { todo: "还没开始", running: "正在做", done: "做完了", failed: "没做成", skipped: "跳过了" } satisfies Record<SetupStep["state"], string> },
  move: {
    title: "搬到别处接着做", to: "搬到", where: "去哪里", checks: "搬之前看过的", goes: "一起搬过去", stays: "留在原处", goOn: "搬完马上接着做", goOnDetail: "不勾就先停着，等你看过再继续", go: "搬过去", moving: "正在搬", done: (name: string) => `已经搬到${before(name)}`,
    doneGoing: "它已经在那边接着做了。原处的副本还留着。", doneWaiting: "它停在搬之前的那一步，等你让它继续。", look: "去看看", needPlace: "先选一个去处", checking: "还在检查", blocked: (count: number) => `还有 ${count} 件事要先解决`, still: (why: string) => `没搬成，活还在原处：${why}`,
    checkStates: { ok: "没问题", note: "要留意", stop: "先要解决", checking: "正在看" } satisfies Record<MoveCheck["state"], string>,
  },

  // 手动接管
  manual: {
    asked: (name: string) => `${after(name)}请你来做一步`, mine: "现在由你来做", mineDetail: (name: string) => `${after(name)}停住了，看着但不动手`, elsewhere: (who: string) => `${after(who)}正在操作`, elsewhereDetail: "这里先只能看", someone: "别处", returning: (name: string) => `正在交还给${before(name)}`,
    waits: (time: string) => `再等 ${time}`, take: "我来做", takeHere: "拿到这里来", decline: "跳过这步", giveBack: "交还", backTitle: (name: string) => `交还给${before(name)}`, backDetail: "它没看见你做的过程，说一声才接得上。", keep: "我再做会儿", changed: "你这段时间做了", note: "想交代的话", noteHint: "例如：已经登录好了，验证码不用管",
    next: "然后", nexts: { "go-on": "接着做", check: "先看一遍我做的，再接着做", wait: "先别动，等我开口" }, nextDetails: { "go-on": "从你停下的地方继续", check: "有不对的先告诉你", wait: "停在这里，不花额度" },
  },

  // 额度与资源
  limits: {
    title: "额度", free: (free: number, all: number) => `${all} 家里有 ${free} 家还能用`, none: "还没有接上任何一家", noneDetail: "接上之后，这里会显示各家还剩多少。", used: (share: string) => `已用 ${share}`, spent: "用完了", close: "快用完了", unread: "没有报告", stale: (when: string) => `${after(when)}已重置，之后没有新读数`, noReset: "没有报告重置时间", elapsed: (share: string) => `时间已过 ${share}`,
    runsOut: (when: string) => `照这样用，${after(when)}用完`, resets: (time: string) => `${after(time)}后重置`, freeIn: (time: string) => `${after(time)}后能用`, using: (count: number) => `${count} 件在用`, refresh: "重新读一次", signedOut: "已经退出登录", signIn: "登录", cannotRead: "这一家读不到额度，用完时会直接告诉你。",
    extra: "用完后另外付费", extraDetail: "按实际用量计费", extraOn: "用完后会另外付费", extraOff: "用完就停，不另外付费", checked: "读数时间", outTitle: (maker: string) => `${after(maker)}的额度用完了`, closeTitle: (maker: string, share: string, label: string) => `${after(maker)}的${both(label)}额度用了 ${share}`,
    stopped: (subject: string) => `“${subject}”停在这里，做完的都在。`, mayStop: (subject: string) => `“${subject}”可能做到一半停下。`, back: (when: string) => `${after(when)}恢复。`, thisWay: "就这样", choose: (title: string) => `选“${title}”`,
    machine: "这台电脑", slots: "同时在做", slotsMost: "最多同时做几件", slotsAre: (used: number, total: number) => `${total} 个名额用了 ${used} 个`, slotsWaiting: (count: number) => `还有 ${count} 件在排队`, slotsOver: "调小之后，正在做的会做完，不会被打断",
  },

  // 换人
  switching: {
    title: "换人接着做", detail: (name: string) => `${after(name)}做过的不会丢。选谁来接，再看看带什么过去。`, to: "换成谁", find: "找人", carries: "带过去的", fits: (size: string, room: string) => `${size}，装得下 ${room}`, over: (size: string) => `多了 ${size}`, makeFit: "帮我配到装得下", always: "必带", wayOf: (label: string) => `${after(label)}怎么带`,
    ways: { whole: "原样", brief: "只带摘要", leave: "不带" } satisfies Record<CarryWay, string>, note: "对接手的人说", noteHint: "例如：方向定了，不要再改开头", needTarget: "先选一个人", tooMuch: "对方装不下，先少带一些", going: "正在交接", go: (name: string) => `换成${before(name)}`, goAny: "换人",
  },

  // 同一位换个模型
  relay: {
    title: (name: string) => `为${both(name)}切换模型`, detail: (name: string) => `${after(name)}会在原对话里继续，职责和分工保持不变。`, now: (model: string) => `现在用${before(model)}`,
    next: "候选模型", order: "按顺序选择第一个可用的模型。切换时会核对账号状态和上下文容量。", none: "没有安排接替的模型。", reading: "正在读接替的次序",
    standing: { ready: "账号可用", same: "和现在是同一个", off: "现在接不了", unknown: "不知道现在能不能接" } satisfies Record<RelayNext["state"], string>,
    keeps: "保留的内容", leaves: "随模型变化", steps: "切换记录", noSteps: "还没有换过。", way: (from: string, to: string) => `${from} → ${to}`,
    stepStates: { opening: "等它接手", done: "接手了", failed: "没接成" } satisfies Record<RelayStep["state"], string>,
    ways: "其他操作", goesOn: "如果正在等同伴，收到回信或新消息后继续。", go: "切换模型", going: "正在切换",
  },

  // 编队
  crew: {
    title: "编队", ready: "可以开工", notReady: "还不能开工", none: "还没有分工", noneDetail: "定下有哪些职责，再选谁来担。", suited: "适合这个职责", others: "其他人", everyone: "所有人", seat: (role: string, name: string) => `${role}：${name}`, swap: "换成", earlier: "往前排", promote: "改由它担任", about: "看它的情况", remove: "拿掉",
    holders: (role: string) => `${after(role)}由谁担任`, backups: "顶替", backupsOf: (role: string) => `${after(role)}的顶替次序`, addBackup: (role: string) => `给${both(role)}加一个顶替的`, assign: (role: string) => `选谁担任${before(role)}`, addMore: "再加一个", choose: "选一个", empty: "还没有人", standing: (who: string, whom: string) => `${after(whom)}用不了，${after(who)}在顶替`, covering: (who: string) => `还没有人担任，${after(who)}先顶着`,
    states: { free: "有空", busy: "在忙", off: "没启用" },
    turns: { you: "等你", busy: "在做", held: "卡住了", free: "有空", off: "用不了", done: "做完了" } satisfies Record<CrewTurn, string>,
    loads: { you: (n: number) => `${n} 件等你`, busy: (n: number) => `${n} 件在做`, held: (n: number) => `${n} 件卡住`, waiting: (n: number) => `${n} 件待接手`, done: (n: number) => `${n} 件做完` } satisfies Record<keyof CrewLoad, (n: number) => string>,
    issues: {
      empty: () => "这个职责必须有人担", "same-maker": (who: string, other: string) => `${after(who)}和“${other}”是同一家的，容易看不出自己的错`, spent: (who: string) => `${after(who)}的额度用完了，也没有人能顶替`, off: (who: string) => `${after(who)}用不了，也没有人能顶替`, "no-backup": (who: string) => `${after(who)}的额度快用完了，还没安排顶替`,
    } satisfies Record<CrewIssue["kind"], (who: string, other: string) => string>,
    baton: "活在谁手上", legs: { done: "交出去了", now: "正在做", next: "等着接", returned: "退回去重做", failed: "没做成" } satisfies Record<BatonLeg["state"], string>,
  },

  // 质量
  quality: {
    title: "复核", clear: "都看过了，可以放行", waitingFor: (count: number) => `还差 ${count} 位`, notYet: (names: string[]) => `还差${names.join("、")}`, none: "没有安排复核", noneDetail: "重要的产出，最好请另一家的帮手看一遍。", states: { todo: "还没看", running: "正在看", passed: "通过", changes: "要改", rejected: "否决", failed: "没看成", waived: "不等了" } satisfies Record<GateVerdict["state"], string>,
    stale: "结论过时了", staleDetail: "看的是旧的一版，之后又改过", open: (count: number) => `${count} 个问题没解决`, ask: "请它看", again: "再看一遍", waive: "不等它", waiveTitle: (name: string) => `不等${both(name)}的结论`, waiveDetail: "理由会记下来，以后的人看得到。", reason: "为什么不等", reasonHint: "例如：只改了错别字，不影响结论", needReason: "写一句理由",
    yours: "你的意见", yoursStale: "内容改过了，请重新看", say: "补充说明", sayWhy: "说清要改哪里、改成什么样", send: "提交", edit: "改我的意见", keep: "不改了", earlier: (count: number) => `以前 ${count} 轮`,
    rounds: "一轮轮的修补", noRounds: "还没有修过", round: (n: number) => `第 ${n} 轮`, roundNow: (n: number, open: number) => `第 ${n} 轮之后还剩 ${open} 个问题`, roundIs: (n: number, found: number, fixed: number, open: number) => `第 ${n} 轮：发现 ${found} 个，修好 ${fixed} 个，还剩 ${open} 个`, most: (n: number, all: number) => `${n} / ${all} 轮`,
    trends: { clear: "都解决了", down: "在变少", flat: "没有变少", up: "变多了" },
  },
  loop: {
    titles: { "same-failure": (count) => `同一个问题连着失败了 ${count} 次`, "back-and-forth": (count) => `改过去又改回来，已经 ${count} 个来回`, "no-progress": (count) => `连着 ${count} 轮，问题没有变少` } satisfies Record<LoopFinding["kind"], (count: number) => string>,
    paused: "它已经停下来，等你定个方向。", still: "它还在继续。你可以让它换个做法。", evidence: "依据", results: { failed: "没成", passed: "成了", unclear: "没有定论" } satisfies Record<Attempt["result"], string>, left: (count: number) => `剩 ${count} 个`, ways: "怎么拉回来", needChoice: "先选一条路", needWords: "先写几句", go: "就这么办", dismiss: "没在绕圈，继续",
  },

  // 定时
  schedule: {
    title: "定时工作", create: "新建定时工作", none: "还没有定时工作", noneDetail: "让它每天早上整理一遍消息，或者每周五写好周报。", rule: zhRule, inZone: (rule: string, city: string) => `${rule}（${city}时间）`, recent: "最近几次", switch: (title: string) => `开关：${title}`, running: "正在跑", off: "已关上", past: "已经过了", nextIn: (time: string) => `${after(time)}后`,
    in: (time: string) => `${after(time)}后`, runNow: "现在跑一次", runNowDetail: "不影响下一次", edit: "修改", copy: "照着再建一个", delete: "删掉", upcoming: "接下来", quiet: (span: string) => `接下来 ${after(span)}没有要跑的`, andMore: (count: number) => `另外还有 ${count} 次`,
    outcomes: { done: "做成了", failed: "没做成", skipped: "跳过了", missed: "错过了", stopped: "被停下", running: "正在跑" } satisfies Record<ScheduleOutcome["state"], string>,
    name: "名字", nameHint: "例如：早间消息整理", needName: "给它起个名字", prompt: "到时候做什么", promptHint: "像平时说话那样写清楚要什么、交到哪里", promptDetail: "到点时没有人在旁边，把要用的材料和做完的样子都写上。", needPrompt: "写清楚要做什么", when: "什么时候", who: "谁来做", where: "在哪里做", zone: "时区",
    kinds: { daily: "每天", interval: "隔一段", monthly: "每月", once: "只一次", event: "等一件事" }, every: "每", minutes: "间隔分钟数", minutesUnit: "分钟，在", span: "一天里的哪一段", monthDays: "每月哪几天", lastDay: "最后一天", timeAt: (n: number) => `第 ${n} 个时刻`, removeTime: (time: string) => `去掉 ${time}`, addTime: "再加一个时刻",
    weekdays: "星期几", onlyWorkdays: "只要工作日", everyDay: "每天都要", moment: "哪一刻", event: "等什么", often: (count: number) => `一天要跑 ${count} 次，会花不少额度`, nextFew: "接下来几次", here: (when: string) => `你这里是${before(when)}`,
    overlap: "上次还没做完", overlaps: { skip: "这次跳过", queue: "排在后面", replace: "停掉上次，做新的" }, missed: "到点时电脑关着", misses: { "run-once": "开机后补做一次", skip: "错过就算了" },
    problems: { "no-time": "至少要有一个时刻", "bad-time": "有个时刻没填对", "no-day": "至少选一天", "too-often": "最短隔 5 分钟", backwards: "结束要晚于开始", past: "这一刻已经过去了", "bad-moment": "选一个日期和时刻", "no-event": "选一件要等的事", never: "这样的日子不存在，它永远不会跑" } satisfies Record<ScheduleProblem, string>,
  },

  // 遥控
  remote: {
    title: "从别的设备接着做", on: (count: number) => (count ? `${count} 台设备连着` : "开着，还没有设备连上"), off: "关着", offDetail: "打开后，出门时可以用手机看进度、回答问题。活仍然在这台电脑上做。", devices: "连过的设备", own: "这一台", seen: "上次在", remove: "断开并忘掉", pair: "加一台设备", pairDetail: "在另一台设备上打开同一个应用，输入这几个字符。", codeIs: (code: string) => `配对码 ${code}`,
    copyCode: "复制配对码", copyLink: "复制链接", expires: (time: string) => `${after(time)}后失效`, expired: "已经失效", renew: "换一个", reachOf: (name: string) => `${after(name)}能做什么`,
    kinds: { phone: "手机", tablet: "平板", desktop: "电脑", web: "浏览器", watch: "手表" } satisfies Record<RemoteDevice["kind"], string>, states: { active: "正在用", idle: "连着", offline: "不在线" } satisfies Record<RemoteDevice["state"], string>,
    reaches: { view: "只能看", steer: "能说话和批准", full: "全都能做" } satisfies Record<RemoteDevice["reach"], string>, reachDetails: { view: "看进度和结果", steer: "回答问题、同意操作、交代新的话", full: "还能停下、搬走、改设置" } satisfies Record<RemoteDevice["reach"], string>,
    links: { online: "连着", connecting: "正在连接", retrying: "断开了，正在重连", offline: "连不上" } satisfies Record<LinkState["state"], string>, attempt: (n: number) => `第 ${n} 次`, again: (time: string) => `${after(time)}后再试`, since: "已经", queued: (count: number) => `${count} 句话存在这里，连上就送到`, retryNow: "现在就连", local: "改在这台电脑上做",
  },

  // 通知与恢复
  alerts: {
    title: "通知", all: "全部", asks: "等你", unread: "没看", first: "等你决定", rest: "其余", none: "没有新通知", noneDetail: "要你决定的、没做成的、做完的，都会到这里。", noneUnread: "都看过了", noneAsks: "没有要你决定的", snooze: "过会儿再提醒", after: (minutes: number) => (minutes < 60 ? `${minutes} 分钟后` : minutes < 1440 ? `${minutes / 60} 小时后` : "明天这时候"),
    markRead: "标成看过", markUnread: "标成没看", readAll: "全部看过", mute: (name: string) => `不再提醒“${name}”`, remove: "移走", quietOn: "先别打扰我", quietOff: "恢复提醒", quieted: "勿扰中。等你决定的仍会记在这里，不响也不弹出。", later: (count: number) => `另有 ${count} 条过会儿再提醒`,
    search: "搜索通知", noneFound: "没有找到", pick: (title: string) => `选“${title}”`, picked: (count: number) => `选了 ${count} 条`, unpick: "不选了", removed: (count: number) => `移走了 ${count} 条`, failed: "通知没有取到", more: "更早的",
    kinds: { "needs-you": "等你决定", failed: "没做成", done: "做完了", limit: "额度", handoff: "交接", schedule: "定时工作", note: "消息" } satisfies Record<AlertData["kind"], string>,
  },
  recovery: {
    kept: "还在", lost: "没了", retriesIn: (time: string) => `${after(time)}后自己再试`, tries: (done: number, total: number) => `试过 ${done} 次，最多 ${total} 次`, hold: "先别试", now: "现在就试", tried: "已经试过", earlier: (count: number) => `前面还有 ${count} 次`, results: { failed: "没成", worked: "成了", running: "正在试" } satisfies Record<RecoveryAttempt["result"], string>, ways: "接下来怎么办", loses: "会丢东西", needChoice: "先选一条路", go: "就这么办", raw: "原始报错",
  },
  center: { title: "运行与调度", sections: "各处", detail: "细节", closeDetail: "收起细节" },
};

export type OperationsWords = typeof zh;

const days = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
const plural = (count: number, one: string, many = `${one}s`) => `${count} ${count === 1 ? one : many}`;

function enRule(rule: ScheduleRule): string {
  const on = (own: readonly Weekday[] | undefined) => isEveryDay(own) ? "Every day" : isWorkdays(own) ? "Weekdays" : ordered(own!).map((day) => days[day]).join(", ");
  switch (rule.kind) {
    case "manual": return "Started by hand";
    case "event": return `When: ${rule.label}`;
    case "once": return `Once, ${rule.at.replace("T", " ")}`;
    case "daily": return `${on(rule.weekdays)} at ${[...rule.times].sort().join(", ")}`;
    case "monthly": return `Monthly on ${rule.days.map((day) => (day < 0 ? "the last day" : `day ${day}`)).join(", ")} at ${[...rule.times].sort().join(", ")}`;
    case "interval": return `${on(rule.weekdays)}, every ${rule.minutes % 60 ? `${rule.minutes} min` : plural(rule.minutes / 60, "hour")}${rule.from || rule.until ? `, ${rule.from ?? "00:00"}–${rule.until ?? "24:00"}` : ""}`;
  }
}

export const en: OperationsWords = {
  failed: "That did not work. Try again.", cancel: "Cancel", close: "Close", save: "Save", optional: "optional", recommended: "Recommended", more: "More", moreFor: (title) => `More for “${title}”`, loading: "Loading",
  unread: "Something new", soon: "any moment", took: "took", progress: "Progress", of: (done, total) => `${done} / ${total}`, showOutput: "Show output", hideOutput: "Hide output",
  ago: (minutes) => (minutes < 1 ? "just now" : minutes < 60 ? `${minutes} min ago` : `${Math.floor(minutes / 60)} h ago`), span: ({ d, h, m, s }) => (d ? `${d}d${h ? ` ${h}h` : ""}` : h ? `${h}h${m ? ` ${m}m` : ""}` : m ? `${m}m${s && m < 10 ? ` ${s}s` : ""}` : `${s}s`),
  size: (count) => (count >= 1000 ? `${Number((count / 1000).toFixed(1))}k tokens` : `${count} tokens`), weekday: (day) => days[day]!, files: (count) => plural(count, "file"), changes: (files, added, removed) => `${files === undefined ? "" : `${plural(files, "file")}, `}${added} added, ${removed} removed`,
  phases: { queued: "Queued", starting: "Starting", running: "Running", waiting: "Waiting", "needs-you": "Needs you", pausing: "Pausing after this step", paused: "Paused", limited: "Waiting for a limit", manual: "In your hands", moving: "Moving", recovering: "Recovering", stopping: "Stopping", done: "Done", failed: "Failed", stopped: "Stopped" },
  groups: { attention: "Needs you", active: "Running", held: "Waiting", finished: "Finished" },
  acts: { start: "Start now", pause: "Pause", resume: "Resume", stop: "Stop", "take-over": "Take over", "give-back": "Hand back", move: "Move", switch: "Switch agent", retry: "Run again", archive: "Archive" },
  actDetails: { start: "Do not wait for the others", pause: "Finish this step, then stop", resume: "Go on from where it stopped", stop: "What is done stays; this step is dropped", "take-over": "It holds still while you do it", "give-back": "Tell it what you did and let it go on", move: "Go on, on another machine or in the cloud", switch: "Another agent takes it on, with the background", retry: "From the beginning", archive: "Put it away" },
  pauseNow: "Stop right now", pauseNowDetail: "Drops the step in hand", answer: "Answer", controls: "Run controls", rename: "Rename", stages: "Stages", runs: "All runs", overview: "Totals", batch: "For the selected runs",
  attentionNow: (count) => `${plural(count, "run")} need you now`, goesOnIn: (time) => `goes on in ${time}`, pick: (title) => `Select “${title}”`, picked: (count) => `${count} selected`, unpick: "Clear", someFailed: (bad, all) => `${bad} of ${all} did not work`,
  findRun: "Find a run", noRuns: "Nothing is running", noRunsDetail: "Hand something over and it shows up here.", noMatch: (query) => `Nothing matches “${query}”`, clearSearch: "Clear search",
  stageStates: { todo: "not started", now: "in progress", done: "done", failed: "failed", skipped: "skipped", blocked: "blocked" },
  rewind: { title: "Checkpoints", note: "One is kept after every step", none: "No checkpoints yet", noneDetail: "The first step makes one.", kept: "Kept on purpose", keep: "Keep", unkeep: "Stop keeping", compare: "See what changed since", here: "You are here", go: "Go back to here", ask: (title) => `Go back to “${title}”`, askDetail: "What came after is taken back. A checkpoint is kept for it too, so you can return.", scope: "What to restore", undoes: "Takes back",
    scopes: { both: "Files and conversation", files: "Files only", talk: "Conversation only" }, scopeDetails: { both: "As if the rest never happened", files: "It still remembers what it did", talk: "Files stay as they are" } },
  background: { title: "Background", count: (count) => `${count} in the background`, asks: (count) => `${count} need a look`, none: "Nothing in the background", noneDetail: "Helpers and long-running programs show up here.", live: "Running", over: "Finished", stopAll: "Stop all", clear: "Clear", omitted: (count) => `${count} earlier lines`, all: "See all", output: "Output", outputOf: (title) => `Output of ${title}`, silent: "No output yet", latest: "Jump to latest",
    kinds: { agent: "Agent", program: "Program", command: "Command", watch: "Watch" }, exit: (code) => (code ? `Exited with ${code}` : "Finished"), restarts: (count) => `Restarted ${count}×`, stop: (title) => `Stop ${title}`, restart: (title) => `Restart ${title}`, dismiss: (title) => `Dismiss ${title}`, copyAddress: "Copy address", copyCommand: "Copy command", cpu: (percent) => `CPU ${Math.round(percent)}%`, memory: (text) => `Memory ${text}`, openTalk: "See its conversation", openItem: "Open" },
  place: { choose: "Where to work", none: "No place chosen", find: "Find a place", kinds: { folder: "This computer", worktree: "A separate copy", container: "Container", remote: "Another machine", cloud: "Cloud" }, about: { folder: "Works in your own folder", worktree: "Leaves the files you are using alone", container: "Kept apart from the rest of the computer", remote: "Works on another machine", cloud: "Goes on with your computer off" }, states: { ready: "Ready", asleep: "Asleep", starting: "Starting", busy: "Busy", offline: "Unreachable", failed: "Failed" } },
  setup: { title: "Setting up", ready: "Ready", stuck: (step) => `Stopped at “${step}”`, retry: "Try from here", skip: "Skip this step", states: { todo: "not started", running: "in progress", done: "done", failed: "failed", skipped: "skipped" } },
  move: { title: "Go on somewhere else", to: "to", where: "Where to", checks: "Checked first", goes: "Moves along", stays: "Stays behind", goOn: "Go on as soon as it arrives", goOnDetail: "Otherwise it waits for you there", go: "Move", moving: "Moving", done: (name) => `Moved to ${name}`, doneGoing: "It is already going on there. The copy here is kept.", doneWaiting: "It is waiting where it left off.", look: "Go there", needPlace: "Choose where to first", checking: "Still checking", blocked: (count) => `${plural(count, "thing")} to settle first`, still: (why) => `Not moved. The work is still where it was: ${why}`, checkStates: { ok: "fine", note: "worth knowing", stop: "settle first", checking: "checking" } },
  manual: { asked: (name) => `${name} asks you to do one step`, mine: "You have the controls", mineDetail: (name) => `${name} is watching and holding still`, elsewhere: (who) => `${who} has the controls`, elsewhereDetail: "You can watch from here", someone: "Another device", returning: (name) => `Handing back to ${name}`, waits: (time) => `waits ${time}`, take: "I will do it", takeHere: "Take over here", decline: "Skip this step", giveBack: "Hand back", backTitle: (name) => `Hand back to ${name}`, backDetail: "It did not see what you did, so tell it.", keep: "Not yet", changed: "What you did", note: "A word to go with it", noteHint: "For example: signed in, no code needed",
    next: "Then", nexts: { "go-on": "Go on", check: "Look over what I did, then go on", wait: "Wait until I say so" }, nextDetails: { "go-on": "From where you stopped", check: "Tell me first if something is off", wait: "Stays here and spends nothing" } },
  limits: { title: "Limits", free: (free, all) => `${free} of ${all} can still work`, none: "No maker connected", noneDetail: "Once connected, what is left shows here.", used: (share) => `${share} used`, spent: "Used up", close: "Nearly used up", unread: "Unreported", stale: (when) => `Reset ${when}, with no reading since`, noReset: "Reset unreported", elapsed: (share) => `${share} of the time has passed`, runsOut: (when) => `At this pace, gone by ${when}`, resets: (time) => `resets in ${time}`, freeIn: (time) => `free in ${time}`, using: (count) => `${count} using it`, refresh: "Read again", signedOut: "Signed out", signIn: "Sign in", cannotRead: "This maker does not report its limits. You will be told when they run out.",
    extra: "Pay for more when used up", extraDetail: "Billed by use", extraOn: "Pays for more when used up", extraOff: "Stops when used up", checked: "Read", outTitle: (maker) => `${maker} is used up`, closeTitle: (maker, share, label) => `${maker} has used ${share} of its ${label} limit`, stopped: (subject) => `“${subject}” stopped here. What it did is kept.`, mayStop: (subject) => `“${subject}” may stop half way.`, back: (when) => ` Back ${when}.`, thisWay: "Do this", choose: (title) => `Choose “${title}”`,
    machine: "This computer", slots: "At the same time", slotsMost: "Most at the same time", slotsAre: (used, total) => `${used} of ${total} slots used`, slotsWaiting: (count) => `${count} waiting in line`, slotsOver: "Those already running will finish" },
  switching: { title: "Switch agent", detail: (name) => `Nothing ${name} did is lost. Choose who takes over and what goes along.`, to: "Switch to", find: "Find someone", carries: "Goes along", fits: (size, room) => `${size} of ${room}`, over: (size) => `${size} too much`, makeFit: "Make it fit", always: "Always", wayOf: (label) => `How ${label} goes along`, ways: { whole: "In full", brief: "Summary", leave: "Leave" }, note: "A word to the next one", noteHint: "For example: the direction is settled, keep the opening", needTarget: "Choose someone first", tooMuch: "Too much for them. Leave something out.", going: "Handing over", go: (name) => `Switch to ${name}`, goAny: "Switch" },
  relay: {
    title: (name) => `Change the model for ${name}`, detail: (name) => `${name} keeps the same conversation, role and assignments.`, now: (model) => `Now on ${model}`,
    next: "Model order", order: "Daoris checks account availability and context capacity in this order when you switch.", none: "No model is set up to take over.", reading: "Reading who comes next",
    standing: { ready: "Account ready", same: "The one at work now", off: "Cannot take it now", unknown: "Not known whether it can" },
    keeps: "What stays", leaves: "What changes", steps: "Model history", noSteps: "None yet.", way: (from, to) => `${from} → ${to}`, stepStates: { opening: "Waiting for it to take over", done: "Took over", failed: "Did not take it" },
    ways: "Other actions", goesOn: "While waiting on a colleague, the next reply or message resumes work.", go: "Switch model", going: "Switching",
  },
  crew: { title: "Crew", ready: "Ready", notReady: "Not ready", none: "No roles yet", noneDetail: "Name the roles, then choose who holds them.", suited: "Suited to this role", others: "Others", everyone: "Everyone", seat: (role, name) => `${role}: ${name}`, swap: "Change to", earlier: "Move up", promote: "Make it the holder", about: "About this agent", remove: "Remove", holders: (role) => `Who holds ${role}`, backups: "Stand-ins", backupsOf: (role) => `Stand-ins for ${role}, in order`, addBackup: (role) => `Add a stand-in for ${role}`, assign: (role) => `Choose who holds ${role}`, addMore: "Add another", choose: "Choose", empty: "No one yet", standing: (who, whom) => `${whom} cannot work, ${who} stands in`, covering: (who) => `No one holds it yet, ${who} is covering`,
    states: { free: "Free", busy: "Busy", off: "Not on" }, turns: { you: "Waiting for you", busy: "At work", held: "Held up", free: "Free", off: "Cannot work", done: "Finished" },
    loads: { you: (n) => `${n} waiting for you`, busy: (n) => `${n} at work`, held: (n) => `${n} held up`, waiting: (n) => `${n} to take up`, done: (n) => `${n} finished` }, issues: { empty: () => "This role needs someone", "same-maker": (who, other) => `${who} and “${other}” are from one maker and may miss the same mistakes`, spent: (who) => `${who} is used up and no one can stand in`, off: (who) => `${who} cannot work and no one can stand in`, "no-backup": (who) => `${who} is nearly used up and has no stand-in` }, baton: "Who has the work", legs: { done: "handed on", now: "working", next: "next", returned: "sent back", failed: "failed" } },
  quality: { title: "Review", clear: "All in. Good to go.", waitingFor: (count) => `${count} still to come`, notYet: (names) => `Waiting for ${names.join(", ")}`, none: "No review arranged", noneDetail: "For work that matters, have another maker’s agent look it over.", states: { todo: "not yet", running: "reading", passed: "passed", changes: "needs changes", rejected: "rejected", failed: "could not review", waived: "not waited for" }, stale: "Out of date", staleDetail: "It read an earlier version", open: (count) => `${count} open`, ask: "Ask", again: "Ask again", waive: "Do not wait", waiveTitle: (name) => `Go on without ${name}`, waiveDetail: "The reason is kept for whoever reads this later.", reason: "Why not wait", reasonHint: "For example: only a typo changed", needReason: "Give a reason", yours: "Your verdict", yoursStale: "It changed since. Please look again.", say: "Anything to add", sayWhy: "Say what should change, and into what", send: "Submit", edit: "Change my verdict", keep: "Leave it", earlier: (count) => `${count} earlier rounds`,
    rounds: "Rounds of fixes", noRounds: "No fixes yet", round: (n) => `#${n}`, roundNow: (n, open) => `${open} open after round ${n}`, roundIs: (n, found, fixed, open) => `Round ${n}: ${found} found, ${fixed} fixed, ${open} open`, most: (n, all) => `${n} of ${all}`, trends: { clear: "All settled", down: "Going down", flat: "Not going down", up: "Going up" } },
  loop: { titles: { "same-failure": (count) => `The same thing failed ${count} times in a row`, "back-and-forth": (count) => `Changed back and forth ${count} times`, "no-progress": (count) => `${count} rounds without fewer problems` }, paused: "It has stopped and waits for a direction.", still: "It is still going. You can turn it another way.", evidence: "Evidence", results: { failed: "failed", passed: "worked", unclear: "unclear" }, left: (count) => `${count} left`, ways: "How to turn it", needChoice: "Choose a way first", needWords: "Write a few words first", go: "Do this", dismiss: "Not a loop, go on" },
  schedule: { title: "Schedules", create: "New schedule", none: "No schedules yet", noneDetail: "Have the messages sorted every morning, or the weekly report ready on Friday.", rule: enRule, inZone: (rule, city) => `${rule} (${city})`, recent: "Recent runs", switch: (title) => `Turn on: ${title}`, running: "Running", off: "Off", past: "Already past", nextIn: (time) => `in ${time}`, in: (time) => `in ${time}`, runNow: "Run now", runNowDetail: "The next one stays as planned", edit: "Edit", copy: "Duplicate", delete: "Delete", upcoming: "Coming up", quiet: (span) => `Nothing in the next ${span}`, andMore: (count) => `and ${count} more`,
    outcomes: { done: "worked", failed: "failed", skipped: "skipped", missed: "missed", stopped: "stopped", running: "running" }, name: "Name", nameHint: "For example: morning messages", needName: "Give it a name", prompt: "What to do then", promptHint: "Say what you want and where it should go", promptDetail: "No one will be there to ask. Name the material and what done looks like.", needPrompt: "Say what to do", when: "When", who: "Who", where: "Where", zone: "Time zone", kinds: { daily: "Daily", interval: "Repeating", monthly: "Monthly", once: "Once", event: "On an event" },
    every: "Every", minutes: "Minutes between runs", minutesUnit: "min, between", span: "Part of the day", monthDays: "Days of the month", lastDay: "Last day", timeAt: (n) => `Time ${n}`, removeTime: (time) => `Remove ${time}`, addTime: "Add a time", weekdays: "Days of the week", onlyWorkdays: "Weekdays only", everyDay: "Every day", moment: "Moment", event: "Event", often: (count) => `${count} runs a day will use a lot`, nextFew: "Next runs", here: (when) => `${when} for you`, overlap: "If the last one is still going", overlaps: { skip: "Skip this one", queue: "Wait in line", replace: "Stop it and start anew" }, missed: "If the computer was off", misses: { "run-once": "Run once when it is back", skip: "Let it go" },
    problems: { "no-time": "Add at least one time", "bad-time": "One of the times is not right", "no-day": "Choose at least one day", "too-often": "At least 5 minutes apart", backwards: "The end must come after the start", past: "That moment has passed", "bad-moment": "Choose a date and a time", "no-event": "Choose an event", never: "There is no such day. It would never run." } },
  remote: { title: "Use from another device", on: (count) => (count ? `${plural(count, "device")} connected` : "On, no device connected"), off: "Off", offDetail: "Turn it on to follow along and answer from your phone. The work stays on this computer.", devices: "Devices", own: "This one", seen: "Last here", remove: "Disconnect and forget", pair: "Add a device", pairDetail: "Open the same app on the other device and type this code.", codeIs: (code) => `Pairing code ${code}`, copyCode: "Copy code", copyLink: "Copy link", expires: (time) => `expires in ${time}`, expired: "Expired", renew: "New code", reachOf: (name) => `What ${name} can do`,
    kinds: { phone: "Phone", tablet: "Tablet", desktop: "Computer", web: "Browser", watch: "Watch" }, states: { active: "In use", idle: "Connected", offline: "Offline" }, reaches: { view: "View only", steer: "Talk and approve", full: "Everything" }, reachDetails: { view: "Progress and results", steer: "Answer, approve and give instructions", full: "Also stop, move and change settings" }, links: { online: "Connected", connecting: "Connecting", retrying: "Lost, reconnecting", offline: "Unreachable" }, attempt: (n) => `try ${n}`, again: (time) => `again in ${time}`, since: "for", queued: (count) => `${plural(count, "message")} kept here until it is back`, retryNow: "Connect now", local: "Go on here instead" },
  alerts: { title: "Notifications", all: "All", asks: "Needs you", unread: "Unread", first: "Yours to decide", rest: "The rest", none: "Nothing new", noneDetail: "Decisions, failures and finished work come here.", noneUnread: "All read", noneAsks: "Nothing to decide", snooze: "Remind me later", after: (minutes) => (minutes < 60 ? `In ${minutes} min` : minutes < 1440 ? `In ${plural(minutes / 60, "hour")}` : "This time tomorrow"), markRead: "Mark as read", markUnread: "Mark as unread", readAll: "Mark all as read", mute: (name) => `Mute “${name}”`, remove: "Remove", quietOn: "Do not disturb", quietOff: "Turn notifications back on", quieted: "Do not disturb is on. Decisions still collect here, silently.", later: (count) => `${count} more for later`, search: "Search notifications", noneFound: "Nothing found", pick: (title) => `Pick “${title}”`, picked: (count) => `${count} picked`, unpick: "Pick none", removed: (count) => `Removed ${count}`, failed: "Notifications did not load", more: "Earlier",
    kinds: { "needs-you": "Yours to decide", failed: "Failed", done: "Done", limit: "Limit", handoff: "Handoff", schedule: "Schedule", note: "Note" } },
  recovery: { kept: "kept", lost: "lost", retriesIn: (time) => `Tries again in ${time}`, tries: (done, total) => `${done} of at most ${total} tries`, hold: "Do not retry", now: "Try now", tried: "Already tried", earlier: (count) => `${count} earlier`, results: { failed: "failed", worked: "worked", running: "trying" }, ways: "What next", loses: "Loses work", needChoice: "Choose a way first", go: "Do this", raw: "Original error" },
  center: { title: "Operations", sections: "Sections", detail: "Details", closeDetail: "Close details" },
};
