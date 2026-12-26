import type { Meta } from "@storybook/react-vite";
import { AppsScene } from "./demo/apps.tsx";
import { BrowserScene } from "./demo/browser.tsx";
import { LibraryScene } from "./demo/library.tsx";
import { CallRecorder } from "./demo/shell.tsx";
import { SlidesScene } from "./demo/slides.tsx";
import { StatesScene } from "./demo/states.tsx";
import { WorkbenchScene } from "./demo/workbench.tsx";
import "./demo/demo.css";

const full = { parameters: { full: true } };
export default {
  title: "组织/产物与预览", id: "artifacts",
  decorators: [(Story, { parameters }) => <CallRecorder><div className="du-artifacts-demo" data-full={parameters.full || undefined}><div className="du-artifacts-demo-body"><Story /></div></div></CallRecorder>],
} satisfies Meta;

export const Workbench = { ...full, name: "工作台", render: () => <WorkbenchScene /> };
export const Library = { name: "产物库与模板", render: () => <LibraryScene /> };
export const Slides = { ...full, name: "幻灯片", render: () => <SlidesScene /> };
export const Browser = { ...full, name: "浏览器", render: () => <BrowserScene /> };
export const Apps = { name: "应用与权限", render: () => <AppsScene /> };
export const States = { name: "各种情形", render: () => <StatesScene /> };
