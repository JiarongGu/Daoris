import { NativeSelect } from "../../foundation/input.tsx";
import { createContext, use, useCallback, useMemo, useState, type ReactNode } from "react";
import { cx } from "../core/foundation.ts";

/* 示例外壳：分段、回调记录和假装要等一会儿的宿主。 */

export const wait = (milliseconds: number) => new Promise<void>((done) => { setTimeout(done, milliseconds); });

let serial = 0;
export const newId = (prefix: string) => `${prefix}-${serial += 1}`;

interface Call { id: number; name: string; description: string }
interface CallLog { calls: readonly Call[]; log: (name: string, detail?: string) => void }
const Calls = createContext<CallLog>({ calls: [], log: () => undefined });

export function CallRecorder({ children }: { children: ReactNode }) {
  const [calls, setCalls] = useState<readonly Call[]>([]);
  const log = useCallback((name: string, detail = "") => setCalls((old) => [{ id: serial += 1, name, description: detail }, ...old].slice(0, 40)), []);
  return <Calls value={useMemo(() => ({ calls, log }), [calls, log])}>{children}</Calls>;
}

/** 组件报来的每一次回调，示例都记一笔。 */
export const useLog = () => use(Calls).log;

export function CallStrip() {
  const { calls } = use(Calls);
  const [open, setOpen] = useState(false);
  const last = calls[0];
  return (
    <footer className="du-artifacts-demo-calls">
      {open && (
        <ol aria-label="回调记录">
          {calls.map((call) => <li key={call.id}><code>{call.name}</code><span>{call.description}</span></li>)}
        </ol>
      )}
      <button type="button" aria-expanded={open} disabled={!last} onClick={() => setOpen(!open)}>
        <span>最近的回调</span>
        {last ? <><code>{last.name}</code><span>{last.description}</span></> : <span>动一下上面的组件，这里会显示它报告了什么</span>}
      </button>
    </footer>
  );
}

export function Part({ title, note, tools, wide, children }: { title: string; note?: ReactNode; tools?: ReactNode; wide?: boolean; children: ReactNode }) {
  return (
    <section className={cx("du-artifacts-demo-part")} data-wide={wide || undefined}>
      <header>
        <div><h2>{title}</h2>{note && <p>{note}</p>}</div>
        {tools && <div className="du-artifacts-demo-tools">{tools}</div>}
      </header>
      {children}
    </section>
  );
}

/** 把一段文字真的存成文件。只在使用者点了导出之后调用。 */
export function saveFile(name: string, text: string, type: string) {
  const url = URL.createObjectURL(new Blob([text], { type }));
  const link = document.createElement("a");
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** 挑一种情形来看的小下拉。 */
export function Situation<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: readonly { value: T; label: string }[]; onChange: (value: T) => void }) {
  return (
    <label className="du-artifacts-demo-situation">
      <span>{label}</span>
      <NativeSelect size="sm" value={value} onChange={(text) => { const next = options.find((option) => option.value === text); if (next) onChange(next.value); }}>
        {options.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
      </NativeSelect>
    </label>
  );
}
