// 一组的小标题：叫什么、有几件，按一下收起或展开。
import type { ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import "../styles/parts.css";
import "../styles/desk.css";

export function Heading({ title, count, open, onTurn, children }: { title: string; count: number; open: boolean; onTurn: () => void; /** 跟在数目后面的，例如一共改了几行。 */ children?: ReactNode }) {
  return <button type="button" className="du-outputs-heading" data-outputs-stop aria-expanded={open} onClick={onTurn}>{title}{count > 0 && <span className="du-outputs-tally">{count}</span>}{children}<Icon name="chevronRight" size="xs" /></button>;
}
