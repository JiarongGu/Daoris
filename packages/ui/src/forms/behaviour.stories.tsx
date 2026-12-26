import type { Meta, StoryObj } from "@storybook/react-vite";
import { useState } from "react";
import { expect, fn, waitFor } from "storybook/test";
import { AttachmentEditor, Checkbox, Combobox, Field, InlineEdit, MultiSelect, NumberField, PasswordField, PinField, RadioGroup, SearchField, Select, Slider, Switch, TextField, TokenField } from "./index.ts";

export default { title: "分子/行为" } satisfies Meta;
type Story = StoryObj;

const change = fn(), commit = fn();
const cities = ["上海", "南京", "苏州", "杭州"].map((name) => ({ value: name, label: name }));
const listed = () => [...document.querySelectorAll<HTMLElement>('[role="option"]')];

export const 标签和说明接在输入框上: Story = {
  render: () => <Field label="名字" help="别人会看到" error="已经有人用了"><TextField defaultValue="春季" /></Field>,
  play: async ({ canvas, userEvent }) => {
    const input = canvas.getByRole("textbox", { name: "名字" });
    await userEvent.click(canvas.getByText("名字"));
    await expect(input).toHaveFocus();
    await expect(input).toBeInvalid();
    await expect(input).toHaveAccessibleDescription("已经有人用了");
  },
};

export const 搜索: Story = {
  render: () => <SearchField label="搜索资料" onSearch={change} delay={0} />,
  play: async ({ canvas, userEvent }) => {
    change.mockClear();
    const input = canvas.getByRole("searchbox", { name: "搜索资料" });
    await userEvent.type(input, "场地");
    await waitFor(() => expect(change).toHaveBeenLastCalledWith("场地"));
    await userEvent.keyboard("{Escape}");
    await expect(input).toHaveValue("");
    await expect(input).toHaveFocus();
  },
};

export const 数字: Story = {
  render: () => <NumberField aria-label="天数" defaultValue={12} min={0} max={100} onCommit={commit} />,
  play: async ({ canvas, userEvent }) => {
    commit.mockClear();
    const input = canvas.getByRole("spinbutton", { name: "天数" });
    await userEvent.click(input);
    await userEvent.keyboard("{ArrowUp}");
    await expect(input).toHaveValue("13");
    await userEvent.keyboard("{Shift>}{ArrowUp}{/Shift}");
    await expect(input).toHaveValue("23");
    await userEvent.clear(input);
    await userEvent.type(input, "20*3{Enter}");
    await expect(input).toHaveValue("60");
    await userEvent.clear(input);
    await userEvent.type(input, "500");
    await userEvent.tab();
    await expect(input).toHaveValue("100");
    await expect(commit).toHaveBeenLastCalledWith(100);
  },
};

export const 挑一个: Story = {
  render: () => <Field label="城市"><Select options={cities} defaultValue="上海" searchable={false} onChange={change} /></Field>,
  play: async ({ canvas, userEvent }) => {
    const box = canvas.getByRole("combobox", { name: /城市/ });
    box.focus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(box).toHaveAttribute("aria-expanded", "true"));
    await userEvent.keyboard("{ArrowDown}{Enter}");
    await expect(box).toHaveTextContent("南京");
    await waitFor(() => expect(box).toHaveAttribute("aria-expanded", "false"));
    await expect(box).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(box).toHaveAttribute("aria-expanded", "true"));
    await userEvent.keyboard("{End}{Escape}");
    await expect(box).toHaveTextContent("南京");
  },
};

export const 挑几个: Story = {
  render: () => <MultiSelect aria-label="城市" options={cities} defaultValue={["上海"]} />,
  play: async ({ canvas, userEvent }) => {
    const input = canvas.getByRole("combobox", { name: "城市" });
    await userEvent.click(input);
    await userEvent.type(input, "杭");
    await waitFor(() => expect(listed()).toHaveLength(1));
    await userEvent.keyboard("{Enter}");
    await expect(canvas.getByRole("button", { name: "移除 杭州" })).toBeInTheDocument();
    await userEvent.keyboard("{Backspace}");
    await expect(input).toHaveValue("");
    // 头一下只是指着它，再一下才去掉
    await userEvent.keyboard("{Backspace}");
    await expect(canvas.getByRole("button", { name: "移除 杭州" })).toBeInTheDocument();
    await userEvent.keyboard("{Backspace}");
    await expect(canvas.queryByRole("button", { name: "移除 杭州" })).toBeNull();
    await expect(canvas.getByRole("button", { name: "移除 上海" })).toBeInTheDocument();
  },
};

export const 边写边挑: Story = {
  render: () => <Combobox aria-label="城市" options={cities} onSelect={change} />,
  play: async ({ canvas, userEvent }) => {
    change.mockClear();
    const input = canvas.getByRole("combobox", { name: "城市" });
    await userEvent.type(input, "苏");
    await waitFor(() => expect(listed()).toHaveLength(1));
    await userEvent.keyboard("{ArrowDown}{Enter}");
    await expect(input).toHaveValue("苏州");
    await expect(change).toHaveBeenCalledTimes(1);
  },
};

export const 勾选和开关: Story = {
  render: () => <><Checkbox label="记住我" onChange={change} /><Switch label="联网" onChange={() => new Promise((ready) => { setTimeout(ready, 80); })} /></>,
  play: async ({ canvas, userEvent }) => {
    const check = canvas.getByRole("checkbox", { name: "记住我" }), turn = canvas.getByRole("switch", { name: "联网" });
    await userEvent.click(canvas.getByText("记住我"));
    await expect(check).toBeChecked();
    check.focus();
    await userEvent.keyboard(" ");
    await expect(check).not.toBeChecked();
    await userEvent.tab();
    await expect(turn).toHaveFocus();
    await userEvent.keyboard(" ");
    await waitFor(() => expect(turn).toBeChecked());
  },
};

export const 几条里选一: Story = {
  render: () => <RadioGroup aria-label="什么时候问我" defaultValue="auto" options={[{ value: "auto", label: "自动" }, { value: "off", label: "停用", disabled: true }, { value: "ask", label: "每次" }]} />,
  play: async ({ canvas, userEvent }) => {
    await userEvent.tab();
    await expect(canvas.getByRole("radio", { name: "自动" })).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    await expect(canvas.getByRole("radio", { name: "每次" })).toBeChecked();
  },
};

export const 滑杆: Story = {
  render: () => <Slider aria-label="音量" defaultValue={40} step={5} onCommit={commit} />,
  play: async ({ canvas, userEvent }) => {
    const thumb = canvas.getByRole("slider", { name: "音量" });
    thumb.focus();
    await userEvent.keyboard("{ArrowRight}");
    await expect(thumb).toHaveAttribute("aria-valuenow", "45");
    await userEvent.keyboard("{Home}");
    await expect(thumb).toHaveAttribute("aria-valuenow", "0");
    await userEvent.keyboard("{ArrowLeft}");
    await expect(thumb).toHaveAttribute("aria-valuenow", "0");
  },
};

export const 几个词: Story = {
  render: () => <TokenField aria-label="标签" defaultValue={["设计"]} />,
  play: async ({ canvas, userEvent }) => {
    const input = canvas.getByRole("textbox", { name: "标签" });
    await userEvent.type(input, "文档{Enter}");
    await expect(canvas.getByRole("button", { name: "移除 文档" })).toBeInTheDocument();
    await userEvent.type(input, "设计{Enter}");
    await expect(canvas.getAllByRole("button", { name: "移除 设计" })).toHaveLength(1);
    await userEvent.clear(input);
    await userEvent.click(input);
    await userEvent.paste("甲\n乙");
    await waitFor(() => expect(canvas.getByRole("button", { name: "移除 乙" })).toBeInTheDocument());
  },
};

export const 一格一位: Story = {
  render: () => <PinField aria-label="验证码" length={4} onComplete={commit} />,
  play: async ({ canvas, userEvent }) => {
    commit.mockClear();
    const [first] = canvas.getAllByRole("textbox");
    await userEvent.click(first!);
    await userEvent.keyboard("12");
    await userEvent.keyboard("{Backspace}");
    await userEvent.keyboard("345");
    await expect(commit).toHaveBeenLastCalledWith("1345");
  },
};

export const 看一眼密码: Story = {
  render: () => <PasswordField aria-label="密码" defaultValue="secret" />,
  play: async ({ canvas, userEvent }) => {
    const input = canvas.getByLabelText("密码");
    await expect(input).toHaveAttribute("type", "password");
    await userEvent.click(canvas.getByRole("button", { name: "显示密码" }));
    await expect(input).toHaveAttribute("type", "text");
  },
};

function Name() {
  const [name, setName] = useState("春季计划");
  return <InlineEdit value={name} label="名字" onCommit={setName} check={(next) => (next.includes("/") ? "不能有斜杠" : undefined)} />;
}

export const 就地改名: Story = {
  render: () => <Name />,
  play: async ({ canvas, userEvent }) => {
    await userEvent.click(canvas.getByRole("button", { name: /编辑名字/ }));
    const input = canvas.getByRole("textbox", { name: "名字" });
    await expect(input).toHaveFocus();
    await userEvent.clear(input);
    await userEvent.type(input, "a/b{Enter}");
    await expect(canvas.getByText("不能有斜杠")).toBeInTheDocument();
    await userEvent.clear(input);
    await userEvent.type(input, "秋季计划{Enter}");
    await waitFor(() => expect(canvas.getByRole("button", { name: /编辑名字/ })).toHaveTextContent("秋季计划"));
    await waitFor(() => expect(canvas.getByRole("button", { name: /编辑名字/ })).toHaveFocus());
    await userEvent.keyboard("{Enter}");
    await userEvent.keyboard("不要{Escape}");
    await expect(canvas.getByRole("button", { name: /编辑名字/ })).toHaveTextContent("秋季计划");
  },
};

export const 改名被拒不缠人: Story = {
  render: () => <><InlineEdit value="旧名字" label="名字" onCommit={(next) => { commit(next); return Promise.reject(new Error("改名没成功")); }} /><input aria-label="别的框" /></>,
  play: async ({ canvas, userEvent }) => {
    commit.mockClear();
    await userEvent.click(canvas.getByRole("button", { name: /编辑名字/ }));
    await userEvent.keyboard("新名字{Enter}");
    await expect(await canvas.findByRole("alert")).toHaveTextContent("改名没成功");
    const other = canvas.getByRole("textbox", { name: "别的框" }), name = canvas.getByRole("textbox", { name: "名字" });
    await userEvent.click(other);
    await userEvent.keyboard("打在别处");
    await expect(other).toHaveValue("打在别处");
    await expect(name).toHaveValue("新名字");
    await expect(commit).toHaveBeenCalledTimes(1);
    // 点别处时才交出去、又被拒的，也不把焦点抢回来
    await userEvent.clear(name);
    await userEvent.type(name, "再换一个");
    await userEvent.click(other);
    await waitFor(() => expect(commit).toHaveBeenLastCalledWith("再换一个"));
    await expect(await canvas.findByRole("alert")).toBeVisible();
    await expect(other).toHaveFocus();
  },
};

export const 不能用的原因总看得到: Story = {
  render: () => <><Switch label="允许联网" description="能打开外面的网页" disabledReason="这台机器不让联网" /><Checkbox label="记住我" description="三十天" disabledReason="先登录" /></>,
  play: async ({ canvas }) => {
    await expect(canvas.getByRole("switch", { name: /允许联网/ })).toHaveAccessibleDescription("这台机器不让联网");
    await expect(canvas.getByRole("checkbox", { name: /记住我/ })).toHaveAccessibleDescription("先登录");
  },
};

export const 同名的附件都收: Story = {
  render: () => <AttachmentEditor items={[{ id: "1", name: "image.png", size: 10, type: "image/png", kind: "image" }]} onAdd={commit} />,
  play: async ({ canvas, canvasElement, userEvent }) => {
    commit.mockClear();
    await userEvent.click(canvas.getByRole("button", { name: /选文件|浏览|选择/ }));
    const shot = (text: string) => new File([text], "image.png", { type: "image/png" });
    await userEvent.upload(canvasElement.querySelector<HTMLInputElement>("input[type=file]") ?? document.querySelector<HTMLInputElement>("input[type=file]")!, [shot("第二张"), shot("第三张，不一样")]);
    await waitFor(() => expect(commit).toHaveBeenCalled());
    await expect(commit.mock.lastCall![0]).toHaveLength(2);
  },
};
