import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { ConversationProvider } from "./index.ts";
import { DetailsPage } from "./demo/DetailsPage.tsx";
import { LiveDemo } from "./demo/LiveDemo.tsx";
import { EdgesPage, MessagesPage, TeamworkPage, ToolsPage } from "./demo/Pieces.tsx";
import { ReadingPage } from "./demo/ReadingPage.tsx";
import "./demo/demo.css";

const say = action("宿主收到");
export default {
  title: "组织/对话", id: "conversation",
  decorators: [(Story, { parameters }) => <ConversationProvider><div className="du-conversation-demo" data-page={parameters.page}><main><Story /></main></div></ConversationProvider>],
} satisfies Meta;

export const Live = { parameters: { page: "live" }, name: "完整对话", render: () => <LiveDemo onSay={say} /> };
export const Reading = { parameters: { page: "reading" }, name: "长问答", render: () => <ReadingPage onSay={say} /> };
export const Messages = { parameters: { page: "messages" }, name: "消息与推理", render: () => <MessagesPage onSay={say} /> };
export const Tools = { parameters: { page: "tools" }, name: "工具与询问", render: () => <ToolsPage onSay={say} /> };
export const Team = { parameters: { page: "team" }, name: "交接与协作", render: () => <TeamworkPage onSay={say} /> };
export const Details = { parameters: { page: "details" }, name: "旁边栏", render: () => <DetailsPage onSay={say} /> };
export const Edges = { parameters: { page: "edges" }, name: "边界状态", render: () => <EdgesPage onSay={say} /> };
