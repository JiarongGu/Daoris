import type { Meta } from "@storybook/react-vite";
import { ContinuityDemo } from "./demo/ContinuityDemo.tsx";
import { InstructionsDemo } from "./demo/InstructionsDemo.tsx";
import { DemoStand } from "./demo/Kit.tsx";
import { KnowledgeDemo } from "./demo/KnowledgeDemo.tsx";
import { MemoryDemo } from "./demo/MemoryDemo.tsx";
import { ProjectsDemo } from "./demo/ProjectsDemo.tsx";
import { RailDemo } from "./demo/RailDemo.tsx";
import { ResearchDemo } from "./demo/ResearchDemo.tsx";
import { WindowDemo } from "./demo/WindowDemo.tsx";
import "./demo/demo.css";

export default {
  title: "组织/项目与记忆", id: "context",
  decorators: [(Story) => <div className="du-context du-context-demo"><DemoStand><div className="du-context-demo-pieces"><Story /></div></DemoStand></div>],
} satisfies Meta;

export const Projects = { name: "项目", render: () => <ProjectsDemo /> };
export const Rail = { name: "侧栏", render: () => <RailDemo /> };
export const Instructions = { name: "指令", render: () => <InstructionsDemo /> };
export const Knowledge = { name: "知识", render: () => <KnowledgeDemo /> };
export const Window = { name: "上下文", render: () => <WindowDemo /> };
export const Memory = { name: "记忆", render: () => <MemoryDemo /> };
export const Continuity = { name: "长期连续", render: () => <ContinuityDemo /> };
export const Research = { name: "研究", render: () => <ResearchDemo /> };
