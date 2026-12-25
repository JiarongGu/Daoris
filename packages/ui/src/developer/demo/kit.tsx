/** 示例页自己的小架子：场景切换、开关、事件记录。 */
import { CheckInput } from "../../foundation/check.tsx";
import { createContext, use, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import type { DeveloperSize } from "../core/text.ts";

export const SizeContext = createContext<DeveloperSize>("medium");
export const ReportContext = createContext<(text: string) => void>(() => {});
export const useSize = () => use(SizeContext);
export const useReport = () => use(ReportContext);

export const later = (wait: number) => new Promise<void>((resolve) => { window.setTimeout(resolve, wait); });

/** 一章：上面选场景，下面是组件本身。`fill` 时组件占满剩下的高度。 */
export function Stage<S extends string>({ scenes, scene, onScene, note, tools, fill = true, children }: {
  scenes?: readonly (readonly [S, string])[]; scene?: S; onScene?: (scene: S) => void; note?: ReactNode; tools?: ReactNode; fill?: boolean; children: ReactNode;
}) {
  return (
    <div className="du-developer-demo-stage" data-fill={fill || undefined}>
      <div className="du-developer-demo-scenes">
        {scenes && (
          <div role="group" aria-label="场景">
            {scenes.map(([id, name]) => (
              <Button key={id} size="xs" variant={id === scene ? "soft" : "ghost"} aria-pressed={id === scene} onClick={() => onScene?.(id)}>{name}</Button>
            ))}
          </div>
        )}
        {tools && <div className="du-developer-demo-tools">{tools}</div>}
      </div>
      {note && <p className="du-developer-demo-note">{note}</p>}
      <div className="du-developer-demo-body">{children}</div>
    </div>
  );
}

export function Toggle({ on, onChange, children }: { on: boolean; onChange: (on: boolean) => void; children: ReactNode }) {
  return <label className="du-developer-demo-toggle"><CheckInput checked={on} onChange={onChange} />{children}</label>;
}

export function Part({ title, note, children }: { title: string; note?: ReactNode; children: ReactNode }) {
  return (
    <section className="du-developer-demo-part">
      <h3>{title}</h3>
      {note && <p>{note}</p>}
      {children}
    </section>
  );
}
