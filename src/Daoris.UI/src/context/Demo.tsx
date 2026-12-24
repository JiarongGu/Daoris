import { useState } from "react";
import "../foundation/base.css";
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

/* 每一组的完整用法在 demo/ 里，宿主要做的事都写成了回调。这里只负责切换。 */
const sections = [
  ["projects", "项目", ProjectsDemo],
  ["rail", "侧栏", RailDemo],
  ["instructions", "指令", InstructionsDemo],
  ["knowledge", "知识", KnowledgeDemo],
  ["window", "上下文", WindowDemo],
  ["memory", "记忆", MemoryDemo],
  ["continuity", "长期连续", ContinuityDemo],
  ["research", "研究", ResearchDemo],
] as const;

export default function ContextDemo({ initialSection }: { initialSection?: string }) {
  const [at, setAt] = useState<(typeof sections)[number][0]>(() => sections.find(([id]) => id === initialSection)?.[0] ?? "projects");
  const Now = sections.find(([id]) => id === at)![2];
  return (
    <div className="du-context du-context-demo">
      <nav aria-label="示例">
        {sections.map(([id, label]) => <button key={id} type="button" aria-current={id === at ? "page" : undefined} onClick={(event) => { setAt(id); event.currentTarget.scrollIntoView({ block: "nearest", inline: "center" }); }}>{label}</button>)}
      </nav>
      <DemoStand><div className="du-context-demo-pieces" key={at}><Now /></div></DemoStand>
    </div>
  );
}
