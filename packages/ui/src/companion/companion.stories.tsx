import type { Meta } from "@storybook/react-vite";
import { Desk } from "./demo/Desk.tsx";
import { GatherStates, ReturnStates, RewriteStates } from "./demo/States.tsx";
import "./demo/demo.css";

export default {
  title: "组织/桌面助手", id: "companion",
  decorators: [(Story) => <div className="du-companion-demo"><Story /></div>],
} satisfies Meta;

export const Walk = { name: "走一遍", render: () => <Desk /> };
export const Gather = { name: "取材", render: () => <GatherStates /> };
export const Rewrite = { name: "改写与放回", render: () => <RewriteStates /> };
export const Back = { name: "回到会话", render: () => <ReturnStates /> };
