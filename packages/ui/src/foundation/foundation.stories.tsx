import type { Meta } from "@storybook/react-vite";
import { ToastProvider } from "./index.ts";
import { ControlsChapter } from "./demo/ControlsChapter.tsx";
import { DesignChapter } from "./demo/DesignChapter.tsx";
import { DisplayChapter } from "./demo/DisplayChapter.tsx";
import { FeedbackChapter } from "./demo/FeedbackChapter.tsx";
import "./demo/demo.css";

export default {
  title: "原子/基础", id: "foundation",
  decorators: [(Story) => <ToastProvider><div className="du-foundation-demo"><Story /></div></ToastProvider>],
} satisfies Meta;

export const Design = { name: "颜色、文字与图标", render: () => <DesignChapter /> };
export const Controls = { name: "按钮", render: () => <ControlsChapter /> };
export const Display = { name: "身份、状态与信息", render: () => <DisplayChapter /> };
export const Feedback = { name: "反馈、加载与空白", render: () => <FeedbackChapter /> };
