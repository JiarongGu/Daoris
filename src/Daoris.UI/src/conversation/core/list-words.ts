// The words of the list's own arranging and of the details beside a conversation. What both already said stands in the shared words; a caller replaces any of these with `words`.
import type { ConversationGrouping, ConversationShow } from "./groups";

const groupings: Record<ConversationGrouping, string> = { time: "按时间", project: "按项目", role: "按角色", state: "按状态", none: "不分组" };
const shows: Record<ConversationShow, string> = { all: "全部", "needs-you": "等你决定", active: "还在做", unread: "没看过", draft: "有草稿", failed: "出错了", finished: "做完了", archived: "归档的" };

export const listZh = {
  // Looking
  view: "整理列表", viewOn: "整理列表，正在筛选", groupings, groupBy: "分组", sort: "排序", sorts: { recent: "最近动过的在前", title: "按名称" }, shows, show: "只看", projects: "项目",
  everything: "全部对话", noRole: "没有指定角色", waitingGroup: "在等别的事", idleGroup: "没在做事", reset: "看全部", without: (name: string) => `不再只看「${name}」`, nothing: "这样筛选下没有对话", nothingDetail: "去掉一两个条件再看。",
  waiting: (n: number) => n > 1 ? `${n} 个对话在等你` : "有个对话在等你", goWaiting: "去看", locate: "回到当前对话",
  glance: "眼下的对话", glances: { "needs-you": "等你", active: "在做", unread: "未读" }, onlyShow: (name: string) => `只看「${name}」`,

  // Reading
  minutes: (n: number) => `${n} 分`, showLess: "收起", foldAll: "收起全部分组", unfoldAll: "展开全部分组",
  markRead: "标为已读", markUnread: "标为未读", readAll: "全部标为已读", archiveAll: "全部归档", background: (n: number) => `后台还有 ${n} 件在跑`, archivedTag: "已归档",

  // Arranging
  openProject: "新建或打开项目", noProjects: "还没有项目", moreProjects: (n: number) => `还有 ${n} 个项目`, fewerProjects: "少显示几个项目", hollow: "还没有列在这里的对话", begin: "开始一个", newRoom: "新建房间", roomName: "房间的名字", removeRoom: "从列表拿掉",
  section: "分区", newSection: "新建分区", sectionName: "分区的名字", moveTo: "移到分区", leaveSection: "移出分区", renameSection: "改名", dissolve: "解散分区", dissolveDetail: "对话都留着，回到原来的位置", raise: "上移", lower: "下移",
  createIn: (name: string) => `在「${name}」里新建对话`, groupActions: (name: string) => `「${name}」的操作`, dropHere: "把对话拖到这里", dropPin: "放到这里置顶", dropNew: "放到这里，新建分区",
  placed: (title: string, where: string) => `「${title}」已移到${where}`, placedMany: (n: number, where: string) => `${n} 个对话已移到${where}`, reordered: (title: string, at: number, all: number) => `「${title}」现在是第 ${at} 个，共 ${all} 个`, back: "原来的位置",

  // Finding
  search: "搜索对话和项目", searching: "正在找说过的话", moreHits: (n: number) => `还有 ${n} 处`, fewerHits: "收起", hit: (who: string | undefined, text: string) => who ? `${who}：${text}` : text,

  // Details
  details: "对话详情", showDetails: "展开对话详情", hideDetails: "收起对话详情", nothingYet: "还没有动静", nothingYetDetail: "开始以后，这里会写明在哪里做、改了什么、还有什么在跑。",
  environment: "在哪里做", places: { ready: "可以用", connecting: "正在连接", lost: "连接断了", asleep: "休眠中" }, reconnect: "重新连接", copyFact: (name: string) => `复制${name}`,
  changes: "改了什么", noChanges: "还没有改动", files: (n: number) => `${n} 个文件`, changeKinds: { created: "新建", edited: "修改", deleted: "删除", moved: "移动" }, allChanges: "逐处查看", moreFiles: (n: number) => `还有 ${n} 个文件`, fewerFiles: "少显示一些",
  work: "后台", noWork: "后台没有事在做", inWork: (n: number) => `${n} 件在做`, brokenWork: (n: number) => `${n} 件出错`, doneWork: (n: number) => `${n} 件结束了`, workKinds: { agent: "帮手", program: "常开的程序", command: "命令", watch: "守着的事" },
  stopWork: (name: string) => `停下「${name}」`, restartWork: (name: string) => `重新运行「${name}」`, dismissWork: (name: string) => `从这里移走「${name}」`,
  panels: "缩小的面板", restore: (name: string) => `放大「${name}」`, shut: (name: string) => `关闭「${name}」`, minimize: "缩小", movePanels: "换个角落", moveHint: "拖到别的角落，或者按方向键",
};

export type ConversationListWords = typeof listZh;

const plural = (n: number, one: string, many = one + "s") => `${n} ${n === 1 ? one : many}`;

export const listEn: ConversationListWords = {
  view: "Arrange the list", viewOn: "Arrange the list, filtered", groupings: { time: "By time", project: "By project", role: "By role", state: "By state", none: "No groups" }, groupBy: "Group", sort: "Sort", sorts: { recent: "Latest first", title: "By name" },
  shows: { all: "Everything", "needs-you": "Needs you", active: "Under way", unread: "Unread", draft: "With a draft", failed: "Went wrong", finished: "Finished", archived: "Archived" }, show: "Show", projects: "Projects",
  everything: "All conversations", noRole: "No role", waitingGroup: "Waiting on something else", idleGroup: "At rest", reset: "Show everything", without: name => `Stop showing only “${name}”`, nothing: "Nothing fits this filter", nothingDetail: "Take a condition away and look again.",
  waiting: n => n > 1 ? `${n} conversations need you` : "A conversation needs you", goWaiting: "Go", locate: "Back to the open conversation",
  glance: "Conversations right now", glances: { "needs-you": "need you", active: "active", unread: "unread" }, onlyShow: name => `Show only “${name}”`,
  minutes: n => `${n}m`, showLess: "Show less", foldAll: "Fold all groups", unfoldAll: "Unfold all groups",
  markRead: "Mark as read", markUnread: "Mark as unread", readAll: "Mark all as read", archiveAll: "Archive all", background: n => `${n} still running in the background`, archivedTag: "Archived",
  openProject: "New or existing project", noProjects: "No projects yet", moreProjects: n => `${n} more projects`, fewerProjects: "Show fewer projects", hollow: "No conversations listed here", begin: "Begin one", newRoom: "New room", roomName: "Name of the room", removeRoom: "Take off the list",
  section: "Section", newSection: "New section", sectionName: "Name of the section", moveTo: "Move to section", leaveSection: "Take out of section", renameSection: "Rename", dissolve: "Remove section", dissolveDetail: "Its conversations stay and go back to their places", raise: "Move up", lower: "Move down",
  createIn: name => `New conversation in “${name}”`, groupActions: name => `Actions for “${name}”`, dropHere: "Drag conversations here", dropPin: "Drop here to pin", dropNew: "Drop here for a new section",
  placed: (title, where) => `“${title}” moved to ${where}`, placedMany: (n, where) => `${n} conversations moved to ${where}`, reordered: (title, at, all) => `“${title}” is now ${at} of ${all}`, back: "its own place",
  search: "Search chats and projects", searching: "Looking through what was said", moreHits: n => `${n} more`, fewerHits: "Show less", hit: (who, text) => who ? `${who}: ${text}` : text,
  details: "Conversation details", showDetails: "Show details", hideDetails: "Hide details", nothingYet: "Nothing to show yet", nothingYetDetail: "Once it starts, this says where the work runs, what it changed and what is still going.",
  environment: "Where it runs", places: { ready: "Ready", connecting: "Connecting", lost: "Connection lost", asleep: "Asleep" }, reconnect: "Reconnect", copyFact: name => `Copy ${name}`,
  changes: "Changes", noChanges: "No changes yet", files: n => plural(n, "file"), changeKinds: { created: "Created", edited: "Edited", deleted: "Deleted", moved: "Moved" }, allChanges: "Go through them", moreFiles: n => `${plural(n, "more file", "more files")}`, fewerFiles: "Show fewer",
  work: "Background", noWork: "Nothing in the background", inWork: n => `${n} running`, brokenWork: n => `${n} failed`, doneWork: n => `${n} finished`, workKinds: { agent: "Helper", program: "Running program", command: "Command", watch: "Watch" },
  stopWork: name => `Stop “${name}”`, restartWork: name => `Run “${name}” again`, dismissWork: name => `Clear “${name}”`,
  panels: "Minimised panels", restore: name => `Enlarge “${name}”`, shut: name => `Close “${name}”`, minimize: "Minimise", movePanels: "Move to another corner", moveHint: "Drag to another corner, or use the arrow keys",
};
