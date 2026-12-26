import type { ReactNode } from "react";
import { Section } from "../index.ts";

/** 一组示例，左边说明用途，右边是真的组件。 */
export function Sample({ title, note, children, stack }: { title: string; note?: ReactNode; children: ReactNode; stack?: boolean }) {
  return (
    <div className="du-foundation-demo-sample">
      <div className="du-foundation-demo-note"><h3>{title}</h3>{note && <p>{note}</p>}</div>
      <div className={stack ? "du-foundation-demo-stage du-foundation-demo-stage-stack" : "du-foundation-demo-stage"}>{children}</div>
    </div>
  );
}

export function Chapter({ id, title, description, children }: { id: string; title: string; description: string; children: ReactNode }) {
  return <Section id={id} title={title} description={description} gap={2} className="du-foundation-demo-chapter">{children}</Section>;
}

export const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));
