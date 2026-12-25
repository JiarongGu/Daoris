import { CheckInput } from "../../foundation/check.tsx";
import { createContext, use, type ReactNode } from "react";

/** 示例里发生的事都说一声，看得见每个事件确实到了外面。 */
const ReportContext = createContext<(said: string) => void>(() => undefined);
export const Report = ReportContext;
export const useReport = () => use(ReportContext);

export function Toggle({ checked, onChange, children }: { checked: boolean; onChange: (checked: boolean) => void; children: ReactNode }) {
  return <label className="du-documents-demo-toggle"><CheckInput checked={checked} onChange={onChange} />{children}</label>;
}

export function Piece({ title, text, wide, children }: { title: string; text?: ReactNode; wide?: boolean; children: ReactNode }) {
  return (
    <section className="du-documents-demo-piece" aria-label={title} data-wide={wide || undefined}>
      <h3>{title}</h3>
      {text && <p>{text}</p>}
      <div>{children}</div>
    </section>
  );
}
