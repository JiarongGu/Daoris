import type { Meta } from "@storybook/react-vite";
import { Desk } from "./demo/Desk.tsx";
import { Kinds as KindsScene } from "./demo/Kinds.tsx";
import { Workshop as WorkshopScene } from "./demo/Workshop.tsx";
import "./demo/demo.css";

export default {
  title: "组织/扩展面板", id: "displays",
  decorators: [(Story) => <div className="du-displays-demo"><Story /></div>],
} satisfies Meta;

export const Live = { name: "实时面板", render: () => <Desk /> };
export const Kinds = { name: "常见的块", render: () => <KindsScene /> };
export const Workshop = { name: "自定义与出错", render: () => <WorkshopScene /> };
