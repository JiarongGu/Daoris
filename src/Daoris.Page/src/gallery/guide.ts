// What each sample is, in the words of someone looking for it. `frames.ts` holds the ids; a state nobody has described yet still appears, by its id.
import { chapters, states } from "./frames.ts";

export type Said = { zh: string; en: string };
export type State = { id: string; title: Said; note?: Said };
export type Group = { key: string; title: Said; note?: Said; states: State[] };

const say = (zh: string, en: string): Said => ({ zh, en });
const state = (id: string, zh: string, en: string, note?: Said): State => ({ id, title: say(zh, en), note });

const told: Group[] = [
  { key: "market", title: say("一件事从头到尾", "One piece of work, start to end"),
    note: say("南湾社区要办一场冬集。人物、材料和结果都是写好的样例，没有智能体真的运行过。",
      "A neighbourhood plans a winter market. The people, files and results are written for this sample. No agent ran."), states: [
      state("market-start", "交代一件事", "Say what you want",
        say("话和三份附件已经填好。在窗口里按发送，或者按「下一步」。", "The words and three files are filled in. Press Send in the window, or Next.")),
      state("market-work", "分头去做", "The work is shared out",
        say("统筹读完附件，把摊位和预算分了出去。看对话里分出去的两件事，再按「下一步」。", "The lead read the files and handed out two parts. Read about both in the conversation, then press Next.")),
      state("market-question", "有事问你", "A question for you",
        say("鱼丸摊要用明火，场地不允许。在窗口里改改回答，按「发送」。", "One stall needs a flame and the venue forbids it. Edit the answer in the window and press Send.")),
      state("market-writing", "换个模型接着写", "Go on with another model",
        say("两个子任务都回来了，统筹在写通知。点模型名字旁边的「换模型」，看清接下来是谁，再让它接着写。", "Both parts are back and the lead is writing. Press Change model beside the model’s name, see who comes next, and let it go on.")),
      state("market-handover", "另一家接着写", "Another maker carries on",
        say("Meadow 接手后没有从头再来。看完按「下一步」。", "Meadow took over without starting again. Press Next when you have read it.")),
      state("market-review", "核对出一处错", "A reader finds a mistake",
        say("第三家对着附件核对，发现进场时间写早了。修改意见已填在下方，按「发送」。", "A third maker read it against the files and found the wrong entry time. The change is filled in below. Press Send.")),
      state("market-changed", "旧版还在，新版没来", "The old notice, before the new one",
        say("要求已经改了。旧通知还能读、能下载，但处处写明它是改之前的。看完按「下一步」。", "The request has changed. The old notice can still be read and downloaded, and every place says it is from before. Press Next.")),
      state("market-result", "结果回来了", "The result is back",
        say("改过、核对过的通知，可以读、可以下载，也能顺着对话看是谁做的。", "The corrected and checked notice. Read it, download it, or follow the conversation to who did what.")),
    ] },
  { key: "kit", title: say("组件", "Components"), states: [
    state("kit-controls", "按钮和开关", "Buttons and switches"),
    state("kit-fields", "输入", "Fields"),
    state("kit-floating", "菜单和浮层", "Menus and layers"),
    state("kit-lists", "列表", "Lists"),
    state("kit-states", "提示、空白和加载", "Notices, empty and loading"),
    state("kit-charts", "图表", "Charts"),
    state("kit-models", "三百多个模型", "Hundreds of models"),
  ] },
  { key: "home", title: say("主页和新任务", "Home and new work"), states: [
    state("home", "主页", "Home", say("有一项授权在等你。", "One permission waits for you.")),
    state("start", "和谁聊", "Who to talk to", say("发送左边那一枚打开完整的名单，伙伴和角色都在里面，可以搜索。", "The button beside Send opens the whole list of companions and roles, with a search.")),
    state("start-one", "和一位伙伴聊", "One companion"),
    state("start-checked", "交给一位，另一位核对", "One does it and another checks"),
    state("start-several", "几位一起聊", "Several at once"),
    state("start-list", "选人的名单", "The list to choose from", say("点名字是只和这一位，点 ＋ 是几位一起。", "Choose a name to talk to them alone, or + to ask several.")),
    state("start-roles", "各位以什么角色来", "What each comes as"),
    state("start-options", "任务选项", "Task options", say("标题写在这里，按回车就回来。不写就用任务内容。", "The title is given here, and Enter leads back. Without one the task’s own words are used.")),
    state("start-along", "从会话里带出来的伙伴", "Somebody taken along from a conversation", say("人和习惯跟着来了，项目没有。输入框下面留着回到原会话的路。", "They and their habits came along, and the project did not. Under the box is the way back to the conversation.")),
    state("empty", "第一次打开", "First use", say("还没有任何任务和会话。", "No tasks or conversations yet.")),
    state("sign-in", "账号需要登录", "An account needs signing in"),
    state("results", "进行中和已完成", "Under way and finished"),
    state("sessions", "几个会话", "Several conversations"),
    state("search", "搜索一切", "Search everything"),
    state("navigation", "左栏：置顶、未读、归档", "The list: pinned, unread, archived", say("按 Ctrl+K 搜索。左栏每一项都有自己的菜单。", "Press Ctrl+K to search. Each entry of the list has its own menu.")),
    state("task-open", "给仓库开任务", "Open work in a repository"),
    state("preview", "预览角色", "Preview a role"),
    state("missing", "角色缺少配置", "A role that lacks a setting"),
    state("meadow-preview", "预览另一家的角色", "Preview another maker’s role"),
    state("meadow-incomplete", "另一家缺少环境变量", "Another maker lacks a variable"),
  ] },
  { key: "task", title: say("任务和交付", "Tasks and delivery"), states: [
    state("task", "一项任务和它的子任务", "A task and its parts"),
    state("task-ask", "任务里有事问你", "A question inside a task"),
    state("task-decide", "等你决定", "Waiting for your decision"),
    state("task-result", "结果回来了", "The result is back"),
    state("task-part", "一个子任务", "One part of a task"),
    state("task-split", "分派任务", "Assign work"),
    state("task-steer", "改变方向", "Change direction"),
    state("task-checks", "检查没有通过", "A check failed", say("输出按原样保留。", "The output is kept as it was.")),
    state("task-timeline", "任务记录", "The task’s record"),
    state("task-landing", "已经合入", "Landed work"),
    state("dependencies", "仓库之间的依赖", "Dependencies between repositories"),
  ] },
  { key: "session", title: say("会话", "Conversations"), states: [
    state("direction", "换个模型走新方向", "A new direction on another model"),
    state("direction-accounts", "两个账号能做的不同", "Two accounts that can do different things"),
    state("direction-unreported", "没有报告能调到多深", "A model that told nothing of its effort"),
    state("session", "一次会话", "A conversation"),
    state("conversation", "任务里的会话", "A conversation inside a task"),
    state("handed-out", "分给几个项目去做", "Work given to other projects",
      say("一段不属于任何项目的对话，把四件事交给了别处。一件回来了，一件在等你，一件停在用量上限，一件没做成。", "A conversation that belongs to no project gave four things away. One is back, one waits for you, one stands at a limit and one was not done.")),
    state("asked", "伙伴之间互相问", "Companions asking one another",
      say("你只对 Wren 说了一次。它问了谁、追问了什么、哪一件还没有人接，都在这里；另一位又去问了别人，那边在等你。", "You spoke to Wren once. Whom it asked, what it asked on and what nobody has taken yet all stand here. One of them asked somebody else in turn, who waits for you.")),
    state("asked-there", "被问到的那一边", "Where a question came in", say("另一个项目里的会话接到两次提问，每一次都写着是谁问的，也能回到提问的地方。", "A conversation in another project took two questions. Each says who asked, and leads back to where it was asked.")),
    state("companion", "和一位伙伴的会话", "A conversation with one companion"),
    state("along", "单独和这位伙伴聊", "Going on with this one alone", say("标题右边的「更多」里，一步就能另开一段只有两个人的会话。", "One press in the menu beside the title opens a conversation of your own.")),
    state("relay", "同一位伙伴换个模型", "The same companion, another model", say("窗口里写着接下来问谁、什么跟着走、以前换过几次。按「换模型接着做」，看对话怎样写它在等谁。", "The window says who is asked next, what goes along and what changed before. Press Go on with another model and see whom the conversation says it waits for.")),
    state("relay-waiting", "正在等下一个模型接手", "Waiting for the next model", say("还没接手时，标题下和对话里都写着等谁。上一次没接成的，写明是谁没接、谁接着做。", "Until it takes over, the line under the title and the conversation both say who is awaited. The one before did not take it, and the card says who went on.")),
    state("switch", "就地换模型和推理强度", "Another model or effort, where you are",
      say("输入框下面写着正在用的模型和强度，点哪一枚就换哪一样。换模型的单子里还能选账号，也能按角色的次序换。", "The model at work and its effort stand under the box. Press either to change it. The list of models also has the accounts, and leads to the role’s own order.")),
    state("switch-models", "从单子里换一个", "Picking another from the list", say("和别处选模型是同一张单子。下沿写着什么时候换上，右边最下面能改按角色的次序换。", "The same list as everywhere else. Its foot says when the change comes, and the last line beside it leads to the role’s own order.")),
    state("switch-tuning", "只改推理强度，排在消息后面", "Only the effort, after the queue", say("模型不变，只说强度什么时候改、在那之前用哪一档。有排队的消息就先答它们，所以不给“停下”。", "The model stays, so the line tells only when the effort changes and which level answers until then. Queued messages go first, so it offers no stop.")),
    state("switch-tuned", "改过以后，实际用的是哪一档", "After it was changed, and what really ran", say("换模型是一张接手的卡，写着读入了多少对话；改强度只是一行，写着接着原来的会话还是重新读了一遍。最后一条实际用的和选的不同，那一轮和下面的按钮都标出来。", "Another model is a card that says how much it was given. An effort is one line that says whether the conversation was read again. The last reply ran at another level than the one chosen, and both the turn and the control below say so.")),
    state("switch-waiting", "它在做事时先选好", "Picked while it works", say("选好的要等这一轮做完，等的是什么写在输入框上面。可以收回，也可以停下来立即换。", "What was picked waits for the turn, and a line over the box says so. Take it back, or stop and change now.")),
    state("switch-refused", "选的模型接不了", "The one picked cannot take over", say("没换成，仍由原来的继续，原因写在输入框上面。", "Nothing changed. The one at work goes on, and the reason stands over the box.")),
    state("switch-program", "不报模型的程序", "A program that names no model", say("这台电脑上没有 Codex，正在用的是一个不报模型的程序。它照样写在下面，也能换成别的。", "No Codex on this computer, and the program at work names no model. It is told all the same, and others can take over.")),
    state("switch-unread", "账号还没读过", "Accounts nobody has read", say("第一次打开单子时才去读账号，读到以前写明正在读。", "The accounts are read when a list is first opened, and until then it says so.")),
    state("keep", "把只有角色的智能体留下来", "Keeping an agent that was only a role", say("起个名字，写几句习惯。这里学到的做法可以挑着加，也可以请人从这段对话里起草。", "Give a name and a few habits. Add what was learned here, or have a draft written from the conversation.")),
    state("return-line", "重开后回到读的那一行", "Back at the line after a restart", say("这段对话有几十条，上次读到一半就关了窗。打开还在那一行，下面的内容往下翻就有。", "This conversation is long, and the window was closed half way through it. It opens at that line, with the rest below.")),
    state("return-taken", "工作已经由别人接着做", "The work went on with another", say("这段旧对话写明现在是谁在做，一步就到。", "The old conversation says who has the work now, one press away.")),
    state("return-unsent", "别处还有没发出的话", "Unsent words elsewhere", say("分派写到一半，子任务里也留着一句话。输入框上面只有一行，点一下接着写。", "Work half handed out, and a line left in one of its parts. One line over the box leads back to each.")),
    state("welcome", "新来的伙伴，看到没做完的", "Somebody new, and what was left",
      say("旁边列着停下来的工作，有人在做的不在里面。按钮打开后选以什么角色接着做，进度、改口和交回的地方都不变。", "Beside the talk stands the work that nobody goes on with. Its button asks in which role this companion takes it, and the progress, the changes and where the result goes stay.")),
    state("welcome-ways", "接着做之前，看清角色和模型", "The role and the model, before it is given", say("先列伙伴在这里的角色，再列任务原来的角色，各写着用哪个模型。", "What they are here comes first, then the role the task has, each with the model it runs on.")),
    state("welcome-give", "在任务页换人接着做", "Giving a task to someone else", say("选一位伙伴，写明谁会停下、什么会留着、会换成哪个模型。原来的角色一步就能保留。", "Pick somebody. The form says who stops, what stays and which model it goes on with. The role the task has is one press away.")),
    state("welcome-ask", "伙伴自己想接手，先问你", "A companion asks to take it on", say("批准前写的是哪件事，不是一个编号。", "The card names the work, and not its number.")),
    state("welcome-card", "伙伴的卡片上也有", "The same on a companion's card", say("给了项目以后，那里停着的工作就在这一行下面。", "Once they have a project, what stands still there is under its line.")),
    state("circle", "几位伙伴在同一次聊天里", "Several companions in one chat",
      say("同一句话三位都听到了。一位答完又被追问，一位答得晚，标着答的是哪一句，还有一位正在说。", "All three were asked the same thing. One answered and was asked on, one answers late and shows which words it is to, and one is still writing.")),
    state("circle-absent", "开了群，有人没进来", "A new chat somebody could not join",
      say("聊天已经建好，Wren 也答了。轮到 Moss 时文件夹打不开，原因写在输入框上面，原话和文件还在。再发一次只请 Moss，之后的话又是说给大家的。", "The chat is there and Wren has answered. The folder did not open for Moss, which stands over the box, and the words and the file are still in it. Sent again they ask Moss alone, and what comes after is for everyone.")),
    state("learned", "聊天里各自学到的", "What each of a chat took from it",
      say("听了 Moss 的一句话，Wren 换了想法。那句话、是谁说的、后来又怎么改的，都在这里，也只跟着 Wren。", "Something Moss said changed Wren’s mind. The words, whose they are and how Wren put it since are all here, and go with Wren alone.")),
    state("regulars", "项目的常用伙伴", "Whom a project usually works with",
      say("右边是常在这个项目的伙伴和各自做什么。可以分一部分工作给其中一位，也可以请进这次聊天。", "Beside the chat are those usual in this project and what each is there for. Give one a part of the work, or ask them into the chat.")),
    state("reading", "长回答和工作过程", "A long answer and the work behind it"),
    state("find", "在会话里查找", "Find in a conversation"),
    state("context", "它知道什么", "What the agent was given"),
    state("turns", "几轮往来", "Several turns"),
    state("stream", "正在输出", "Text arriving"),
    state("queued", "消息在排队", "Messages waiting"),
    state("history", "很长的会话", "A long conversation", say("从最新处打开。往上翻，更早的内容会接上来。", "It opens at the latest line. Scroll up and the earlier lines follow.")),
    state("hand-over", "转交给另一家", "Handed to another maker"),
    state("evidence", "会话依据", "The evidence behind a session"),
    state("refused", "消息没有送出", "A message was refused"),
    state("retry", "回执丢失后重试", "Retry after a lost reply"),
    state("exit", "正在退出", "Ending"),
    state("stopped", "已停止", "Stopped"),
  ] },
  { key: "ask", title: say("授权和交回", "Permissions and hand-back"), states: [
    state("ask", "请求授权", "Asking for permission"),
    state("pending", "答复待确认", "An answer not yet confirmed"),
    state("receipt", "已允许", "Allowed"),
    state("denied", "已拒绝", "Refused"),
    state("reduced", "范围收窄", "Allowed for less"),
    state("late", "答复晚到", "A late answer"),
    state("expired", "请求已过期", "An expired request"),
    state("hand-back", "交回结果前询问", "Asking before a hand-back"),
    state("hand-back-allowed", "允许交回", "Hand-back allowed"),
    state("hand-back-refused", "退回再改", "Hand-back refused"),
  ] },
  { key: "limit", title: say("用量、机器和恢复", "Limits, machine and recovery"), states: [
    state("limit", "达到用量上限", "A usage limit"),
    state("probe", "不知何时恢复", "A limit with no known reset"),
    state("usage", "用量和费用", "Usage and cost"),
    state("machine", "这台电脑", "This computer"),
    state("replay", "正在读取记录", "Reading the record"),
    state("approval-replay", "读取记录时有授权", "A permission during the reading"),
    state("restart", "重启后恢复", "After a restart"),
  ] },
  { key: "inspect", title: say("检视面板", "The inspection pane"), states: [
    state("inspect-file", "文件", "Files"),
    state("inspect-changes", "更改", "Changes"),
    state("inspect-preview", "预览文档", "A document preview"),
    state("inspect-plan", "计划", "The plan"),
    state("inspect-artifacts", "产物", "What it produced"),
    state("inspect-materials", "交给它的文件", "Files handed over"),
    state("inspect-terminal", "终端", "The terminal"),
    state("inspect-changed", "文件已变动", "A file that moved on"),
  ] },
  { key: "settings", title: say("设置和账号", "Settings and accounts"), states: [
    state("settings", "常规", "General"),
    state("settings-back", "从对话进来，再回去", "In from a conversation, and back"),
    state("settings-empty", "还没有账号", "No account yet"),
    state("settings-accounts", "账号", "Accounts"),
    state("settings-account", "添加第二个账号", "Adding a second account"),
    state("settings-sign-in", "登录账号的每一步", "Each step of signing in"),
    state("account-menu", "账号菜单", "The account menu"),
    state("settings-companions", "伙伴", "Companions"),
    state("settings-companion", "给伙伴配头像", "A companion's picture"),
    state("settings-posts", "一位伙伴在哪些项目任职", "Where a companion works"),
    state("settings-roles", "角色", "Roles"),
    state("settings-role", "一个角色由谁担任", "Who takes a role"),
    state("settings-handing", "角色可以把任务交给谁", "Whom a role gives work to"),
    state("settings-models", "从几百个模型里选", "Choosing among hundreds of models"),
    state("settings-project", "一个项目的常用伙伴和角色", "A project's companions and roles"),
    state("settings-permissions", "权限", "Permissions"),
    state("settings-extensions", "扩展", "Extensions"),
    state("settings-grants", "已给出的授权", "Standing approvals"),
    state("settings-history", "授权记录", "Permission history"),
    state("settings-all", "全部设置", "All settings"),
    state("settings-conflict", "别处先保存了", "Saved elsewhere first"),
    state("settings-rejected", "设置文件有误", "A settings file with a mistake"),
  ] },
];

const named = new Set(told.flatMap(group => group.states.map(item => item.id)));
const rest = states.filter(id => !named.has(id));

/// Every state of the gallery, in the order a person would look through it.
export const guide: Group[] = rest.length ? [...told, { key: "rest", title: say("其他", "Others"), states: rest.map(id => state(id, id, id)) }] : told;

export const find = (id: string): { group: Group; state: State } | undefined => {
  for (const group of guide) for (const state of group.states) if (state.id === id) return { group, state };
};

/// The state before or after this one. The story ends at its own last step; everything else reads on into the next group.
export function beside(id: string, step: -1 | 1): string | undefined {
  const all = chapters.includes(id) ? chapters : guide.flatMap(group => group.states.map(item => item.id));
  return all[all.indexOf(id) + step];
}

/// The groups with only the states that match every word typed, by their titles, notes and ids in either language.
export function matching(query: string): Group[] {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  if (!words.length) return guide;
  return guide.flatMap(group => {
    const states = group.states.filter(({ id, title, note }) => {
      const text = [id, title.zh, title.en, note?.zh, note?.en, group.title.zh, group.title.en].join(" ").toLowerCase();
      return words.every(word => text.includes(word));
    });
    return states.length ? [{ ...group, states }] : [];
  });
}
