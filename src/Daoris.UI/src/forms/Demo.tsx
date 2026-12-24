import { useCallback, useState } from "react";
import type { ComponentType } from "react";
import { Segmented } from "./index.ts";
import type { ChangeMeta } from "./index.ts";
import { ChoicesDemo, CombinedDemo, InputsDemo } from "./demo/Controls.tsx";
import { LogProvider } from "./demo/parts.tsx";
import { ProjectDemo } from "./demo/Project.tsx";
import { StatesDemo } from "./demo/States.tsx";
import { AttachDemo, ComposeDemo, RichDemo, SelectionDemo } from "./demo/Writing.tsx";
import "./demo/demo.css";

const pages = {
  form: ["完整表单", ProjectDemo],
  inputs: ["输入", InputsDemo],
  choices: ["选择", ChoicesDemo],
  combined: ["组合", CombinedDemo],
  rich: ["富文本", RichDemo],
  attach: ["附件", AttachDemo],
  compose: ["撰写", ComposeDemo],
  selection: ["多选", SelectionDemo],
  states: ["状态边界", StatesDemo],
} satisfies Record<string, [string, ComponentType]>;

type Page = keyof typeof pages;

/** 表单与输入的示例。底部一行是最近一次事件：谁、为什么、交出了什么。 */
export default function FormsDemo() {
  const [page, setPage] = useState<Page>("form");
  const [event, setEvent] = useState<{ name: string; reason: string; value: string } | null>(null);
  const say = useCallback((name: string, value: unknown, meta?: ChangeMeta) => {
    setEvent({ name, reason: meta?.reason ?? "", value: typeof value === "string" ? value : JSON.stringify(value) });
  }, []);
  const Shown = pages[page][1];
  return (
    <div className="du-forms-demo">
      <div className="du-forms-demo-nav">
        <Segmented<Page>
          aria-label="示例"
          value={page}
          onValueChange={(next) => {
            setPage(next);
            setEvent(null);
          }}
          options={(Object.keys(pages) as Page[]).map((value) => ({ value, label: pages[value][0] }))}
        />
      </div>
      <LogProvider value={say}>
        <Shown />
      </LogProvider>
      {page === "form" || page === "states" ? null : (
        <div className="du-forms-demo-log" aria-hidden="true">
          <b>{event ? `${event.name}${event.reason ? ` · ${event.reason}` : ""}` : "事件"}</b>
          <code>{event ? event.value : "动一动上面的控件"}</code>
        </div>
      )}
    </div>
  );
}
