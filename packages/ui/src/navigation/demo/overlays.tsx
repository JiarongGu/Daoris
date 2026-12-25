import { NativeSelect, Input, Area } from "../../foundation/input.tsx";
import { useState } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { ConfirmDialog, ContextMenu, Dialog, DialogClose, Drawer, HoverCard, Menu, Menubar, MenubarMenu, MenuCheckItem, MenuItem, MenuRadioGroup, MenuRadioItem, MenuSection, MenuSeparator, MenuSub, Popover, useConfirm, type MenuEntry } from "../index";
import { Board, Line, Piece, useSay, wait } from "./kit";

const edit: MenuEntry[] = [{ id: "undo", label: "撤销", shortcut: "Mod+Z" }, { id: "redo", label: "重做", shortcut: "Mod+Shift+Z", disabled: true }, { type: "separator" }, { id: "cut", label: "剪切", shortcut: "Mod+X" }, { id: "copy", label: "复制", shortcut: "Mod+C" }, { id: "find", label: "查找", entries: [{ id: "here", label: "在本页查找" }, { id: "all", label: "在全部对话里查找" }] }];

export function OverlaysPage() {
  const say = useSay(), [wrap, setWrap] = useState(true), [sort, setSort] = useState("time"), [form, setForm] = useState(false), [name, setName] = useState(""), [saving, setSaving] = useState(false), [ask, question] = useConfirm();
  const [wipe, setWipe] = useState(false), [fail, setFail] = useState(true), [drawer, setDrawer] = useState<"left" | "right" | "bottom" | null>(null), [side, setSide] = useState(false), [box, setBox] = useState<HTMLElement | null>(null), [inner, setInner] = useState(false), [long, setLong] = useState(false);
  const save = async () => { setSaving(true); await wait(1200); setSaving(false); setForm(false); setName(""); say(`已新建「${name}」`); };
  return <Board>
    <Piece title="菜单" note="按下即开。方向键、首字母（含拼音）都能走。去子菜单时斜着划过旁边的项，不会关掉它。">
      <Line>
        <Menu label="对话操作" trigger={<Button size="sm" icon="more">对话操作</Button>}>
          <MenuItem icon="edit" shortcut="F2" onSelect={() => say("重命名")}>重命名</MenuItem>
          <MenuItem icon="copy" shortcut="Mod+Shift+C" onSelect={() => say("已复制链接")}>复制链接</MenuItem>
          <MenuSub label="移到项目" icon="folder"><MenuItem onSelect={() => say("移到客户访谈")}>客户访谈</MenuItem><MenuItem onSelect={() => say("移到改版方案")}>改版方案</MenuItem><MenuSub label="更多项目"><MenuItem onSelect={() => say("移到日常")}>日常事务</MenuItem><MenuItem>读书笔记</MenuItem></MenuSub><MenuSeparator /><MenuItem icon="plus">新建项目</MenuItem></MenuSub>
          <MenuSeparator />
          <MenuItem icon="archive" description="从列表收起，仍可搜索" onSelect={() => say("已归档")}>归档</MenuItem>
          <MenuItem icon="external" disabled description="离线时不能分享">分享</MenuItem>
          <MenuSeparator /><MenuItem icon="trash" danger onSelect={() => say("删除")}>删除</MenuItem>
        </Menu>
        <Menu label="显示方式" align="end" trigger={<Button size="sm" icon="chevronUpDown">显示方式</Button>}>
          <MenuRadioGroup label="排序" value={sort} onChange={setSort}><MenuRadioItem value="time">最近更新</MenuRadioItem><MenuRadioItem value="name">名称</MenuRadioItem><MenuRadioItem value="state">状态</MenuRadioItem></MenuRadioGroup><MenuSeparator />
          <MenuSection label="选项"><MenuCheckItem keepOpen checked={wrap} onChange={setWrap}>标题自动换行</MenuCheckItem><MenuCheckItem keepOpen checked="mixed">显示时间</MenuCheckItem></MenuSection>
        </Menu>
        <Menu label="长菜单" entries={Array.from({ length: 40 }, (_, at) => ({ id: "n" + at, label: `第 ${at + 1} 项`, onSelect: () => say(`第 ${at + 1} 项`) }))} trigger={<Button size="sm">四十项</Button>} />
      </Line>
      <Menubar label="编辑器菜单"><MenubarMenu label="文件" letter="F" entries={[{ id: "new", label: "新建", shortcut: "Mod+Shift+O", onSelect: () => say("新建") }, { id: "open", label: "打开…" }]} /><MenubarMenu label="编辑" letter="E" entries={edit} /><MenubarMenu label="停用" disabled entries={[]} /></Menubar>
      <ContextMenu label="图片" entries={edit}><div className="du-navigation-demo-target" tabIndex={0}>在这里点右键，或聚焦后按 Shift F10</div></ContextMenu>
    </Piece>
    <Piece title="提示、浮层与悬停卡片" note="提示停留半秒出现，移到旁边的按钮立即出现。浮层里 Tab 走到头会回到触发按钮之后。">
      <Line>{([["panelLeft", "侧栏", "Mod+B"], ["columns", "拆分", "Mod+\\"], ["copy", "复制", "Mod+C"], ["pin", "固定", undefined]] as const).map(([icon, label, keys]) => <IconButton key={icon} size="sm" icon={icon} label={label} shortcut={keys} />)}</Line>
      <Line>
        <Popover title="分享对话" description="拿到链接的人可以阅读，不能回复。" closable trigger={<Button size="sm">分享</Button>}>{close => <div className="du-navigation-demo-form"><label>有效期<NativeSelect size="sm" defaultValue="7"><option value="1">一天</option><option value="7">一周</option></NativeSelect></label>
          <Menu label="权限" trigger={<Button size="sm" trailing="chevronDown">浮层里再开菜单</Button>} entries={[{ id: "read", label: "只读", checked: true }, { id: "note", label: "可批注", checked: false }]} /><Button size="sm" variant="solid" onClick={() => { close(); say("链接已创建"); }}>创建链接</Button></div>}</Popover>
        <Popover side="right" label="右侧浮层" trigger={<Button size="sm">靠右打开</Button>}>右边放不下时会翻到左边。</Popover>
        <HoverCard label="周宁" trigger={<a className="du-navigation-demo-link" href="#zhou" onClick={event => event.preventDefault()}>@周宁</a>}><b>周宁</b><p className="du-navigation-demo-small">产品经理，负责访谈与方案。<br />最近活动：十分钟前</p></HoverCard>
        <Menu label="带提示的菜单" entries={edit} trigger={<IconButton size="sm" icon="settings" label="设置" hint="提示与菜单共用一个按钮" />} />
      </Line>
    </Piece>
    <Piece title="对话框" note="焦点先到输入框。写了内容再关会先问一句。提交时不能关，失败留在原处。">
      <Line>
        <Button size="sm" variant="solid" onClick={() => setForm(true)}>新建项目</Button>
        <Button size="sm" onClick={() => setLong(true)}>长内容</Button>
        <Button size="sm" onClick={() => void ask({ title: "结束这次运行？", description: "已经写好的内容会保留。", confirmLabel: "结束" }).then(yes => say(yes ? "已结束" : "继续运行"))}>简单确认</Button>
        <Button size="sm" onClick={() => setWipe(true)}>危险操作</Button>
      </Line>
      <Dialog open={form} onOpenChange={setForm} title="新建项目" description="把相关的对话和材料放在一起。" busy={saving} onSubmit={() => { if (name.trim()) void save(); }}
        beforeClose={reason => reason === "close" || !name || ask({ title: "放弃填写的内容？", confirmLabel: "放弃", cancelLabel: "继续填写", tone: "danger" })}
        footerStart={<span>建好以后还能改名</span>} footer={<><DialogClose><Button size="sm" aria-disabled={saving || undefined}>取消</Button></DialogClose><Button size="sm" variant="solid" type="submit" busy={saving} aria-disabled={!name.trim() || undefined}>创建</Button></>}>
        <div className="du-navigation-demo-form"><label>名称<Input size="sm" value={name} onChange={setName} placeholder="例如：客户访谈" disabled={saving} /></label><label>说明<Area size="sm" minRows={3} placeholder="可不填" disabled={saving} /></label>
          <Line><Popover label="帮助" trigger={<Button size="sm">对话框里的浮层</Button>}>Esc 只关掉这一层。</Popover><Button size="sm" onClick={() => setInner(true)}>再开一层</Button></Line></div>
        <Dialog open={inner} onOpenChange={setInner} width="sm" title="第二层" footer={<DialogClose><Button size="sm" variant="solid">好</Button></DialogClose>}>关掉后，焦点回到刚才的按钮。</Dialog>
      </Dialog>
      <Dialog open={long} onOpenChange={setLong} title="使用条款" width="lg" footer={<DialogClose><Button size="sm" variant="solid">知道了</Button></DialogClose>}>{Array.from({ length: 24 }, (_, at) => <p key={at}>{at + 1}. 内容多到放不下时，只有中间滚动；标题与按钮留在原处，上下各出现一条细线。</p>)}</Dialog>
      <ConfirmDialog open={wipe} onOpenChange={setWipe} title="清空全部对话？" description="七段对话和它们的附件都会删除，不能恢复。" tone="danger" word="清空" confirmLabel="清空" onConfirm={async () => { await wait(1000); if (fail) { setFail(false); throw new Error("有一段对话正在运行，没有清空。请先停止它，再试一次。"); } say("已清空（示例）"); }} />
      {question}
    </Piece>
    <Piece title="抽屉" note="从左、右、下滑入，边缘可以拖。限定在一个区域时，只遮住那个区域。">
      <Line><Button size="sm" onClick={() => setDrawer("left")}>左侧</Button><Button size="sm" onClick={() => setDrawer("right")}>右侧</Button><Button size="sm" onClick={() => setDrawer("bottom")}>底部</Button></Line>
      {(["left", "right", "bottom"] as const).map(at => <Drawer key={at} side={at} open={drawer === at} onOpenChange={open => setDrawer(open ? at : null)} title="运行详情" description="边缘可以拖动，双击恢复。" resizable footer={<DialogClose><Button size="sm">关闭</Button></DialogClose>}>{Array.from({ length: 18 }, (_, i) => <p key={i}>第 {i + 1} 步已经完成。</p>)}</Drawer>)}
      <div ref={setBox} className="du-navigation-demo-box"><Button size="sm" onClick={() => setSide(!side)}>在这个框里打开</Button><p className="du-navigation-demo-small">框外的内容仍可操作</p>{box && <Drawer container={box} open={side} onOpenChange={setSide} title="局部抽屉" defaultBreadth={220}>只盖住这个框。</Drawer>}</div>
    </Piece>
  </Board>;
}
