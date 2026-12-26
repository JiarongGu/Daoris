import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { NavigationProvider } from "./index.ts";
import { CollectionsPage } from "./demo/collections.tsx";
import { CommandsPage } from "./demo/commands.tsx";
import { Said } from "./demo/kit.tsx";
import { OverlaysPage } from "./demo/overlays.tsx";
import { PathsPage } from "./demo/paths.tsx";
import { TabsPage } from "./demo/tabs.tsx";
import { WindowPage } from "./demo/window.tsx";
import "./demo/demo.css";

const say = action("宿主收到");
export default {
  title: "组织/导航与浮层", id: "navigation",
  decorators: [(Story, { parameters }) => <NavigationProvider><Said value={say}><div className="du-navigation-scope du-navigation-demo" data-page={parameters.page}><main><Story /></main></div></Said></NavigationProvider>],
} satisfies Meta;

export const Window = { parameters: { page: "window" }, name: "完整窗口", render: () => <WindowPage /> };
export const Tabs = { parameters: { page: "tabs" }, name: "标签与分栏", render: () => <TabsPage /> };
export const Collections = { parameters: { page: "collections" }, name: "树与列表", render: () => <CollectionsPage /> };
export const Overlays = { parameters: { page: "overlays" }, name: "菜单与浮层", render: () => <OverlaysPage /> };
export const Commands = { parameters: { page: "commands" }, name: "命令与快捷键", render: () => <CommandsPage /> };
export const Paths = { parameters: { page: "paths" }, name: "路径与进度", render: () => <PathsPage /> };
