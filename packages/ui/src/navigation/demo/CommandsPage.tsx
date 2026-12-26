import { Area } from "../../foundation/Input.tsx";
import { useMemo, useState } from "react";
import { Shortcut } from "../../foundation/Shortcut.tsx";
import { Button } from "../../foundation/Button.tsx";
import { CommandPalette, CommandProvider, CommandScope, Menu, MenuCommand, MenuSeparator, ShortcutList, Toolbar, useCommand, useCommandEntries, useCommands, type PaletteSource } from "../index";
import { Board, Frame, Line, Piece, useSay, wait } from "./Kit";

export function CommandsPage() {
  const say = useSay();
  return <CommandProvider onError={(error, command) => say(`「${command.title}」没有完成：${error instanceof Error ? error.message : "未知原因"}`)}><Inside /></CommandProvider>;
}

function Inside() {
  const say = useSay(), [open, setOpen] = useState(false), [quiet, setQuiet] = useState(false), [saved, setSaved] = useState(true);
  useCommands([
    { id: "file.save", title: "保存", group: "文件", icon: "archive", shortcut: "Mod+S", disabled: saved && "没有需要保存的修改", run: async () => { await wait(900); setSaved(true); say("已保存"); } },
    { id: "file.all", title: "全部保存", group: "文件", shortcut: "Mod+M S", run: () => say("全部保存（两段按键）") },
    { id: "file.break", title: "同步到旧服务器", group: "文件", icon: "refresh", description: "一定会失败", run: async () => { await wait(900); throw new Error("服务器没有回应"); } },
    { id: "view.quiet", title: "专注模式", group: "视图", icon: "moon", shortcut: "Mod+Shift+F", checked: quiet, keywords: ["focus", "勿扰"], run: () => setQuiet(!quiet) },
    { id: "view.model", title: "切换模型", group: "视图", icon: "sparkle", placeholder: "搜索模型", children: async (query, signal) => {
      await wait(500, signal);
      return ["快速", "均衡", "深入"].filter(name => name.includes(query)).map(name => ({ id: "m." + name, title: name, description: { 快速: "短问题", 均衡: "日常工作", 深入: "长任务" }[name], checked: name === "均衡", run: () => say(`已切换到「${name}」（示例）`) }));
    } },
    { id: "go.find", title: "聚焦搜索", group: "前往", shortcut: "/", icon: "search", run: () => say("单个字符的快捷键，在输入框里不会触发") },
    { id: "danger.clear", title: "清空记录", group: "文件", icon: "trash", danger: true, run: () => say("清空记录") },
  ]);
  const save = useCommand("file.save"), bar = useCommandEntries(["file.save", "file.all", "-", "view.quiet", "file.break"]);
  const sources = useMemo<PaletteSource[]>(() => [{ id: "people", label: "成员", prefix: "@", search: async (query, signal) => {
    await wait(600, signal);
    if (query === "x") throw new Error("成员目录暂时读不到");
    return ["周宁", "陈默", "林一"].filter(name => name.includes(query)).map(name => ({ id: name, title: name, icon: "person", run: () => say(`找 ${name}`) }));
  } }], [say]);
  return <Board>
    <Piece title="命令面板" note="命令在一处登记，面板、菜单、工具栏和键盘都从那里取。">
      <Line><Button size="sm" variant="solid" icon="search" onClick={() => setOpen(true)}>打开面板</Button><Shortcut keys="Mod+K" /></Line>
      <ul className="du-navigation-demo-tips"><li>输入 <code>zz</code> 找到「专注模式」，输入 <code>focus</code> 也行</li><li>「切换模型」会进入下一页，空输入时按退格返回</li><li>以 <code>&gt;</code> 开头只找命令，以 <code>@</code> 开头只找成员；<code>@x</code> 可以看到失败和重试</li><li>输入一串找不到的字，会给出后备操作</li></ul>
      <Line><Button size="sm" onClick={() => { setSaved(false); say("现在可以保存了"); }}>改动内容</Button><Button size="sm" busy={save.busy} aria-disabled={save.disabled || undefined} onClick={save.run}>保存</Button></Line>
      <CommandPalette open={open} onOpenChange={setOpen} sources={sources} fallback={query => ({ id: "ask", title: `向助手提问「${query}」`, icon: "sparkle", run: () => say(`提问：${query}`) })} />
    </Piece>
    <Piece title="同一条命令的不同入口" note="名称、快捷键、可用状态和进行中都会一起变。">
      <Toolbar label="文件" items={bar.map(entry => entry.type && entry.type !== "item" ? { type: "separator" } : { id: entry.id, label: entry.label, icon: entry.icon, words: !entry.icon, shortcut: entry.shortcut, pressed: entry.checked, disabled: entry.disabled, onSelect: entry.onSelect })} />
      <Line><Menu label="文件" trigger={<Button size="sm">文件菜单</Button>}><MenuCommand id="file.save" /><MenuCommand id="file.all" /><MenuSeparator /><MenuCommand id="view.quiet" /><MenuCommand id="danger.clear" /></Menu></Line>
      <CommandScope><Local /></CommandScope>
    </Piece>
    <Piece wide title="快捷键设置" note="点按键即可重设，等一会儿或再按一段完成。与别的命令重复时先提示，确认后才换。可以按名称或按键查找。">
      <Frame height={380}><div className="du-navigation-scroll du-navigation-demo-page"><ShortcutList /></div></Frame>
    </Piece>
  </Board>;
}

function Local() {
  const say = useSay();
  useCommands([{ id: "local.save", title: "保存草稿", group: "草稿框", shortcut: "Mod+S", run: () => say("保存的是草稿，不是整个文件") }]);
  return <label className="du-navigation-demo-form">焦点在这里时，Ctrl S 保存草稿<Area size="sm" minRows={3} placeholder="局部命令优先于窗口的同名快捷键" /></label>;
}
