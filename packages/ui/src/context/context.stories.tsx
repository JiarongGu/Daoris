import type { Meta } from "@storybook/react-vite";
import { ContinuityDemo } from "./demo/continuity.tsx";
import { InstructionsDemo } from "./demo/instructions.tsx";
import { DemoStand } from "./demo/kit.tsx";
import { KnowledgeDemo } from "./demo/knowledge.tsx";
import { MemoryDemo } from "./demo/memory.tsx";
import { ProjectsDemo } from "./demo/projects.tsx";
import { RailDemo } from "./demo/rail.tsx";
import { ResearchDemo } from "./demo/research.tsx";
import { WindowDemo } from "./demo/window.tsx";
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
