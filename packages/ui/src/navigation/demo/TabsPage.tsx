import { Input } from "../../foundation/Input.tsx";
import { useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Split, SplitPanel, TabList, TabPanel, Tabs, TabStrip, Toolbar, type SplitHandle, type TabItem } from "../index";
import { Board, Frame, Line, Piece, useSay } from "./Kit";

const parts: TabItem[] = [{ id: "all", label: "全部", badge: 24 }, { id: "mine", label: "我负责的", badge: 5 }, { id: "wait", label: "等我答复" }, { id: "done", label: "已完成" }, { id: "gone", label: "已归档", disabled: true }];
const papers: TabItem[] = ["改版方案.docx", "预算与排期.xlsx", "访谈整理稿.md", "要点摘录.md", "会议纪要.md", "供应商报价对比.pdf", "发布稿_第二版.md", "入门说明.md"].map((label, at) => ({ id: "d" + at, label, icon: "file", dirty: at === 2, busy: at === 4, closable: at === 0 ? false : undefined }));

export function TabsPage() {
  const say = useSay(), [open, setOpen] = useState(papers), [on, setOn] = useState<string | null>("d1"), [look, setLook] = useState<string | null>("day"), [bold, setBold] = useState<string[]>(["bold"]), split = useRef<SplitHandle>(null), made = useRef(0);
  const flip = (id: string) => setBold(all => all.includes(id) ? all.filter(other => other !== id) : [...all, id]);
  return <Board>
    <Piece title="页内标签" note="方向键切换，禁用项跳过。选中变粗时宽度不变，旁边的标签不会挪动。">
      <Tabs defaultValue="all"><TabList label="任务范围" items={parts} />
        {parts.map(part => <TabPanel key={part.id} id={part.id} keep><div className="du-navigation-demo-pad">{part.label}的内容。<label>切走再回来，写的字还在：<Input size="sm" placeholder="写点什么" /></label></div></TabPanel>)}</Tabs>
      <Tabs defaultValue="mine" activation="manual"><TabList variant="soft" label="手动切换" items={parts} /></Tabs>
      <p className="du-navigation-demo-small">上面这一排是手动切换：方向键只移动焦点，回车才切换。</p>
    </Piece>
    <Piece title="分段与竖排" note="二到五个同类选项用分段。设置类页面可以竖排。">
      <Line><TabStrip variant="segment" label="视图" value={look} onChange={setLook} items={[{ id: "day", label: "日" }, { id: "week", label: "周" }, { id: "month", label: "月" }]} />
        <TabStrip variant="segment" size="sm" label="小号视图" value={look} onChange={setLook} items={[{ id: "day", label: "日" }, { id: "week", label: "周" }, { id: "month", label: "月" }]} /></Line>
      <TabStrip variant="segment" stretch label="撑满的视图" value={look} onChange={setLook} items={[{ id: "day", label: "日程", icon: "clock" }, { id: "week", label: "一周" }, { id: "month", label: "整月" }]} />
      <Tabs orientation="vertical" defaultValue="general"><TabList label="设置" items={[{ id: "general", label: "通用", icon: "settings" }, { id: "keys", label: "快捷键", icon: "keyboard" }, { id: "notice", label: "通知", icon: "bell", badge: 2 }]} />
        <TabPanel id="general"><div className="du-navigation-demo-pad">通用设置</div></TabPanel><TabPanel id="keys"><div className="du-navigation-demo-pad">快捷键设置</div></TabPanel><TabPanel id="notice"><div className="du-navigation-demo-pad">通知设置</div></TabPanel></Tabs>
    </Piece>
    <Piece wide title="文档标签" note="拖动排序，中键或 Delete 关闭，滚轮横向滚动，放不下时末尾列出全部。Ctrl Shift PageUp/PageDown 用键盘排序。圆点表示有未保存的修改。">
      <TabStrip variant="document" label="打开的文档" items={open} value={on} onChange={setOn} onReorder={ids => setOpen(ids.map(id => open.find(item => item.id === id)!))}
        onAdd={() => { const id = "n" + ++made.current; setOpen([...open, { id, label: "未命名 " + made.current, icon: "file" }]); setOn(id); }}
        onClose={id => { const at = open.findIndex(item => item.id === id), rest = open.filter(item => item.id !== id); setOpen(rest); if (on === id) setOn((rest[at] ?? rest[at - 1])?.id ?? null); say("已关闭"); }}
        menu={item => [{ id: "copy", label: "复制路径", icon: "copy", onSelect: () => say("已复制路径") }, { id: "dirty", label: "标为未保存", checked: !!item.dirty, onSelect: () => setOpen(open.map(other => other.id === item.id ? { ...other, dirty: !other.dirty } : other)) }]} />
      {!open.length && <Line><Button size="sm" onClick={() => { setOpen(papers); setOn("d1"); }}>恢复示例标签</Button></Line>}
    </Piece>
    <Piece wide title="分栏" note="拖动分界线，双击恢复，方向键微调（Shift 更快），回车收起旁边的栏。收得够窄会自己折叠，往回拖再展开。">
      <Line><Button size="sm" onClick={() => split.current?.toggle("left")}>切换目录栏</Button><Button size="sm" onClick={() => split.current?.toggle("right")}>切换备注栏</Button><Button size="sm" variant="ghost" onClick={() => split.current?.reset()}>恢复默认</Button></Line>
      <Frame height={280}><Split ref={split} onLayoutChange={layout => say(!Object.keys(layout.sizes).length ? "布局已恢复默认" : "布局已更新：" + Object.entries(layout.sizes).map(([id, size]) => `${{ left: "目录", main: "正文", right: "备注" }[id] ?? id} ${layout.collapsed.includes(id) ? "收起" : Math.round(size)}`).join("，"))}>
        <SplitPanel id="left" label="目录" defaultSize={180} min={130} max={320} collapsible collapsedSize={0}><div className="du-navigation-demo-pane">目录</div></SplitPanel>
        <SplitPanel id="main" label="正文" grow min={200}><Split orientation="vertical"><SplitPanel id="top" label="正文" grow min={70}><div className="du-navigation-demo-pane">正文</div></SplitPanel><SplitPanel id="low" label="终端" defaultSize={90} min={60} collapsible collapsedSize={0}><div className="du-navigation-demo-pane">终端</div></SplitPanel></Split></SplitPanel>
        <SplitPanel id="right" label="备注" defaultSize={170} min={120} collapsible collapsedSize={0}><div className="du-navigation-demo-pane">备注</div></SplitPanel>
      </Split></Frame>
    </Piece>
    <Piece wide title="工具栏" note="整条只占一次 Tab，里面用方向键。放不下的从末尾收进「更多」。拖右下角改变宽度试试。">
      <div className="du-navigation-demo-resize"><Toolbar label="文字格式" items={[
        { id: "undo", label: "撤销", icon: "undo", shortcut: "Mod+Z", onSelect: () => say("撤销") }, { type: "separator" },
        { id: "bold", label: "加粗", words: true, shortcut: "Mod+B", pressed: bold.includes("bold"), onSelect: () => flip("bold") }, { id: "italic", label: "斜体", words: true, shortcut: "Mod+I", pressed: bold.includes("italic"), onSelect: () => flip("italic") }, { type: "separator" },
        { id: "style", label: "段落样式", words: true, icon: "text", entries: [{ id: "h1", label: "标题" }, { id: "h2", label: "小标题" }, { id: "p", label: "正文", checked: true }] },
        { id: "copy", label: "复制", icon: "copy", onSelect: () => say("复制") }, { id: "pin", label: "固定", icon: "pin", disabled: true }, { id: "save", label: "正在保存", icon: "archive", busy: true }, { type: "separator" },
        { id: "share", label: "分享", icon: "external", onSelect: () => say("分享") }, { id: "bin", label: "删除", icon: "trash", onSelect: () => say("删除") }]} /></div>
    </Piece>
  </Board>;
}
