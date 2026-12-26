import type { Meta, StoryObj } from "@storybook/react-vite";
import { useRef, useState } from "react";
import { expect, fn, waitFor } from "storybook/test";
import { Conversation, ConversationFlow, ConversationHeader, ConversationList, useReadingPlace, type ConversationEntry, type ConversationFlowHandle } from "./index.ts";

export default { title: "组织/对话/行为" } satisfies Meta;
type Story = StoryObj;

const me = { id: "me", name: "林未", kind: "person" as const }, bot = { id: "bot", name: "算筹" };
const line = "夜间开放的客流先看闸机的进出，再看借阅台的记录，两边差得多的那几天单独查。";
const said = (id: string, who: typeof me | typeof bot, text: string, state?: "streaming"): ConversationEntry => ({ id, kind: "message", at: 1_766_700_000_000, message: { id, from: who, text, ...(state ? { state } : {}) } });
const past = (name: string, count: number) => Array.from({ length: count }, (_, n) => [said(`${name}${n}q`, me, `${name} 的第 ${n} 问`), said(`${name}${n}a`, bot, `${name} 的第 ${n} 答。${line}\n\n${line}`)]).flat();
const paragraphs = (count: number) => Array.from({ length: count }, (_, n) => `写到第 ${n} 段。${line}`).join("\n\n");

let turn: (how: (now: readonly ConversationEntry[]) => ConversationEntry[]) => void;
const write = (id: string, text: string, state?: "streaming") => turn((now) => [...now.filter((one) => one.id !== id), said(id, bot, text, state)]);
const follows = fn();

function Talk({ start }: { start: readonly ConversationEntry[] }) {
  const [entries, setEntries] = useState<ConversationEntry[]>([...start]);
  turn = (how) => setEntries((now) => how(now));
  return <div style={{ height: 480, width: 640, display: "grid" }}><Conversation><ConversationFlow entries={entries} onFollowingChange={follows} /></Conversation></div>;
}

const view = (canvasElement: HTMLElement) => canvasElement.querySelector<HTMLElement>(".du-conversation-flow-room")!;
const left = (room: HTMLElement) => Math.round(room.scrollHeight - room.clientHeight - room.scrollTop);
/** 滚轮往上转：先有滚轮，再有滚动，和真的一样。 */
const up = (room: HTMLElement, by: number) => { room.dispatchEvent(new WheelEvent("wheel", { deltaY: -by, bubbles: true, cancelable: true })); room.scrollTop -= by; };

export const 在底部就跟着往下写: Story = {
  render: () => <Talk start={past("旧话", 8)} />,
  play: async ({ canvas, canvasElement, userEvent }) => {
    const room = view(canvasElement);
    await waitFor(() => expect(left(room)).toBeLessThan(2));
    for (const count of [2, 6, 12]) {
      write("new", paragraphs(count), "streaming");
      await canvas.findByText(new RegExp(`写到第 ${count - 1} 段`));
      await waitFor(() => expect(left(room)).toBeLessThan(2));
    }
    // 往上看的人不被带走：读着的那一行不动，下面接着写
    up(room, 700);
    const reading = await waitFor(() => { const box = room.getBoundingClientRect(), found = [...room.querySelectorAll("p")].find((one) => one.getBoundingClientRect().top > box.top + 60); expect(found).toBeDefined(); return found!; });
    await canvas.findByRole("button", { name: /回到最新|条新内容/ });
    const stood = reading.getBoundingClientRect().top;
    write("new", paragraphs(30), "streaming");
    await canvas.findByText(/写到第 29 段/);
    await waitFor(() => expect(left(room)).toBeGreaterThan(1200));
    await expect(Math.abs(reading.getBoundingClientRect().top - stood)).toBeLessThan(2);
    // 回去以后又跟着写
    await userEvent.click(canvas.getByRole("button", { name: /回到最新|条新内容/ }));
    await waitFor(() => expect(left(room)).toBeLessThan(2), { timeout: 3000 });
    write("new", paragraphs(34), "streaming");
    await canvas.findByText(/写到第 33 段/);
    await waitFor(() => expect(left(room)).toBeLessThan(2), { timeout: 3000 });
  },
};

export const 下面的输入栏变高变矮还跟着: Story = {
  render: () => <Talk start={past("旧话", 1)} />,
  play: async ({ canvas, canvasElement }) => {
    const room = view(canvasElement), box = room.closest<HTMLElement>("[style*='height: 480px']")!;
    await waitFor(() => expect(left(room)).toBeLessThan(2));
    // 刚说的话停在顶上，下面空着等回答
    turn((now) => [...now, said("asked", me, "再算一遍")]);
    await canvas.findByText("再算一遍");
    await waitFor(() => expect(left(room)).toBeLessThan(2), { timeout: 3000 });
    // 刚发出去的那一下平滑滚动，过一会儿才算完
    await new Promise((done) => setTimeout(done, 1000));
    follows.mockClear();
    for (const height of [430, 480]) {
      box.style.height = `${height}px`;
      // 变高时浏览器当场把位置压回能到的地方，还可能赶在别的事之前就报一次滚动。那不是人往上翻
      if (height > 430) await expect(left(room)).toBe(0);
      room.dispatchEvent(new Event("scroll"));
      await new Promise((done) => setTimeout(done, 60));
    }
    write("new", paragraphs(12), "streaming");
    await canvas.findByText(/写到第 11 段/);
    await waitFor(() => expect(left(room)).toBeLessThan(2), { timeout: 3000 });
    await expect(follows).not.toHaveBeenCalledWith(false);
  },
};

export const 边写边出: Story = {
  render: () => <Talk start={past("旧话", 1)} />,
  play: async ({ canvas, canvasElement }) => {
    const row = () => canvasElement.querySelector<HTMLElement>('[data-entry="new"]')!, before = canvas.getByText(/旧话 的第 0 答/);
    write("new", "先说结论：**周五", "streaming");
    // 没写完的加粗照写完的样子显示，不露出星号
    await waitFor(() => expect(row().querySelector("strong")).toHaveTextContent("周五"));
    await expect(row()).not.toHaveTextContent("**");
    await expect(row().querySelector("[aria-busy='true']")).not.toBeNull();
    write("new", "先说结论：**周五和周六**留着。\n\n```ts\nconst nights = 2;", "streaming");
    await waitFor(() => expect(row().querySelector("pre")).toHaveTextContent("const nights = 2;"));
    await expect(row().querySelector("strong")).toHaveTextContent("周五和周六");
    write("new", "先说结论：**周五和周六**留着。\n\n```ts\nconst nights = 2;\n```\n\n其余三晚恢复原样。");
    await waitFor(() => expect(row()).toHaveTextContent("其余三晚恢复原样"));
    await waitFor(() => expect(row().querySelector("[aria-busy='true']")).toBeNull());
    await expect(row()).not.toHaveTextContent("```");
    // 写完了才有能对它做的事；先前的回答一直是同一个，没有重画过
    await expect(row().querySelector("button[aria-label*='复制']")).not.toBeNull();
    await expect(canvas.getByText(/旧话 的第 0 答/)).toBe(before);
  },
};

const talks = { a: past("甲", 12), b: past("乙", 12) };
function Two() {
  const flow = useRef<ConversationFlowHandle>(null), [at, setAt] = useState<"a" | "b">("a"), folds = useReadingPlace(flow, at);
  return <div style={{ height: 480, width: 900, display: "grid", gridTemplateColumns: "240px 1fr" }}>
    <ConversationList items={[{ id: "a", title: "客流怎么算", at: 2 }, { id: "b", title: "值守的费用", at: 1 }]} current={at} onOpen={(id) => setAt(id as "a")} />
    <Conversation><ConversationFlow key={at} ref={flow} folds={folds} entries={talks[at]} /></Conversation>
  </div>;
}

export const 切走再回来还在那一行: Story = {
  render: () => <Two />,
  play: async ({ canvas, canvasElement, userEvent }) => {
    await waitFor(() => expect(left(view(canvasElement))).toBeLessThan(2));
    up(view(canvasElement), 900);
    const top = () => { const room = view(canvasElement).getBoundingClientRect().top, found = [...view(canvasElement).querySelectorAll("p")].find((one) => one.getBoundingClientRect().bottom > room + 60)!; return { text: found.textContent, at: Math.round(found.getBoundingClientRect().top - room) }; };
    await canvas.findByRole("button", { name: "回到最新" });
    const was = top();
    await userEvent.click(canvas.getByTitle("值守的费用"));
    await canvas.findByText(/乙 的第 11 答/);
    await expect(canvas.queryByText(/甲 的第 11 答/)).toBeNull();
    await waitFor(() => expect(left(view(canvasElement))).toBeLessThan(2));
    await userEvent.click(canvas.getByTitle("客流怎么算"));
    await canvas.findByText(/甲 的第 11 答/);
    await waitFor(() => { const now = top(); expect(now.text).toBe(was.text); expect(Math.abs(now.at - was.at)).toBeLessThan(2); });
  },
};

const rename = fn();
let answer: (error?: Error) => void;
function Named() {
  const [title, setTitle] = useState("客流怎么算");
  return <><ConversationHeader title={title} onRename={(next) => { rename(next); return new Promise<void>((done, fail) => { answer = (error) => { if (error) fail(error); else { setTitle(next); done(); } }; }); }} /><input aria-label="接着说" /></>;
}

export const 改对话的名字: Story = {
  render: () => <Named />,
  play: async ({ canvas, userEvent }) => {
    rename.mockClear();
    const title = () => canvas.getByRole("button", { name: /客流|闸机|借阅/ }), field = () => canvas.getByRole("textbox", { name: "对话的名字" }), other = canvas.getByRole("textbox", { name: "接着说" });
    title().focus();
    await userEvent.keyboard("{F2}");
    await expect(field()).toHaveFocus();
    await userEvent.keyboard("闸机的数{Enter}");
    await expect(rename).toHaveBeenCalledExactlyOnceWith("闸机的数");
    answer(new Error("名字没存成"));
    await expect(await canvas.findByRole("alert")).toHaveTextContent("名字没存成");
    await expect(field()).toHaveValue("闸机的数");
    // 被拒了还能走开，字打到别处去
    await userEvent.click(other);
    await userEvent.keyboard("先不改");
    await expect(other).toHaveValue("先不改");
    await expect(rename).toHaveBeenCalledTimes(1);
    // 再按一次回车，等的时候去了别处：存好了也不把人叫回来
    await userEvent.click(field());
    await userEvent.keyboard("{Enter}");
    await expect(rename).toHaveBeenCalledTimes(2);
    await userEvent.click(other);
    answer();
    await waitFor(() => expect(title()).toHaveTextContent("闸机的数"));
    await userEvent.keyboard("，再看看");
    await expect(other).toHaveValue("先不改，再看看");
    // 点到别处就算改完，焦点留在别处
    await userEvent.click(title());
    await userEvent.keyboard("借阅台的数");
    await userEvent.click(other);
    await expect(rename).toHaveBeenLastCalledWith("借阅台的数");
    answer();
    await waitFor(() => expect(title()).toHaveTextContent("借阅台的数"));
    await userEvent.keyboard("。");
    await expect(other).toHaveValue("先不改，再看看。");
    // 用键盘改完，焦点回到标题上
    await userEvent.click(title());
    await userEvent.keyboard("不要{Escape}");
    await waitFor(() => expect(title()).toHaveFocus());
    await expect(title()).toHaveTextContent("借阅台的数");
  },
};
