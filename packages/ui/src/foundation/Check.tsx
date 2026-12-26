import { useLayoutEffect, useRef, type ComponentPropsWithRef } from "react";
import { useMergedRef } from "./hooks.ts";
import { Spinner } from "./Spinner.tsx";
import { cx, type RootProps } from "./utils.ts";
import "./check.css";

export interface CheckMarkProps {
  checked: boolean | "mixed";
  className?: string;
}

/** 勾选框的样子。整行能按时用它，勾没勾由那一行说给读屏。 */
export const CheckMark = ({ checked, className }: CheckMarkProps) =>
  <span aria-hidden="true" className={cx("du-foundation-check", className)} data-state={checked === "mixed" ? "mixed" : checked ? "on" : "off"} />;

export interface CheckInputProps extends Omit<ComponentPropsWithRef<"input">, "type" | "size" | "onChange"> {
  onChange?: ((checked: boolean) => void) | undefined;
  type?: "checkbox" | "radio";
  /** 只选中了下级的一部分。 */
  mixed?: boolean;
}

/** 一个不带字的勾选框或单选钮，用在表格和列表的一行里，要给 aria-label。带字的用 Checkbox 和 RadioGroup。 */
export function CheckInput({ type = "checkbox", mixed = false, ref, className, onChange, ...rest }: CheckInputProps) {
  const own = useRef<HTMLInputElement>(null), merged = useMergedRef(own, ref);
  useLayoutEffect(() => { if (own.current) own.current.indeterminate = mixed; }, [mixed, rest.checked]);
  return <input {...rest} ref={merged} type={type} onChange={(event) => onChange?.(event.target.checked)} className={cx("du-foundation-check", className)} />;
}

/** 开关的样子。能按的那一层自己说 role="switch"。 */
export const SwitchMark = ({ checked, busy, children }: { checked: boolean; busy?: boolean; children?: ComponentPropsWithRef<"span">["children"] }) => (
  <span className="du-foundation-switch" data-on={checked || undefined} data-busy={busy || undefined}>
    {children}
    <i aria-hidden="true">{busy && <Spinner size="xs" />}</i>
  </span>
);

export interface PickMarkProps extends Pick<CheckInputProps, "checked" | "aria-label" | "disabled" | "tabIndex">, RootProps<HTMLSpanElement> {
  /** 平时露着的：图标、头像。 */
  children: ComponentPropsWithRef<"span">["children"];
  /** shift 是按住 Shift 点的，列表据此连选一段。 */
  onChange: (checked: boolean, how: { shift: boolean }) => void;
}

/** 平时是图标，指到这一行或已经在挑时换成勾选框。这一行写上 data-pick-row，整列里有挑中的写上 data-picking。 */
export function PickMark({ children, onChange, className, style, ref, ...rest }: PickMarkProps) {
  const shift = useRef(false);
  return (
    <span style={style} ref={ref} className={cx("du-foundation-pick", className)}>
      <span>{children}</span>
      <CheckInput {...rest} onClick={(event) => { event.stopPropagation(); shift.current = event.shiftKey; }} onChange={(checked) => { onChange(checked, { shift: shift.current }); shift.current = false; }} />
    </span>
  );
}
