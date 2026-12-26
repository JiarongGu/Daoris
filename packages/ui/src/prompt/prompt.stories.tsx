import type { Meta } from "@storybook/react-vite";
import { Bench as BenchPage } from "./demo/Bench.tsx";
import { Beginning, Carrying, Choosing, Lining, Speaking, Suggesting } from "./demo/Boards.tsx";
import { Fields as FieldsPage } from "./demo/Fields.tsx";
import "./styles/demo.css";

export default {
  title: "组织/输入与模型", id: "prompt",
  decorators: [(Story) => <div className="du-prompt-demo"><Story /></div>],
} satisfies Meta;

export const Bench = { name: "整条输入栏", render: () => <BenchPage /> };
export const Begin = { name: "开始与任务", render: () => <Beginning /> };
export const Choose = { name: "模型与权限", render: () => <Choosing /> };
export const Carry = { name: "附件与上下文", render: () => <Carrying /> };
export const Line = { name: "排队与送达", render: () => <Lining /> };
export const Speak = { name: "语音", render: () => <Speaking /> };
export const Suggest = { name: "建议与历史", render: () => <Suggesting /> };
export const Fields = { name: "收件人与字段", render: () => <FieldsPage /> };
