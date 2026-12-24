/* 把行为交给调用处自己的元素：触发菜单的、挂着提示的，始终是调用处写的那个按钮。 */
import { cloneElement, type CSSProperties, type ReactElement, type Ref } from "react";
import { cx } from "./utils.ts";
import { useMergedRef } from "./hooks.ts";

type Props = Record<string, unknown>;
type Handler = (...args: unknown[]) => void;

/** 合并两份属性。处理函数先走元素自己的，它 preventDefault 之后外面那份不再执行；没给的不覆盖。 */
export function mergeProps(own: Props, added: Props): Props {
  const merged: Props = { ...own };
  for (const [name, value] of Object.entries(added)) {
    if (value === undefined) continue;
    const before = own[name];
    if (/^on[A-Z]/u.test(name) && typeof before === "function" && typeof value === "function") {
      merged[name] = (event: { defaultPrevented?: boolean } | undefined, ...rest: unknown[]) => {
        (before as Handler)(event, ...rest);
        if (!event?.defaultPrevented) (value as Handler)(event, ...rest);
      };
    } else if (name === "className") merged[name] = cx(before as string, value as string);
    else if (name === "style") merged[name] = { ...(before as CSSProperties), ...(value as CSSProperties) };
    else if (name === "aria-describedby" && before) merged[name] = `${String(before)} ${String(value)}`;
    else merged[name] = value;
  }
  return merged;
}

/** 给一个现成的元素添上属性与引用，元素自己的都还在。 */
export function useSlot(element: ReactElement, added: Props, ref: Ref<HTMLElement>): ReactElement {
  const own = element.props as Props & { ref?: Ref<HTMLElement> };
  const merged = useMergedRef<HTMLElement>(ref, own.ref);
  return cloneElement(element, { ...mergeProps(own, added), ref: merged } as Props);
}
