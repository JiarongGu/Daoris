import type { ComponentPropsWithRef } from "react";
import { Icon } from "./Icon.tsx";
import { cx } from "./utils.ts";
import "./grip.css";

export interface GripProps extends ComponentPropsWithRef<"button"> {
  /** 平时不显，指到这一行或焦点进来才露出来。 */
  quiet?: boolean;
}

/** 一行开头的把手，拖它或在它上面按方向键调整先后。和 useReorder 的 handle 一起用。children 换掉那六个点，例如正在送出时的转圈。 */
export const Grip = ({ quiet, className, children, ...rest }: GripProps) =>
  <button type="button" {...rest} data-quiet={quiet || undefined} className={cx("du-foundation-grip", className)}>{children ?? <Icon name="drag" size="sm" />}</button>;
