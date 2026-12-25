import type { Meta } from "@storybook/react-vite";
import Desk from "./Desk.tsx";

export default { title: "页面/工作中的会话", id: "desk" } satisfies Meta;

export const Working = { name: "工作中的会话", render: () => <Desk /> };
