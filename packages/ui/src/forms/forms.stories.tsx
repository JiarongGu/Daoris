import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { ChoicesDemo, CombinedDemo, InputsDemo } from "./demo/Controls.tsx";
import { LogProvider } from "./demo/parts.tsx";
import { ProjectDemo } from "./demo/Project.tsx";
import { StatesDemo } from "./demo/States.tsx";
import { AttachDemo, ComposeDemo, RichDemo, SelectionDemo } from "./demo/Writing.tsx";
import "./demo/demo.css";

export default {
  title: "表单与输入", id: "forms",
  decorators: [(Story) => <LogProvider value={action("宿主收到")}><div className="du-forms-demo"><Story /></div></LogProvider>],
} satisfies Meta;

export const Form = { name: "完整表单", render: () => <ProjectDemo /> };
export const Inputs = { name: "输入", render: () => <InputsDemo /> };
export const Choices = { name: "选择", render: () => <ChoicesDemo /> };
export const Combined = { name: "组合", render: () => <CombinedDemo /> };
export const Rich = { name: "富文本", render: () => <RichDemo /> };
export const Attach = { name: "附件", render: () => <AttachDemo /> };
export const Compose = { name: "撰写", render: () => <ComposeDemo /> };
export const Selection = { name: "多选", render: () => <SelectionDemo /> };
export const States = { name: "状态边界", render: () => <StatesDemo /> };
