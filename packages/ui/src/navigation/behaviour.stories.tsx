import type { Meta, StoryObj } from "@storybook/react-vite";
import { useState } from "react";
import { expect, fn, waitFor, within } from "storybook/test";
import { Button } from "../foundation/Button.tsx";
import { TextField } from "../forms/index.ts";
import { Breadcrumbs, ConfirmDialog, ContextMenu, Dialog, List, Menu, MenuAt, Menubar, MenubarMenu, MenuButton, NavigationProvider, Popover, TabStrip, Tree, type MenuEntryList, type TreeNode } from "./index.ts";

export default { title: "组织/导航与浮层/行为", decorators: [(Story) => <NavigationProvider><Story /></NavigationProvider>] } satisfies Meta;
type Story = StoryObj;

const chosen = fn(), removed = fn(), closed = fn();
const page = within(document.body);
const entries: MenuEntryList = [
  { id: "open", label: "打开", onSelect: () => chosen("open") }, { id: "copy", label: "复制", disabled: true, onSelect: () => chosen("copy") }, { id: "rename", label: "改名", onSelect: () => chosen("rename") },
  { id: "to", label: "移到", entries: [{ id: "docs", label: "资料", onSelect: () => chosen("docs") }, { id: "bin", label: "回收站", onSelect: () => chosen("bin") }] },
];

export const 用键盘走菜单: Story = {
  render: () => <MenuButton label="更多" entries={entries} />,
  play: async ({ canvas, userEvent }) => {
    chosen.mockClear();
    const button = canvas.getByRole("button", { name: "更多" });
    button.focus();
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "打开" })).toHaveFocus());
    await userEvent.keyboard("{ArrowUp}");
    await expect(page.getByRole("menuitem", { name: "移到" })).toHaveFocus();
    await userEvent.keyboard("{ArrowRight}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "资料" })).toHaveFocus());
    await userEvent.keyboard("{ArrowLeft}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "移到" })).toHaveFocus());
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(page.queryByRole("menu")).toBeNull());
    await expect(button).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "打开" })).toHaveFocus());
    await userEvent.keyboard("改");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "改名" })).toHaveFocus());
    await userEvent.keyboard("{Enter}");
    await expect(chosen).toHaveBeenCalledExactlyOnceWith("rename");
    await waitFor(() => expect(button).toHaveFocus());
  },
};

export const 点外面就收起: Story = {
  render: () => <div style={{ display: "flex", gap: 320 }}><Menu label="更多" entries={entries} trigger={<Button>更多</Button>} /><Button>别处</Button></div>,
  play: async ({ canvas, userEvent }) => {
    await userEvent.click(canvas.getByRole("button", { name: "更多" }));
    await waitFor(() => expect(page.getByRole("menu")).toBeVisible());
    await userEvent.click(canvas.getByRole("button", { name: "别处" }));
    await waitFor(() => expect(page.queryByRole("menu")).toBeNull());
  },
};

export const 右键菜单: Story = {
  render: () => <ContextMenu label="这一行" entries={entries}><div tabIndex={0} style={{ padding: 40, border: "1px solid var(--du-line)" }}>在这里按右键</div></ContextMenu>,
  play: async ({ canvas, userEvent }) => {
    chosen.mockClear();
    await userEvent.pointer({ keys: "[MouseRight]", target: canvas.getByText("在这里按右键") });
    await userEvent.click(await waitFor(() => page.getByRole("menuitem", { name: "打开" })));
    await expect(chosen).toHaveBeenCalledExactlyOnceWith("open");
  },
};

function Editing() {
  const [open, setOpen] = useState(false), [name, setName] = useState("");
  return <><Button onClick={() => setOpen(true)}>新建</Button><Dialog open={open} dirty={!!name} onOpenChange={(next, reason) => { closed(reason); setOpen(next); }} title="新建项目" footer={<Button variant="solid" onClick={() => setOpen(false)}>建好</Button>}><TextField aria-label="名字" value={name} onChange={setName} /></Dialog></>;
}

export const 对话框: Story = {
  render: () => <Editing />,
  play: async ({ canvas, userEvent }) => {
    const opener = canvas.getByRole("button", { name: "新建" });
    await userEvent.click(opener);
    const dialog = await waitFor(() => page.getByRole("dialog", { name: "新建项目" })), input = within(dialog).getByRole("textbox", { name: "名字" });
    await waitFor(() => expect(input).toHaveFocus());
    for (let at = 0; at < 6; at++) { await userEvent.tab(); await expect(dialog.contains(document.activeElement)).toBe(true); }
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(page.queryByRole("dialog")).toBeNull());
    await expect(opener).toHaveFocus();
    await userEvent.click(opener);
    await userEvent.type(await waitFor(() => page.getByRole("textbox", { name: "名字" })), "春季");
    await userEvent.keyboard("{Escape}");
    const keep = await waitFor(() => page.getByRole("button", { name: "继续编辑" }));
    await userEvent.click(keep);
    await expect(page.getByRole("textbox", { name: "名字" })).toHaveValue("春季");
  },
};

function Asking() {
  const [open, setOpen] = useState(false);
  return <><Button onClick={() => setOpen(true)}>删除账户</Button><ConfirmDialog open={open} onOpenChange={setOpen} title="删除账户？" confirmLabel="删除" tone="danger" word="删除" onConfirm={removed} /></>;
}

export const 要照着打一遍: Story = {
  render: () => <Asking />,
  play: async ({ canvas, userEvent }) => {
    removed.mockClear();
    await userEvent.click(canvas.getByRole("button", { name: "删除账户" }));
    const dialog = await waitFor(() => page.getByRole("alertdialog"));
    const go = within(dialog).getByRole("button", { name: "删除" });
    go.click();
    await expect(removed).not.toHaveBeenCalled();
    await userEvent.type(within(dialog).getByRole("textbox"), "删除");
    await userEvent.click(go);
    await waitFor(() => expect(removed).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(page.queryByRole("alertdialog")).toBeNull());
  },
};

function Views() {
  const [value, setValue] = useState<string | null>("talk"), [items, setItems] = useState([{ id: "talk", label: "对话" }, { id: "off", label: "停用", disabled: true }, { id: "diff", label: "改动" }, { id: "notes", label: "笔记" }]);
  return <TabStrip label="看什么" value={value} onChange={setValue} items={items} onClose={(id) => { setItems(items.filter((one) => one.id !== id)); if (value === id) setValue("talk"); }} />;
}

export const 标签页: Story = {
  render: () => <Views />,
  play: async ({ canvas, userEvent }) => {
    await userEvent.tab();
    await expect(canvas.getByRole("tab", { name: /对话/ })).toHaveFocus();
    await userEvent.keyboard("{ArrowRight}");
    await expect(canvas.getByRole("tab", { name: /改动/ })).toHaveAttribute("aria-selected", "true");
    await userEvent.keyboard("{End}");
    await expect(canvas.getByRole("tab", { name: /笔记/ })).toHaveFocus();
    await userEvent.keyboard("{Delete}");
    await waitFor(() => expect(canvas.queryByRole("tab", { name: /笔记/ })).toBeNull());
  },
};

const nodes: TreeNode[] = [{ id: "docs", label: "资料", children: [{ id: "map", label: "场地图.pdf" }, { id: "list", label: "名单.csv" }] }, { id: "notes", label: "笔记.md" }];

export const 目录树: Story = {
  render: () => <div style={{ width: 260, height: 220 }}><Tree label="文件" nodes={nodes} onOpen={(node) => chosen(node.id)} /></div>,
  play: async ({ canvas, userEvent }) => {
    chosen.mockClear();
    const tree = canvas.getByRole("tree", { name: "文件" }), row = (name: string) => canvas.getByRole("treeitem", { name: new RegExp(name) });
    tree.focus();
    await userEvent.keyboard("{Home}{ArrowRight}");
    await waitFor(() => expect(row("资料")).toHaveAttribute("aria-expanded", "true"));
    await userEvent.keyboard("{ArrowRight}{ArrowDown}{Enter}");
    await expect(chosen).toHaveBeenLastCalledWith("list");
    await userEvent.keyboard("{ArrowLeft}{ArrowLeft}");
    await waitFor(() => expect(row("资料")).toHaveAttribute("aria-expanded", "false"));
  },
};

export const 列表里选几个: Story = {
  render: () => <div style={{ width: 260, height: 220 }}><List label="任务" selectionMode="multiple" onSelectedChange={chosen} items={["海报", "邀请函", "摊位图", "致谢"].map((label) => ({ id: label, label }))} /></div>,
  play: async ({ canvas, userEvent }) => {
    chosen.mockClear();
    await userEvent.click(canvas.getByText("海报"));
    await expect(chosen).toHaveBeenLastCalledWith(["海报"]);
    await userEvent.keyboard("{Shift>}{ArrowDown}{ArrowDown}{/Shift}");
    await expect(chosen).toHaveBeenLastCalledWith(["海报", "邀请函", "摊位图"]);
    await userEvent.keyboard("{Control>}a{/Control}");
    await expect(chosen.mock.lastCall![0]).toHaveLength(4);
  },
};

function Note() {
  const [open, setOpen] = useState(false);
  return <Popover open={open} onOpenChange={setOpen} label="说明" trigger={<Button>说明</Button>}><Button>知道了</Button></Popover>;
}

export const 浮出来的一块: Story = {
  render: () => <Note />,
  play: async ({ canvas, userEvent }) => {
    const button = canvas.getByRole("button", { name: "说明" });
    await userEvent.click(button);
    await waitFor(() => expect(page.getByRole("button", { name: "知道了" })).toBeVisible());
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(page.queryByRole("button", { name: "知道了" })).toBeNull());
    await expect(button).toHaveFocus();
  },
};

const asked = fn();
const many = Array.from({ length: 600 }, (_, at) => ({ id: `n${at}`, label: `第 ${at + 1} 条`, group: at < 300 ? "old" : "new", ...(at % 7 === 0 ? { description: "多写一行的更高" } : {}) }));

export const 长列表只画看得见的: Story = {
  render: () => <div style={{ width: 320, height: 300 }}><List label="很多" items={many} groups={[{ id: "old", label: "早些" }, { id: "new", label: "近来" }]} hasMore onLoadMore={asked} /></div>,
  play: async ({ canvas, userEvent }) => {
    asked.mockClear();
    const list = canvas.getByRole("listbox", { name: "很多" }), drawn = () => canvas.getAllByRole("option").length;
    const inside = (row: HTMLElement) => { const at = row.getBoundingClientRect(), box = list.getBoundingClientRect(); return at.top >= box.top - 1 && at.bottom <= box.bottom + 1; };
    await waitFor(() => expect(drawn()).toBeLessThan(60));
    await expect(canvas.getByRole("option", { name: /第 1 条/ })).toBeVisible();
    await expect(asked).not.toHaveBeenCalled();
    list.focus();
    await userEvent.keyboard("{End}");
    await waitFor(() => expect(inside(canvas.getByRole("option", { name: "第 600 条" }))).toBe(true));
    await expect(drawn()).toBeLessThan(60);
    await waitFor(() => expect(asked).toHaveBeenCalledTimes(1));
    await userEvent.keyboard("{ArrowUp}{Home}");
    await waitFor(() => expect(inside(canvas.getByRole("option", { name: /第 1 条/ }))).toBe(true));
    list.scrollTop = 4000;
    await waitFor(() => expect(canvas.queryByRole("option", { name: /第 1 条/ })).toBeNull());
    await expect(canvas.getByText("早些")).toBeVisible();
  },
};

export const 忙着时打不开菜单: Story = {
  render: () => <MenuButton label="更多" busy entries={entries} />,
  play: async ({ canvas, userEvent }) => {
    const button = canvas.getByRole("button", { name: "更多" });
    await userEvent.click(button);
    button.focus();
    await userEvent.keyboard("{ArrowDown}");
    await expect(button).toHaveAttribute("aria-expanded", "false");
    await expect(page.queryByRole("menu")).toBeNull();
  },
};

function Beside() {
  const [at, setAt] = useState<Element | null>(null);
  return <><Button onClick={(event) => setAt(event.currentTarget)}>更多</Button><MenuAt at={at} label="更多" entries={entries} onClose={() => setAt(null)} /></>;
}

export const 再按一次按钮就收起: Story = {
  render: () => <Beside />,
  play: async ({ canvas, userEvent }) => {
    const more = canvas.getByRole("button", { name: "更多" });
    await userEvent.click(more);
    await page.findByRole("menu");
    await userEvent.click(more);
    await waitFor(() => expect(page.queryByRole("menu")).toBeNull());
    await userEvent.click(more);
    await page.findByRole("menu");
  },
};

export const 菜单栏用字母换: Story = {
  render: () => <Menubar label="菜单栏"><MenubarMenu label="文件" letter="f" entries={[{ id: "new", label: "新建" }]} /><MenubarMenu label="编辑" letter="e" entries={[{ id: "copy", label: "复制" }]} /></Menubar>,
  play: async ({ userEvent }) => {
    await userEvent.keyboard("{Alt>}f{/Alt}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "新建" })).toHaveFocus());
    await userEvent.keyboard("{Alt>}e{/Alt}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "复制" })).toHaveFocus());
    await waitFor(() => expect(page.queryByRole("menuitem", { name: "新建" })).toBeNull());
  },
};

export const 气泡外面不套焦点框: Story = {
  render: () => <Popover label="说明" trigger={<Button>说明</Button>}><p>没有能按的</p></Popover>,
  play: async ({ canvas, userEvent }) => {
    canvas.getByRole("button", { name: "说明" }).focus();
    await userEvent.keyboard("{Enter}");
    const panel = await page.findByRole("dialog", { name: "说明" });
    await waitFor(() => expect(panel).toHaveFocus());
    await expect(getComputedStyle(panel).outlineStyle).toBe("none");
  },
};

export const 折进菜单的一级也先问宿主: Story = {
  render: () => <div style={{ width: 240 }}><Breadcrumbs items={["工作区", "客户访谈", "2026 年", "第三季度", "原始材料.md"].map((label, at) => ({ id: "w" + at, label, href: "#w" + at, onSelect: (event) => { event.preventDefault(); chosen(label); } }))} /></div>,
  play: async ({ canvas, userEvent }) => {
    chosen.mockClear();
    const before = location.href;
    await userEvent.click(await canvas.findByRole("button", { name: "展开中间的层级" }));
    await userEvent.click(await page.findByRole("menuitem", { name: "客户访谈" }));
    await expect(chosen).toHaveBeenCalledExactlyOnceWith("客户访谈");
    await expect(location.href).toBe(before);
    await waitFor(() => expect(page.queryByRole("menu")).toBeNull());
  },
};
