import { useEffect, useId, useRef, useState, type HTMLAttributes, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { useMenuKeys } from "../../foundation/float.ts";
import { clamp, cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { Popup, type PopupProps } from "../parts/Popup.tsx";
import { useDocumentWords } from "../words.tsx";
import "./zoom.css";

/** 倍数，或者跟着窗口走：width 适合宽度，page 适合整页。 */
export type ZoomLevel = number | "width" | "page";

export const zoomSteps: readonly number[] = [0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5];

/** 从现在的大小往上或往下走一档。 */
export function stepZoom(scale: number, by: 1 | -1, steps = zoomSteps): number {
  const next = by > 0 ? steps.find((step) => step > scale + 0.005) : steps.findLast((step) => step < scale - 0.005);
  return next ?? (by > 0 ? steps[steps.length - 1] : steps[0]);
}

export interface ZoomControlProps extends Omit<HTMLAttributes<HTMLDivElement>, "onChange">, Pick<RootProps, "ref"> {
  value: ZoomLevel;
  /** 实际画出来的倍数。value 是数字时可以不给。 */
  scale?: number;
  onChange: (value: ZoomLevel) => void;
  steps?: readonly number[];
  /** 列出“适合宽度”“适合整页”。 */
  fits?: boolean;
}

/** 按键只在菜单开着时才听，所以单独成一个组件。 */
function ZoomMenu(props: PopupProps) {
  const keys = useMenuKeys({ onClose: props.onClose });
  return <Popup {...props} role="menu" align="center" takeFocus className="du-documents-menu" onKeyDown={keys} />;
}

export function ZoomControl({ value, scale = typeof value === "number" ? value : 1, onChange, steps = zoomSteps, fits = true, className, ref, ...rest }: ZoomControlProps) {
  const words = useDocumentWords();
  const button = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const menu = useId();
  const choose = (next: ZoomLevel) => { onChange(next); setOpen(false); };
  const item = (next: ZoomLevel, label: string, chosen: boolean): ReactNode => (
    <button key={label} type="button" role="menuitemradio" aria-checked={chosen} tabIndex={-1} data-autofocus={chosen ? "" : undefined} onClick={() => choose(next)}>
      <Icon name="check" size="sm" />{label}
    </button>
  );
  const listed = steps.filter((step) => step >= 0.5 && step <= 4 && [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4].includes(step));
  return (
    <div ref={ref} role="group" aria-label={words.zoom} {...rest} className={cx("du-documents-zoom", className)}>
      <IconButton size="sm" icon="minus" label={words.zoomOut} shortcut="mod+-" disabled={scale <= steps[0] + 0.001} onClick={() => onChange(stepZoom(scale, -1, steps))} />
      <button ref={button} type="button" className="du-documents-zoom-value" aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menu : undefined} onClick={() => setOpen(!open)}>{Math.round(scale * 100)}%</button>
      <IconButton size="sm" icon="plus" label={words.zoomIn} shortcut="mod+plus" disabled={scale >= steps[steps.length - 1] - 0.001} onClick={() => onChange(stepZoom(scale, 1, steps))} />
      {open && (
        <ZoomMenu id={menu} aria-label={words.zoom} anchor={button.current} onClose={() => setOpen(false)}>
          {fits && <>{item("width", words.fitWidth, value === "width")}{item("page", words.fitPage, value === "page")}<hr /></>}
          {listed.map((step) => item(step, step === 1 ? `${words.actualSize}（100%）` : `${Math.round(step * 100)}%`, typeof value === "number" && Math.abs(value - step) < 0.005))}
        </ZoomMenu>
      )}
    </div>
  );
}

export interface PageJumpProps extends Omit<HTMLAttributes<HTMLFormElement>, "onChange" | "onSubmit">, Pick<RootProps<HTMLFormElement>, "ref"> {
  /** 从 1 起。 */
  page: number;
  total: number;
  onChange: (page: number) => void;
}

/** 第几页，可以直接改数字跳过去。 */
export function PageJump({ page, total, onChange, className, ref, ...rest }: PageJumpProps) {
  const words = useDocumentWords();
  const [typed, setTyped] = useState<string>();
  const dropped = useRef(false);
  useEffect(() => { setTyped(undefined); }, [page]);
  const commit = () => {
    if (dropped.current) { dropped.current = false; return; }
    const wanted = Number.parseInt(typed ?? "", 10);
    setTyped(undefined);
    if (!Number.isNaN(wanted)) onChange(clamp(wanted, 1, Math.max(1, total)));
  };
  return (
    <form ref={ref} {...rest} className={cx("du-documents-jump", className)} onSubmit={(event) => { event.preventDefault(); commit(); }}>
      <IconButton size="sm" type="button" icon="chevronUp" label={words.previousPage} disabled={page <= 1} onClick={() => onChange(page - 1)} />
      <input inputMode="numeric" aria-label={words.pageInput} value={typed ?? page} style={{ width: `${Math.max(2, String(total).length) + 1.6}ch` }}
        onFocus={(event) => event.target.select()} onBlur={commit} onChange={(event) => setTyped(event.target.value.normalize("NFKC").replace(/\D/gu, ""))}
        onKeyDown={(event) => {
          if (isComposing(event)) return;
          if (event.key === "ArrowUp") { event.preventDefault(); onChange(clamp(page - 1, 1, total)); }
          else if (event.key === "ArrowDown") { event.preventDefault(); onChange(clamp(page + 1, 1, total)); }
          else if (event.key === "Escape") { dropped.current = true; setTyped(undefined); event.currentTarget.blur(); }
        }} />
      <span aria-label={words.pageOf(total)}>/ {total}</span>
      <IconButton size="sm" type="button" icon="chevronDown" label={words.nextPage} disabled={page >= total} onClick={() => onChange(page + 1)} />
    </form>
  );
}
