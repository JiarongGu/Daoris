import { Area } from "../../foundation/Input.tsx";
import type { MenuEntryList } from "../overlay/Menu.tsx";
import { useMemo, useRef, useState, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { activeTab, activateTab, closeTabs, CommandPalette, CommandProvider, createDock, cycleTab, Dock, groupOfTab, HistoryButtons, Menubar, MenubarMenu, moveTab, openTab, ShortcutDialog, ShortcutList, Sidebar, SidebarAction, SidebarItem, SidebarSection, StatusBar, StatusItem, Steps, TabStrip, TitleBar, Tree, useCommandEntries, useCommands, useConfirm, useWorkspace, Workspace, Menu, Outline, type Command, type DockState, type PaletteSource } from "../index";
import { files, useSay, wait } from "./Kit";

interface Chat { id: string; title: string; when: string; pinned?: boolean; state?: "busy" | "attention" | "failed" | "unread"; told?: string }
const first: Chat[] = [
  { id: "c1", title: "整理客户访谈，列出三条主要诉求", when: "刚刚", pinned: true, state: "busy", told: "正在处理" },
  { id: "c2", title: "第三季度改版方案的措辞", when: "14:20", pinned: true, state: "attention", told: "等你答复" },
  { id: "c3", title: "把会议录音转成纪要", when: "昨天", state: "unread", told: "有新内容" },
  { id: "c4", title: "核对预算表里的合计", when: "昨天", state: "failed", told: "没有完成" },
  { id: "c5", title: "给新同事写一份入门说明，包含账号、目录约定、常见问题与联系人", when: "周一" },
  { id: "c6", title: "翻译产品发布稿", when: "周日" },
  { id: "c7", title: "比较两份供应商报价", when: "12 月 12 日" },
];
const lines = ["先通读三份访谈的整理稿，标出客户自己说的原话。", "三位都提到了等待时间：两位说的是首次回复，一位说的是结案。", "第二场里，客服主管给了具体数字，应当单独引用。", "关于报表导出，只有一位提到，暂时放在备注里。",
  "把诉求按出现的次数排好，每条后面附上出处。", "其中一条和上季度的结论相反，需要再核对一次录音。", "初稿已经写好，放在右侧的文件里。", "如果同意这个顺序，下一步把它改写成一页纸的摘要。"];

function ChatPage({ chat, onDraft }: { chat: Chat | undefined; onDraft: (dirty: boolean) => void }) {
  const scroll = useRef<HTMLDivElement>(null), [draft, setDraft] = useState(""), parts = useMemo(() => Array.from({ length: 5 }, (_, at) => ({ id: `${chat?.id ?? "new"}-p${at}`, label: ["理解要求", "读取材料", "对照原话", "形成初稿", "下一步"][at]! })), [chat?.id]);
  return <div className="du-navigation-demo-chat">
    <div ref={scroll} className="du-navigation-demo-talk du-navigation-scroll" tabIndex={-1}>
      <h2>{chat?.title ?? "新对话"}</h2>
      {chat ? parts.map((part, at) => <section key={part.id} id={part.id}><h4>{part.label}</h4>{lines.slice(at, at + 4).map(line => <p key={line}>{line}</p>)}</section>)
        : <p>写下要做的事，或把材料拖进来。</p>}
    </div>
    {chat && <div className="du-navigation-demo-ticks"><Outline variant="ticks" items={parts} scroll={scroll} label="对话目录" /></div>}
    <Area size="sm" value={draft} minRows={2} aria-label="消息" placeholder="写一句，再把这个标签拖到另一侧：草稿、滚动和光标都会留着" onChange={next => { setDraft(next); onDraft(!!next); }} />
  </div>;
}

export function WindowPage() {
  return <CommandProvider onError={() => {}}><Window /></CommandProvider>;
}

function Window() {
  const say = useSay(), [room, setRoom] = useState<string | null>("wide");
  const [chats, setChats] = useState(first), [renaming, setRenaming] = useState<string | null>(null), [drafts, setDrafts] = useState<readonly string[]>([]), [ask, question] = useConfirm();
  const [dock, setDock] = useState<DockState>(() => createDock(["c1", "c2", "file:p1"], "c1")), [trail, setTrail] = useState<{ places: string[]; at: number }>({ places: ["c1"], at: 0 });
  const [side, setSide] = useState(true), [info, setInfo] = useState(true), [offline, setOffline] = useState(false), [keys, setKeys] = useState(false), [big, setBig] = useState(false), [tab, setTab] = useState("steps"), [open, setOpen] = useState(false);
  const made = useRef(0), now = activeTab(dock);

  const nameOf = (id: string) => id === "keys" ? "键盘快捷键" : id.startsWith("file:") ? fileName(id.slice(5)) : chats.find(chat => chat.id === id)?.title ?? "新对话";
  const visit = (next: DockState) => {
    const before = activeTab(dock), id = activeTab(next);
    setDock(next);
    if (id && id !== before) setTrail(({ places, at }) => places[at] === id ? { places, at } : { places: [...places.slice(0, at + 1), id].slice(-20), at: Math.min(at + 1, 19) });
  };
  const go = (id: string) => visit(openTab(dock, id));
  const create = () => { const id = "new" + ++made.current; setChats(all => [{ id, title: "新对话", when: "刚刚" }, ...all]); go(id); };
  const mayClose = async (ids: readonly string[]) => {
    const dirty = ids.filter(id => drafts.includes(id));
    if (!dirty.length) return true;
    const yes = await ask({ title: "放弃还没发出的草稿？", description: `「${nameOf(dirty[0]!)}」里写了内容。关闭后草稿不会保留。`, confirmLabel: "放弃并关闭", cancelLabel: "继续编辑", tone: "danger" });
    if (yes) setDrafts(all => all.filter(id => !dirty.includes(id)));
    return yes;
  };
  const drop = (id: string) => { setChats(all => all.filter(chat => chat.id !== id)); setDock(state => closeTabs(state, [id])); };
  const shut = async () => { if (now && await mayClose([now])) visit(closeTabs(dock, [now])); };
  const theme = () => { const root = document.documentElement; root.dataset.theme = root.dataset.theme === "dark" ? "light" : "dark"; };
  const lone = !now || (groupOfTab(dock, now)?.tabs.length ?? 0) < 2 ? "这一组只有一个标签" : false;

  useCommands([
    { id: "chat.new", title: "新建对话", group: "对话", icon: "plus", shortcut: "Mod+Shift+O", keywords: ["new chat"], run: create },
    { id: "chat.rename", title: "重命名当前对话", group: "对话", icon: "edit", disabled: !chats.some(chat => chat.id === now) && "当前标签不是对话", run: () => { setSide(true); setRenaming(now); } },
    { id: "chat.share", title: "导出对话", group: "对话", icon: "external", description: "写成 Markdown", run: async () => { say("正在导出…"); await wait(1400); say("已导出（示例，没有写文件）"); } },
    { id: "chat.move", title: "移到项目", group: "对话", icon: "folder", placeholder: "移到哪个项目", children: ["客户访谈", "改版方案", "日常事务"].map(name => ({ id: "to." + name, title: name, icon: "folder", run: () => say(`已移到「${name}」`) })) },
    { id: "tab.close", title: "关闭标签", group: "窗口", shortcut: "Alt+W", disabled: !now, run: shut },
    { id: "tab.split", title: "向右拆分", group: "窗口", icon: "columns", shortcut: "Mod+\\", disabled: lone, run: () => { if (now) visit(moveTab(dock, now, { group: dock.focused, edge: "right" })); } },
    { id: "tab.down", title: "向下拆分", group: "窗口", icon: "rows", shortcut: "Mod+M D", disabled: lone, run: () => { if (now) visit(moveTab(dock, now, { group: dock.focused, edge: "bottom" })); } },
    { id: "tab.next", title: "下一个标签", group: "窗口", shortcut: "Alt+PageDown", run: () => visit(cycleTab(dock, 1)) },
    { id: "view.side", title: "显示侧栏", group: "视图", icon: "panelLeft", shortcut: "Mod+B", checked: side, run: () => setSide(!side) },
    { id: "view.info", title: "显示详情栏", group: "视图", icon: "panelRight", shortcut: "Mod+Alt+B", checked: info, run: () => setInfo(!info) },
    { id: "view.theme", title: "切换深色与浅色", group: "视图", icon: "moon", shortcut: "Mod+M T", keywords: ["dark", "light", "主题", "外观"], run: theme },
    { id: "view.offline", title: "模拟断线提示", group: "视图", icon: "warning", checked: offline, run: () => setOffline(!offline) },
    { id: "help.keys", title: "键盘快捷键", group: "帮助", icon: "keyboard", shortcut: "Mod+/", run: () => setKeys(true) },
    { id: "help.keysTab", title: "在标签页里打开快捷键设置", group: "帮助", icon: "settings", run: () => go("keys") },
  ]);
  const windowMenu = useCommandEntries(["tab.split", "tab.down", "-", "tab.next", "tab.close"]), viewMenu = useCommandEntries(["view.side", "view.info", "-", "view.theme", "view.offline"]);
  const chatMenu = useCommandEntries(["chat.new", "-", "chat.rename", "chat.share"]), helpMenu = useCommandEntries(["help.keys", "help.keysTab"]);
  const sources = useMemo<PaletteSource[]>(() => [
    { id: "chats", label: "对话", prefix: "@", delay: 0, search: query => { const words = query.toLowerCase(); return chats.filter(chat => chat.title.toLowerCase().includes(words)).slice(0, 6).map<Command>(chat => ({ id: chat.id, title: chat.title, icon: "chat", meta: chat.when, aside: "在右侧打开",
      run: ({ aside }) => setDock(state => { const next = openTab(state, chat.id); return aside ? moveTab(next, chat.id, { group: next.focused, edge: "right" }) : next; }) })); } },
    { id: "web", label: "全文（慢，偶尔失败）", search: async (query, signal) => {
      await wait(700, signal);
      if (query.includes("失败")) throw new Error("全文索引暂时连不上");
      return lines.filter(line => line.includes(query)).slice(0, 4).map((line, at) => ({ id: "line" + at, title: line, icon: "search", run: () => setDock(state => activateTab(openTab(state, "c1"), "c1")) }));
    } },
  ], [chats]);

  const menus = [
    { id: "chat", label: "对话", letter: "C", entries: chatMenu },
    { id: "view", label: "视图", letter: "V", entries: viewMenu },
    { id: "window", label: "窗口", letter: "N", entries: windowMenu },
    { id: "help", label: "帮助", letter: "H", entries: helpMenu },
  ];
  const itemMenu = (chat: Chat): MenuEntryList => [
    { id: "pin", label: chat.pinned ? "取消固定" : "固定", icon: "pin", onSelect: () => setChats(all => all.map(other => other.id === chat.id ? { ...other, pinned: !other.pinned } : other)) },
    { id: "rename", label: "重命名", icon: "edit", shortcut: "F2", onSelect: () => setRenaming(chat.id) },
    { id: "move", label: "移到项目", icon: "folder", entries: ["客户访谈", "改版方案"].map(name => ({ id: name, label: name, onSelect: () => say(`已移到「${name}」`) })) },
    { type: "separator" },
    { id: "archive", label: "归档", icon: "archive", onSelect: () => { drop(chat.id); say("已归档"); } },
    { id: "delete", label: "删除", icon: "trash", danger: true, onSelect: () => void ask({ title: "删除这段对话？", description: `「${chat.title}」和其中的附件会一起删除，不能恢复。`, confirmLabel: "删除", tone: "danger", onConfirm: async () => { await wait(900); if (chat.id === "c4") throw new Error("对话还在运行，没有删除。先停止它再试。"); } }).then(yes => { if (yes) { drop(chat.id); say("已删除"); } }) },
  ];
  const row = (chat: Chat) => <SidebarItem key={chat.id} label={chat.title} icon="chat" meta={chat.when} state={chat.state} stateLabel={chat.told} current={now === chat.id} menu={() => itemMenu(chat)} onSelect={() => go(chat.id)}
    renaming={renaming === chat.id} onRenameStart={() => setRenaming(chat.id)} onRenameEnd={() => setRenaming(null)} onRename={title => setChats(all => all.map(other => other.id === chat.id ? { ...other, title } : other))}
    checkName={name => chats.some(other => other.id !== chat.id && other.title === name) ? "已经有同名的对话" : null} />;

  const sidebar = <Sidebar label="对话与项目" header={<SidebarAction icon="plus" label="新建对话" shortcut="Mod+Shift+O" onSelect={create} />}
    footer={<Menu side="top" matchWidth label="账户" trigger={<button type="button" className="du-navigation-demo-account"><span>周</span><b>周宁</b><Icon name="chevronUpDown" /></button>}
      entries={[{ type: "label", label: "本机工作区" }, { id: "set", label: "设置", icon: "settings", onSelect: () => go("keys") }, { type: "separator" }, { id: "out", label: "退出登录", onSelect: () => say("示例没有账号可退出") }]} />}>
    <SidebarSection label="固定" collapsible>{chats.filter(chat => chat.pinned).map(row)}</SidebarSection>
    <SidebarSection label="项目" collapsible actions={<IconButton size="sm" icon="plus" label="新建项目" onClick={() => say("新建项目")} />}>
      <SidebarItem label="客户访谈" icon="folder" defaultOpen><SidebarItem label="整理稿.md" icon="file" current={now === "file:n1"} onSelect={() => go("file:n1")} /><SidebarItem label="要点摘录.md" icon="file" current={now === "file:n2"} onSelect={() => go("file:n2")} /></SidebarItem>
      <SidebarItem label="改版方案" icon="folder"><SidebarItem label="第三季度改版方案.docx" icon="file" current={now === "file:p1"} onSelect={() => go("file:p1")} /></SidebarItem>
    </SidebarSection>
    <SidebarSection label="最近" collapsible count={chats.filter(chat => !chat.pinned).length}>{chats.filter(chat => !chat.pinned).map(row)}</SidebarSection>
  </Sidebar>;

  const page = (id: string): ReactNode => id === "keys" ? <div className="du-navigation-scroll du-navigation-demo-page"><ShortcutList /></div>
    : id.startsWith("file:") ? <div className="du-navigation-scroll du-navigation-demo-page du-navigation-demo-paper"><h2>{nameOf(id)}</h2>{[...lines, ...lines].map((line, at) => <p key={at}>{line}</p>)}</div>
      : <ChatPage chat={id.startsWith("new") ? undefined : first.find(chat => chat.id === id)} onDraft={dirty => setDrafts(all => dirty ? all.includes(id) ? all : [...all, id] : all.filter(other => other !== id))} />;

  return <>
    <div className="du-navigation-demo-bar"><TabStrip variant="segment" size="sm" label="窗口宽度" value={room} onChange={setRoom} items={[{ id: "wide", label: "宽窗口" }, { id: "middle", label: "860" }, { id: "narrow", label: "420" }]} />
      <span>窄到放不下时，侧栏与详情栏改为盖在上面。F6 在各区之间走，Ctrl K 打开命令面板。</span></div>
    <div className="du-navigation-demo-window" data-room={room} data-big={big ? "" : undefined}>
      <Workspace sidebarOpen={side} onSidebarOpenChange={setSide} inspectorOpen={info} onInspectorOpenChange={setInfo} rail={52} sidebarRoom={{ default: 252, min: 204, max: 380 }} inspectorRoom={{ default: 260, min: 220, max: 420 }}
        titleBar={<TitleBar platform="windows" maximized={big} onMinimize={() => say("最小化")} onMaximize={() => setBig(!big)} onClose={() => say("关闭窗口")}
          start={<><SideButton /><HistoryButtons places={trail.places.map(id => ({ id, label: nameOf(id) }))} index={trail.at} onNavigate={at => { const id = trail.places[at]; if (!id) return; setTrail({ ...trail, at }); setDock(openTab(dock, id)); }} />
            <span className="du-navigation-demo-menus"><Menubar label="窗口菜单" size="sm">
              {menus.map(menu => <MenubarMenu key={menu.id} label={menu.label} letter={menu.letter} entries={menu.entries} />)}
            </Menubar></span>
            <span className="du-navigation-demo-compact"><Menu label="窗口菜单" entries={menus.map(({ id, label, entries }) => ({ id, label, entries }))} trigger={<IconButton size="sm" icon="menu" label="窗口菜单" />} /></span>
          </>}
          center={<button type="button" className="du-navigation-demo-search" aria-label="搜索或执行" onClick={() => setOpen(true)}><Icon name="search" /><span>搜索或执行</span><kbd>Ctrl K</kbd></button>}
          end={<InfoButton />} />}
        banner={offline && <div className="du-navigation-demo-offline" role="status"><Icon name="warning" />与服务的连接断开，正在重试。已写的内容留在本机。<button type="button" onClick={() => setOffline(false)}>知道了</button></div>}
        sidebar={sidebar}
        inspector={<div className="du-navigation-demo-info"><TabStrip variant="soft" size="sm" label="详情" value={tab} onChange={setTab} items={[{ id: "steps", label: "进度" }, { id: "files", label: "文件", badge: 6 }]} />
          {tab === "steps" ? <Steps label="任务进度" orientation="vertical" size="sm" current="write" items={[{ id: "read", label: "读取材料", description: "3 份访谈" }, { id: "mark", label: "标出原话", description: "17 处" }, { id: "write", label: "撰写初稿", busy: true, description: "约剩两段" }, { id: "check", label: "核对引用", optional: "可跳过" }]} />
            : <div className="du-navigation-demo-fill"><Tree label="项目文件" size="sm" nodes={files} defaultOpen={["interview", "remote"]} onOpen={node => go("file:" + node.id)} loadChildren={async (node, signal) => { await wait(800, signal); if (node.id === "broken") throw new Error("服务器没有回应"); return [{ id: node.id + "-1", label: "共享资料.pdf", icon: "file" }]; }} /></div>}</div>}
        statusBar={<StatusBar start={<><StatusItem icon="folder" title="当前项目">客户访谈</StatusItem><StatusItem icon={offline ? "cloudOff" : "cloud"} tone={offline ? "danger" : "neutral"} onClick={() => setOffline(!offline)}>{offline ? "未连接" : "已连接"}</StatusItem></>}
          end={<><StatusItem tone="accent">1 项等你答复</StatusItem><StatusItem icon="keyboard" onClick={() => setKeys(true)}>快捷键</StatusItem></>} />}>
        <Dock label="打开的内容" state={dock} onStateChange={visit} render={page} beforeClose={mayClose} onAdd={() => create()} empty={<div className="du-navigation-demo-none"><p>没有打开的内容</p><Button size="sm" variant="solid" icon="plus" onClick={create}>新建对话</Button></div>}
          tab={id => { const chat = chats.find(chat => chat.id === id); return { label: nameOf(id), title: nameOf(id), icon: id === "keys" ? "keyboard" : id.startsWith("file:") ? "file" : "chat", busy: chat?.state === "busy", dirty: drafts.includes(id) }; }} />
      </Workspace>
    </div>
    <CommandPalette open={open} onOpenChange={setOpen} sources={sources} fallback={query => ({ id: "ask", title: `用「${query}」新建对话`, icon: "sparkle", run: create })} />
    <ShortcutDialog open={keys} onOpenChange={setKeys} />
    {question}
  </>;
}

const fileName = (id: string) => ({ n1: "整理稿.md", n2: "要点摘录.md", p1: "第三季度改版方案.docx", p2: "预算与排期.xlsx" })[id] ?? "文件";
function SideButton() {
  const view = useWorkspace();
  return <IconButton size="sm" icon="panelLeft" label={view?.sidebar.open ? "收起侧栏" : "展开侧栏"} onClick={() => view?.sidebar.toggle()} shortcut="Mod+B" hintSide="bottom" />;
}
function InfoButton() {
  const view = useWorkspace();
  return <IconButton size="sm" icon="panelRight" label={view?.inspector.open ? "收起详情" : "展开详情"} onClick={() => view?.inspector.toggle()} shortcut="Mod+Alt+B" hintSide="bottom" />;
}
