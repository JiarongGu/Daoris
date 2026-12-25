import { useEffect, useId, useLayoutEffect, useRef, useState, type ComponentProps, type MouseEvent, type ReactNode, type Ref } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { Hint } from "../../foundation/hint.tsx";
import { Icon, type IconSource } from "../../foundation/icon.tsx";
import { Segments as Choices, type SegmentsProps } from "../../foundation/segments.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import { MenuFloat, type Align, type MenuEntry } from "./float.tsx";
import { useDataWords } from "./words.tsx";
import "../styles/base.css";

/* 数据组件内部的小控件，不对外导出。按钮直接用地基的。 */

/** 按下去打开一份菜单的按钮。 */
export function MenuAct({ label, entries, align, bare, on, small, icon, children }: {
  label: string; entries: readonly MenuEntry[]; align?: Align; icon: IconSource; small?: boolean;
  /** 只留图标。 */
  bare?: boolean;
  /** 菜单里正选着什么，例如已经排了序。 */
  on?: boolean;
  /** 按钮上写什么，默认是 label。已经选了一项时写那一项的名字。 */
  children?: string;
}) {
  const [anchor, setAnchor] = useState<Element | null>(null);
  const shared = {
    icon, size: small ? "xs" : "sm", className: on ? "du-data-on" : undefined, "aria-haspopup": "menu", "aria-expanded": anchor !== null,
    onClick: (event: MouseEvent) => { const element = event.currentTarget; setAnchor((old) => old ? null : element); },
  } as const;
  return <>
    {bare ? <IconButton {...shared} label={label} /> : <Button {...shared} variant="ghost" aria-label={children && children !== label ? `${label}：${children}` : undefined}>{children ?? label}</Button>}
    {anchor && <MenuFloat anchor={anchor} onClose={() => setAnchor(null)} label={label} entries={entries} align={align} />}
  </>;
}

/** 原生复选框，外观自绘，半选态也在里面。 */
export function Tick({ mixed, label, className, ...rest }: Omit<ComponentProps<"input">, "type"> & { mixed?: boolean; label?: string }) {
  const node = useRef<HTMLInputElement>(null);
  useLayoutEffect(() => { if (node.current) node.current.indeterminate = Boolean(mixed); }, [mixed, rest.checked]);
  return <input ref={node} type="checkbox" className={cx("du-data-tick", className)} aria-label={label} {...rest} />;
}

/** 搜索框。输入法选字期间不往外报，免得拼音把结果全筛没了。 */
export function SearchBox({ value, onChange, placeholder, label, small, ref, onKeyDown }: {
  value: string; onChange: (value: string) => void; placeholder?: string; label?: string; small?: boolean; ref?: Ref<HTMLInputElement>; onKeyDown?: ComponentProps<"input">["onKeyDown"];
}) {
  const w = useDataWords();
  const [draft, setDraft] = useState(value);
  const typing = useRef(false);
  useEffect(() => { if (!typing.current) setDraft(value); }, [value]);
  const set = (next: string) => { setDraft(next); if (!typing.current) onChange(next); };
  return <span className="du-data-search" data-small={small || undefined}>
    <Icon name="search" size="md" />
    <input ref={ref} type="search" value={draft} placeholder={placeholder ?? w.search} aria-label={label ?? placeholder ?? w.search} autoComplete="off" spellCheck={false}
      onChange={(event) => set(event.currentTarget.value)}
      onCompositionStart={() => { typing.current = true; }}
      onCompositionEnd={(event) => { typing.current = false; onChange(event.currentTarget.value); }}
      onKeyDown={(event) => {
        if (event.key === "Escape" && draft && !isComposing(event)) { event.preventDefault(); event.stopPropagation(); set(""); return; }
        onKeyDown?.(event);
      }} />
    {draft && <button type="button" className="du-data-search-clear" aria-label={w.clear} tabIndex={-1} onPointerDown={(event) => event.preventDefault()} onClick={() => set("")}><Icon name="close" size="xs" /></button>}
  </span>;
}

/** 几个并排的选择。 */
export const Segments = <T extends string>({ small, ...rest }: Pick<SegmentsProps<T>, "options" | "value" | "onChange" | "label" | "iconOnly"> & { small?: boolean }) =>
  <Choices {...rest} className={cx("du-data-segments", small && "du-data-segments-small")} />;

/** 一行小字段：名字在前，输入在后。 */
export function MiniField({ label, children }: { label: ReactNode; children: (id: string) => ReactNode }) {
  const id = useId();
  return <div className="du-data-mini"><label htmlFor={id}>{label}</label>{children(id)}</div>;
}

/** 只给朗读软件听的一句话。 */
export function Say({ children, assertive }: { children: ReactNode; assertive?: boolean }) {
  return <span className="du-foundation-hidden" role={assertive ? "alert" : "status"}>{children}</span>;
}
