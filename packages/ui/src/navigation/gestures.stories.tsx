import type { Meta, StoryObj } from "@storybook/react-vite";
import { useState } from "react";
import { expect, fn } from "storybook/test";
import { dragBy } from "../../tests/pointer.ts";
import { Grip } from "../foundation/Grip.tsx";
import { useReorder } from "../foundation/reorder.ts";
import { moveItem } from "../foundation/utils.ts";
import { ResizeEdge } from "./layout/ResizeEdge.tsx";

export default { title: "分子/调整先后和宽窄" } satisfies Meta;

const told = fn();
let leave: (name: string) => void;
function Order({ quiet }: { quiet?: boolean }) {
  const [names, setNames] = useState(["海报", "邀请函", "摊位图", "致谢"]);
  leave = name => setNames(old => old.filter(one => one !== name));
  const order = useReorder<HTMLUListElement>({ keys: names, name: at => names[at]!, onMove: (from, to) => { told(names[from], names[to]); setNames(moveItem(names, from, to)); } });
  return <ul {...order.box} aria-label="材料" style={{ width: 260 }}>
    {names.map((name, at) => <li key={name} {...order.item(at)} style={{ display: "flex", alignItems: "center", gap: "var(--du-space-2)", height: 36, background: "var(--du-surface)", ...order.item(at).style }}>
      <Grip quiet={quiet} {...order.handle(at)} />{name}
    </li>)}
  </ul>;
}

function Edge() {
  const [width, setWidth] = useState(200);
  return <div style={{ display: "flex", width: 480, height: 120, border: "1px solid var(--du-line)" }}>
    <div style={{ width, padding: "var(--du-space-3)" }}>{width}</div>
    <ResizeEdge line upright label="左栏宽度" value={width} min={120} max={320} onChange={setWidth} onReset={() => setWidth(200)} />
  </div>;
}

type Story = StoryObj;
export const 先后: Story = { render: () => <Order /> };
export const 把手平时不显: Story = { render: () => <Order quiet /> };
export const 宽窄: Story = { render: () => <Edge /> };

const names = (list: HTMLElement) => [...list.children].map(item => item.textContent);

export const 按键调先后: Story = {
  render: () => <Order />,
  play: async ({ canvas, userEvent }) => {
    const list = canvas.getByRole("list", { name: "材料" }), grips = () => canvas.getAllByRole("button");
    grips()[0]!.focus();
    await userEvent.keyboard("{ArrowDown}");
    await expect(names(list)).toEqual(["邀请函", "海报", "摊位图", "致谢"]);
    await expect(grips()[1]).toHaveFocus();
    await userEvent.keyboard("{End}");
    await expect(names(list)).toEqual(["邀请函", "摊位图", "致谢", "海报"]);
    await userEvent.keyboard("{ArrowDown}");
    await expect(names(list)).toEqual(["邀请函", "摊位图", "致谢", "海报"]);
  },
};

export const 拖着调先后: Story = {
  render: () => <Order />,
  play: async ({ canvas }) => {
    const list = canvas.getByRole("list", { name: "材料" }), grip = () => canvas.getAllByRole("button")[0]!;
    await dragBy(grip(), 0, 72);
    await expect(names(list)).toEqual(["邀请函", "摊位图", "海报", "致谢"]);
    await dragBy(grip(), 0, 72, { escape: true });
    await expect(names(list)).toEqual(["邀请函", "摊位图", "海报", "致谢"]);
    await dragBy(grip(), 0, 36, { touch: true });
    await expect(names(list)).toEqual(["摊位图", "邀请函", "海报", "致谢"]);
  },
};

export const 拿着时单子变了: Story = {
  render: () => <Order />,
  play: async ({ canvas }) => {
    told.mockClear();
    const list = canvas.getByRole("list", { name: "材料" }), grips = () => canvas.getAllByRole("button");
    await dragBy(grips()[3]!, 0, -72, { midway: () => leave("海报") });
    await expect(names(list)).toEqual(["邀请函", "致谢", "摊位图"]);
    await expect(told).toHaveBeenCalledExactlyOnceWith("致谢", "摊位图");
    await dragBy(grips()[2]!, 0, -72, { midway: () => leave("摊位图") });
    await expect(names(list)).toEqual(["邀请函", "致谢"]);
    await expect(told).toHaveBeenCalledTimes(1);
  },
};

export const 拉边线: Story = {
  render: () => <Edge />,
  play: async ({ canvas, userEvent }) => {
    const edge = canvas.getByRole("separator", { name: "左栏宽度" });
    await dragBy(edge, 40, 0);
    await expect(edge).toHaveAttribute("aria-valuenow", "240");
    await dragBy(edge, 60, 0, { escape: true });
    await expect(edge).toHaveAttribute("aria-valuenow", "240");
    await dragBy(edge, 400, 0);
    await expect(edge).toHaveAttribute("aria-valuenow", "320");
    edge.focus();
    await userEvent.keyboard("{ArrowLeft}");
    await expect(edge).toHaveAttribute("aria-valuenow", "304");
    await userEvent.keyboard("{Home}");
    await expect(edge).toHaveAttribute("aria-valuenow", "120");
    await userEvent.dblClick(edge);
    await expect(edge).toHaveAttribute("aria-valuenow", "200");
  },
};
