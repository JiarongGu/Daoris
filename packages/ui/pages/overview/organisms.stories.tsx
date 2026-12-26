import type { Meta, StoryObj } from "@storybook/react-vite";
import { useState } from "react";
import { expect, fn, waitFor, within } from "storybook/test";
import { CapabilityGate, SiteActionRequest } from "../../src/artifacts/index.ts";
import { Calendar, DateField } from "../../src/calendar/index.ts";
import { MessageProse, PermissionCard, QuestionCard } from "../../src/conversation/index.ts";
import { ReviewSubmit } from "../../src/developer/index.ts";
import { DataTable, type DataColumn } from "../../src/data/index.ts";
import { CommentComposer } from "../../src/documents/index.ts";
import { FileView, FolderTree, type FileEntry } from "../../src/files/index.ts";
import { AccountList, type Account, type Provider } from "../../src/identity/index.ts";
import { CommandPalette, CommandProvider, NavigationProvider, useCommands } from "../../src/navigation/index.ts";
import { AlertCenter, SwitchDialog, type AlertData } from "../../src/operations/index.ts";
import { OutputContentView, OutputsProvider, type OutputItem } from "../../src/outputs/index.ts";
import { PromptComposer, PromptQueue, QuestionRequest, type PromptDraft } from "../../src/prompt/index.ts";
import type { MenuEntryList } from "../../src/navigation/index.ts";
import { AssigneePicker, Board, Checklist, moveCard, type BoardColumn } from "../../src/workspace/index.ts";
import { dragBy } from "../../tests/pointer.ts";

export default { title: "组织/行为" } satisfies Meta;
type Story = StoryObj;

const page = within(document.body), told = fn(), sent = fn();
const pause = (ms: number) => new Promise<void>((ready) => { setTimeout(ready, ms); });

export const 日历用键盘走: Story = {
  render: () => <Calendar label="哪一天" defaultValue="2026-03-20" onChange={told} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    const day = canvas.getByRole("gridcell", { selected: true });
    (day.matches("button, [tabindex]") ? day : day.querySelector<HTMLElement>("button, [tabindex]"))!.focus();
    await userEvent.keyboard("{ArrowRight}{ArrowDown}{Enter}");
    await expect(told).toHaveBeenLastCalledWith("2026-03-28");
    await userEvent.keyboard("{PageDown}{Enter}");
    await expect(told).toHaveBeenLastCalledWith("2026-04-28");
  },
};

export const 日期直接打数字: Story = {
  render: () => <DateField label="开始" onChange={told} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    await userEvent.click(canvas.getAllByRole("spinbutton")[0]!);
    await userEvent.keyboard("20260320");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith("2026-03-20"));
    await userEvent.keyboard("{ArrowUp}");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith("2026-03-21"));
  },
};

function Writing({ refuse }: { refuse?: boolean }) {
  const [draft, setDraft] = useState<PromptDraft>([]);
  return <div style={{ width: 560, paddingTop: 320 }}><PromptComposer draft={draft} onDraftChange={setDraft} placeholder="说说要做什么" onSubmit={({ draft: said }) => { sent(said); return refuse ? Promise.reject(new Error("对方暂时收不到")) : undefined; }} /></div>;
}

export const 写了就发: Story = {
  render: () => <Writing />,
  play: async ({ canvas, userEvent }) => {
    sent.mockClear();
    const box = canvas.getByRole("textbox");
    await userEvent.click(box);
    await userEvent.keyboard("第一行{Shift>}{Enter}{/Shift}第二行");
    await expect(sent).not.toHaveBeenCalled();
    // 输入法还在选字时，回车属于输入法
    box.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", isComposing: true, bubbles: true, cancelable: true }));
    await expect(sent).not.toHaveBeenCalled();
    await userEvent.keyboard("{Enter}");
    await expect(sent).toHaveBeenCalledTimes(1);
    await expect(JSON.stringify(sent.mock.lastCall![0])).toContain("第二行");
    await waitFor(() => expect(box).not.toHaveTextContent("第一行"));
  },
};

export const 没发出去字还在: Story = {
  render: () => <Writing refuse />,
  play: async ({ canvas, userEvent }) => {
    const box = canvas.getByRole("textbox");
    await userEvent.click(box);
    await userEvent.keyboard("别丢了{Enter}");
    await waitFor(() => expect(canvas.getByText(/对方暂时收不到/)).toBeVisible());
    await expect(box).toHaveTextContent("别丢了");
  },
};

export const 许可请求: Story = {
  render: () => <PermissionCard onAnswer={told} permission={{ id: "p", from: { id: "site", name: "建站" }, title: "清空旧的摊位图文件夹", risk: "high", warning: "删掉就找不回来", state: "waiting" }} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    await userEvent.click(canvas.getByRole("button", { name: /允许.*一次/ }));
    await expect(told).toHaveBeenCalledExactlyOnceWith({ choice: "once", effect: "allow" });
    await userEvent.type(canvas.getByRole("textbox"), "只清去年的{Enter}");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith({ choice: "refuse", effect: "refuse", note: "只清去年的" }));
    // 数字键按次序选
    await userEvent.clear(canvas.getByRole("textbox"));
    canvas.getAllByRole("button", { name: /不允许/ })[0]!.focus();
    await userEvent.keyboard("2");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith({ choice: "session", effect: "allow" }));
  },
};

export const 向人提问: Story = {
  render: () => <QuestionCard onAnswer={told} question={{ id: "q", from: { id: "site", name: "建站" }, title: "展位怎么排？", options: [{ id: "river", label: "沿河一排" }, { id: "ring", label: "围成一圈" }], state: "waiting" }} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    await userEvent.click(canvas.getByText("围成一圈"));
    const submit = canvas.queryByRole("button", { name: /答复|提交|就这样|确定/ });
    if (submit) await userEvent.click(submit);
    await waitFor(() => expect(JSON.stringify(told.mock.lastCall)).toContain("ring"));
  },
};

export const 清单: Story = {
  render: () => <Checklist title="开市之前" defaultItems={[{ id: "a", text: "打印海报", done: false }, { id: "b", text: "等审核", done: false, locked: "等管理处回电" }]} onChange={told} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    await userEvent.click(canvas.getByRole("checkbox", { name: /打印海报/ }));
    await waitFor(() => expect(canvas.getByRole("checkbox", { name: /打印海报/ })).toBeChecked());
    await expect(told).toHaveBeenCalledTimes(1);
    canvas.getByRole("checkbox", { name: /等审核/ }).click();
    await expect(told).toHaveBeenCalledTimes(1);
  },
};

type Card = { id: string; name: string };
const columns: BoardColumn<Card>[] = [{ id: "todo", title: "想法", cards: [{ id: "poster", name: "海报" }, { id: "map", name: "场地图" }] }, { id: "doing", title: "准备中", cards: [{ id: "list", name: "名单" }] }, { id: "out", title: "已公布", cards: [], locked: "不能再改" }];
function Cards() {
  const [all, setAll] = useState<readonly BoardColumn<Card>[]>(columns);
  return <Board label="市集" columns={all} getCardLabel={(card) => card.name} renderCard={(card) => <div style={{ padding: 12, border: "1px solid var(--du-line)", borderRadius: 8 }}>{card.name}</div>} onMove={(move) => { told(move.cardId, move.toColumn); setAll((now) => moveCard(now, move)); }} />;
}

export const 看板用键盘搬: Story = {
  render: () => <Cards />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    const card = () => canvas.getByText("海报").closest<HTMLElement>("[tabindex]")!;
    card().focus();
    await userEvent.keyboard(" ");
    await userEvent.keyboard("{ArrowRight}");
    await userEvent.keyboard(" ");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith("poster", "doing"));
    await userEvent.keyboard(" ");
    await userEvent.keyboard("{ArrowDown}{Escape}");
    await pause(50);
    await expect(told).toHaveBeenCalledTimes(1);
  },
};

type Row = { id: string; name: string; cost: number };
const priced: DataColumn<Row>[] = [{ key: "name", title: "材料", width: 200 }, { key: "cost", title: "花费", width: 120, align: "end", firstSort: "desc", edit: { kind: "number", check: (draft) => (Number(draft) < 0 ? "不能是负数" : null) } }];
const goods: Row[] = [{ id: "a", name: "帐篷", cost: 480 }, { id: "b", name: "海报", cost: 90 }, { id: "c", name: "灯串", cost: 260 }];
const names = (root: HTMLElement) => [...root.querySelectorAll('[role="row"]')].map((row) => row.textContent!).filter((text) => /帐篷|海报|灯串/.test(text)).map((text) => /帐篷|海报|灯串/.exec(text)![0]);

export const 表格排序和改数: Story = {
  render: () => <DataTable label="花费" columns={priced} rows={goods} rowKey={(row) => row.id} height={240} onCellEdit={told} />,
  play: async ({ canvas, canvasElement, userEvent }) => {
    told.mockClear();
    await userEvent.click(within(canvas.getByRole("columnheader", { name: /花费/ })).getByText("花费"));
    await waitFor(() => expect(names(canvasElement)).toEqual(["帐篷", "灯串", "海报"]));
    await userEvent.click(within(canvas.getByRole("columnheader", { name: /花费/ })).getByText("花费"));
    await waitFor(() => expect(names(canvasElement)).toEqual(["海报", "灯串", "帐篷"]));
    await userEvent.dblClick(canvas.getByText("90"));
    const input = await waitFor(() => canvas.getByRole("textbox"));
    await userEvent.clear(input);
    await userEvent.type(input, "-5{Enter}");
    await waitFor(() => expect(canvas.getByText("不能是负数")).toBeVisible());
    await expect(told).not.toHaveBeenCalled();
    await userEvent.clear(input);
    await userEvent.type(input, "120{Enter}");
    await waitFor(() => expect(told).toHaveBeenCalledWith(goods[1], "cost", 120));
  },
};

const files: FileEntry[] = ["场地图.pdf", "报价单.xlsx", "名单.csv", "致谢.md"].map((name, at) => ({ id: name, name, size: 1000 * (at + 1), modifiedAt: "2026-03-20T09:00:00Z" }));
function Files() {
  const [renaming, setRenaming] = useState<string | null>(null), [chosen, setChosen] = useState<readonly string[]>([]);
  return <div style={{ height: 260 }}><FileView label="春季" entries={files} layout="details" selected={chosen} onSelectedChange={(ids) => { told(ids); setChosen(ids); }} onOpen={(entries) => sent(entries.map(({ id }) => id))} renamingId={renaming} onRenamingChange={setRenaming} onRename={(entry, name) => sent(entry.id, name)} /></div>;
}

export const 文件列表: Story = {
  render: () => <Files />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear(); sent.mockClear();
    await userEvent.click(canvas.getByRole("row", { name: /场地图/ }));
    await expect(told).toHaveBeenLastCalledWith(["场地图.pdf"]);
    await userEvent.keyboard("{Shift>}{ArrowDown}{/Shift}");
    await expect(told.mock.lastCall![0]).toHaveLength(2);
    await userEvent.keyboard("{Control>}a{/Control}");
    await expect(told.mock.lastCall![0]).toHaveLength(4);
    await userEvent.click(canvas.getByRole("row", { name: /名单/ }));
    await userEvent.keyboard("{F2}");
    const input = await waitFor(() => canvas.getByRole("textbox"));
    await userEvent.clear(input);
    await userEvent.type(input, "摊主名单.csv{Enter}");
    await waitFor(() => expect(sent).toHaveBeenCalledWith("名单.csv", "摊主名单.csv"));
  },
};

export const 批注没发出去字还在: Story = {
  render: () => { let turn = 0; return <CommentComposer onSubmit={(text) => { sent(text); return turn++ ? undefined : Promise.reject(new Error("断了")); }} />; },
  play: async ({ canvas, userEvent }) => {
    sent.mockClear();
    const box = canvas.getByRole("textbox");
    await userEvent.type(box, "这一句再短一点");
    await userEvent.keyboard("{Control>}{Enter}{/Control}");
    await waitFor(() => expect(sent).toHaveBeenCalledTimes(1));
    await expect(box).toHaveValue("这一句再短一点");
    await userEvent.keyboard("{Control>}{Enter}{/Control}");
    await waitFor(() => expect(box).toHaveValue(""));
  },
};

const provider: Provider = { id: "kestrel", name: "Kestrel", methods: [{ id: "browser", kind: "browser", title: "用浏览器登录" }] };
const accounts: Account[] = [{ id: "one", provider: "kestrel", name: "私人", state: "ready" }, { id: "two", provider: "kestrel", name: "团队", state: "expired", managed: { by: "北窗工作室" } }];

export const 没给的操作不画: Story = {
  render: () => <AccountList providers={[provider]} accounts={accounts} onRename={told} onSignIn={sent} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear(); sent.mockClear();
    await expect(canvas.queryByRole("button", { name: /连接账号|添加/ })).toBeNull();
    await expect(canvas.queryByRole("switch")).toBeNull();
    await userEvent.click(canvas.getByRole("button", { name: /编辑账号名称：私人/ }));
    const input = canvas.getByRole("textbox");
    await userEvent.clear(input);
    await userEvent.type(input, "我的{Enter}");
    await waitFor(() => expect(told).toHaveBeenCalledWith("one", "我的"));
    await userEvent.click(canvas.getByRole("button", { name: "重新登录" }));
    await expect(sent).toHaveBeenCalledWith("two");
  },
};

function Queue() {
  const [items, setItems] = useState(["先修好它", "再补一个测试", "写一句说明"].map((text, at) => ({ id: String(at), text, state: "waiting" as const })));
  return <div style={{ width: 480 }}><PromptQueue items={items} onReorder={(ids) => { told(ids); setItems(ids.map((id) => items.find((one) => one.id === id)!)); }} onRemove={(id) => setItems(items.filter((one) => one.id !== id))} /><button type="button" onClick={() => setItems(items.slice(1))}>送走第一条</button></div>;
}

export const 排着的话调先后: Story = {
  render: () => <Queue />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    const grip = canvas.getAllByRole("button", { name: /先后/ })[0]!;
    grip.focus();
    await userEvent.keyboard("{ArrowDown}");
    await expect(told).toHaveBeenLastCalledWith(["1", "0", "2"]);
    // 拿着最后一条时，第一条刚好送走：只交出还在的
    await dragBy(canvas.getAllByRole("button", { name: /先后/ })[2]!, 0, -90, { midway: () => canvas.getByRole("button", { name: "送走第一条" }).click() });
    await expect(told).toHaveBeenLastCalledWith(["2", "0"]);
  },
};

function Known() {
  useCommands([{ id: "new", title: "新建对话", run: told }, { id: "theme", title: "换成深色", run: sent }]);
  return <CommandPalette shortcut="mod+k" />;
}

export const 命令面板: Story = {
  render: () => <NavigationProvider><CommandProvider><Known /></CommandProvider></NavigationProvider>,
  play: async ({ userEvent }) => {
    told.mockClear(); sent.mockClear();
    await userEvent.keyboard("{Control>}k{/Control}");
    const input = await waitFor(() => page.getByRole("combobox"));
    await waitFor(() => expect(input).toHaveFocus());
    await userEvent.keyboard("hcss");
    await waitFor(() => expect(page.getAllByRole("option")).toHaveLength(1));
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(sent).toHaveBeenCalledTimes(1));
    await expect(told).not.toHaveBeenCalled();
    await waitFor(() => expect(page.queryByRole("combobox")).toBeNull());
  },
};

export const 选负责人打开就能打字: Story = {
  render: () => <AssigneePicker options={[{ id: "a", name: "王明" }, { id: "b", name: "李四" }]} onChange={told} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    const button = canvas.getByRole("button", { name: /负责人|指派/ });
    await userEvent.click(button);
    await userEvent.keyboard("李{Enter}");
    await waitFor(() => expect(told).toHaveBeenCalledWith(["b"]));
    await expect(button).toHaveFocus();
  },
};

export const 批注写了字Esc不清空: Story = {
  render: () => <CommentComposer folded onSubmit={sent} />,
  play: async ({ canvas, userEvent }) => {
    const box = canvas.getByRole("textbox");
    await userEvent.click(box);
    await userEvent.keyboard("写了很长的一段{Escape}");
    await expect(box).toHaveValue("写了很长的一段");
    await expect(box).not.toHaveFocus();
    await userEvent.click(canvas.getByRole("button", { name: "取消" }));
    await expect(box).toHaveValue("");
  },
};

export const 取回来的文件夹也能选: Story = {
  render: () => <FolderTree label="文件夹" nodes={[{ id: "top", name: "顶层", hasChildren: true }]} onSelect={({ id }) => told(id)} loadChildren={() => Promise.resolve([{ id: "in", name: "取回来的", count: 3 }])} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    await userEvent.click(canvas.getByText("顶层"));
    await userEvent.keyboard("{ArrowRight}");
    const inner = await canvas.findByRole("treeitem", { name: /取回来的/ });
    await expect(inner).toHaveTextContent("3");
    await userEvent.click(canvas.getByText("取回来的"));
    await expect(told).toHaveBeenLastCalledWith("in");
  },
};

function Swap() {
  const [open, setOpen] = useState(true);
  return <SwitchDialog open={open} onOpenChange={setOpen} from={{ id: "a", name: "甲" }} targets={[{ who: { id: "b", name: "乙" }, misses: [{ id: "shot", label: "截图", description: "它看不了图" }] }]} items={[{ id: "t", kind: "talk", label: "谈过的话" }]} onSwitch={sent} />;
}

export const 换人办成就关上: Story = {
  render: () => <Swap />,
  play: async ({ userEvent }) => {
    sent.mockClear();
    const dialog = within(await page.findByRole("dialog"));
    const list = () => within(dialog.getByRole("group", { name: "它看不到" }));
    await waitFor(() => expect(list().getByText("截图")).toBeVisible());
    await userEvent.click(dialog.getByRole("radio", { name: "不带" }));
    await expect(list().getByText("谈过的话")).toBeVisible();
    await userEvent.click(dialog.getByRole("button", { name: /换成/ }));
    await waitFor(() => expect(page.queryByRole("dialog")).toBeNull());
    await expect(sent).toHaveBeenCalledExactlyOnceWith({ to: "b", plan: { t: "leave" }, note: "" });
  },
};

const news = (id: string, title: string, hour: number): AlertData => ({ id, title, kind: "done", at: `2026-03-20T0${hour}:00:00Z` });
function Alerts() {
  const [alerts, setAlerts] = useState([news("a", "海报做完了", 9), news("b", "名单对过了", 8), news("c", "场地图改好了", 7)]);
  return <AlertCenter full alerts={alerts} onOpen={sent} onRead={(ids, read) => { told("read", ids, read); setAlerts(alerts.map((one) => (ids.includes(one.id) ? { ...one, read } : one))); }} onRemove={(ids) => { told("remove", ids); setAlerts(alerts.filter((one) => !ids.includes(one.id))); }} />;
}

export const 通知用键盘处理: Story = {
  render: () => <Alerts />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear(); sent.mockClear();
    const row = (name: string) => canvas.getByRole("listitem", { name: new RegExp(name) });
    row("海报").focus();
    await userEvent.keyboard("j");
    await expect(row("名单")).toHaveFocus();
    await userEvent.keyboard("u");
    await expect(told).toHaveBeenLastCalledWith("read", ["b"], true);
    await userEvent.keyboard("{ArrowDown}k{Enter}");
    await expect(sent).toHaveBeenLastCalledWith("b");
    await userEvent.keyboard("e");
    await expect(told).toHaveBeenLastCalledWith("remove", ["b"]);
    await waitFor(() => expect(row("场地图")).toHaveFocus());
    await userEvent.keyboard(" {ArrowUp} ");
    await expect(canvas.getByText("选了 2 条")).toBeVisible();
    await userEvent.keyboard("{Escape}");
    await expect(canvas.queryByText("选了 2 条")).toBeNull();
    await userEvent.keyboard("xe");
    await expect(told).toHaveBeenLastCalledWith("remove", ["a"]);
  },
};

export const 网站上的事先核对再允许: Story = {
  render: () => <SiteActionRequest action={{ id: "pay", kind: "purchase", address: "https://supplies.example/pay", title: "付茶叶的钱", amount: "86 元", risk: "high" }}
    onAllow={(_, how) => told("allow", how)} onDeny={(_, why) => told("deny", why)} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    const allow = canvas.getByRole("button", { name: /确认付款/ });
    await userEvent.click(allow);
    await expect(told).not.toHaveBeenCalled();
    await userEvent.type(canvas.getByRole("textbox"), "先不买{Enter}");
    await waitFor(() => expect(told).toHaveBeenLastCalledWith("deny", "先不买"));
    await userEvent.click(canvas.getByRole("checkbox"));
    await waitFor(() => expect(allow).not.toHaveAttribute("aria-disabled"));
    await userEvent.click(allow);
    await expect(told).toHaveBeenLastCalledWith("allow", "once");
  },
};

function Tools() {
  const [draft, setDraft] = useState<PromptDraft>(["换个说法"]), [web, setWeb] = useState(false);
  const tools: MenuEntryList = [{ id: "web", label: "搜索网页", checked: web, keepOpen: true, onSelect: () => setWeb(!web) }, { id: "more", label: "连接器", entries: [{ id: "mail", label: "邮件", onSelect: () => told("mail") }] }];
  return <div style={{ width: 560, paddingTop: 320 }}><PromptComposer draft={draft} onDraftChange={setDraft} activity="running" onStop={() => {}} tools={tools} onSubmit={({ how }) => { sent(how); }} /></div>;
}

export const 撰写框的菜单和别处一样走: Story = {
  render: () => <Tools />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear(); sent.mockClear();
    const plus = canvas.getByRole("button", { name: /添加内容与工具/ });
    plus.focus();
    await userEvent.keyboard("{Enter}");
    const web = await page.findByRole("menuitemcheckbox", { name: "搜索网页" });
    await waitFor(() => expect(web).toHaveFocus());
    await userEvent.keyboard("{Enter}");
    await expect(web).toBeChecked();
    await expect(plus).toHaveAccessibleName(/已开启 1 项/);
    await userEvent.keyboard("{ArrowDown}{ArrowRight}");
    await waitFor(() => expect(page.getByRole("menuitem", { name: "邮件" })).toHaveFocus());
    await userEvent.keyboard("{Enter}");
    await expect(told).toHaveBeenCalledExactlyOnceWith("mail");
    await waitFor(() => expect(plus).toHaveFocus());
    canvas.getByRole("button", { name: "选择发送方式" }).focus();
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(page.getAllByRole("menuitem")[0]).toHaveFocus());
    await userEvent.keyboard("{ArrowDown}{Enter}");
    await expect(sent).toHaveBeenCalledExactlyOnceWith("steer");
    await waitFor(() => expect(canvas.getByRole("textbox")).toHaveFocus());
  },
};

// 没有人听的地方：真去取了也出不了这台机器。
const outside = "https://127.0.0.1:9/gate.png", seen = `先看这张。\n\n![闸机](${outside})\n\n再看下面。`;
const report: OutputItem = { id: "o", session: "s", turn: "t", kind: "report", title: "报告", state: "done" };

export const 外面的图点了才取: Story = {
  render: () => <>
    <MessageProse text={seen} />
    <OutputsProvider session="s" items={[report]} turns={[]}><OutputContentView item={report} content={{ type: "markdown", text: seen }} /><OutputContentView item={report} content={{ type: "image", src: outside, alt: "闸机" }} /></OutputsProvider>
    <QuestionRequest questions={[{ id: "q", from: { id: "site", name: "建站" }, title: "用哪张？", description: seen, options: [{ id: "a", label: "这张" }], state: "waiting" }]} />
  </>,
  play: async ({ canvas, canvasElement, userEvent }) => {
    const pictures = () => canvasElement.querySelectorAll("img").length, asked = canvas.getAllByRole("button", { name: "显示图片：闸机" });
    await expect(asked).toHaveLength(4);
    await expect(pictures()).toBe(0);
    await userEvent.click(asked[0]!);
    await expect(canvas.getAllByRole("button", { name: "显示图片：闸机" })).toHaveLength(3);
  },
};

export const 审阅先选结论才能交: Story = {
  render: () => <ReviewSubmit onSubmit={sent} />,
  play: async ({ canvas, userEvent }) => {
    sent.mockClear();
    for (const one of canvas.getAllByRole("radio")) await expect(one).not.toBeChecked();
    await expect(canvas.getByRole("button", { name: /提交审阅/ })).toBeDisabled();
    await expect(canvas.getByText("先选一个结论")).toBeVisible();
    canvas.getByRole("textbox").focus();
    await userEvent.keyboard("{Control>}{Enter}{/Control}");
    await expect(sent).not.toHaveBeenCalled();
    await userEvent.click(canvas.getByRole("radio", { name: /通过/ }));
    await userEvent.click(canvas.getByRole("button", { name: /提交审阅/ }));
    await expect(sent).toHaveBeenCalledExactlyOnceWith({ verdict: "approve", summary: "" });
  },
};

export const 应用要的权限由人来给: Story = {
  render: () => <CapabilityGate title="借书登记" onDecide={told} capabilities={[{ id: "store", kind: "storage", label: "存数据", state: "ask", required: true }, { id: "net", kind: "network", label: "联网", state: "ask" }]} />,
  play: async ({ canvas, userEvent }) => {
    told.mockClear();
    for (const one of canvas.getAllByRole("switch")) await expect(one).not.toBeChecked();
    await expect(canvas.getByRole("checkbox", { name: /记住/ })).not.toBeChecked();
    const open = canvas.getByRole("button", { name: /打开$/ });
    await expect(open).toBeDisabled();
    await userEvent.click(canvas.getByRole("switch", { name: "存数据" }));
    await userEvent.click(open);
    await expect(told).toHaveBeenCalledExactlyOnceWith({ store: true, net: false }, false);
  },
};
