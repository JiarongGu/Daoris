import { useLayoutEffect, useRef, type ComponentPropsWithRef } from "react";
import { useMergedRef } from "./hooks.ts";
import { Spinner } from "./spinner.tsx";
import { cx } from "./utils.ts";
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
export const SwitchMark = ({ on, busy, children }: { on: boolean; busy?: boolean; children?: ComponentPropsWithRef<"span">["children"] }) => (
  <span className="du-foundation-switch" data-on={on || undefined} data-busy={busy || undefined}>
    {children}
    <i aria-hidden="true">{busy && <Spinner size="xs" />}</i>
  </span>
);
