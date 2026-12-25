import type { ComponentPropsWithRef } from "react";
import { renderIcon, type IconSource } from "./icon.tsx";
import { cx } from "./utils.ts";
import "./chip.css";

export interface ChipProps extends Omit<ComponentPropsWithRef<"button">, "type"> {
  size?: "xs" | "sm" | "md" | "lg" | undefined;
  icon?: IconSource | undefined;
  /** 亮着没有。给了就是能反复点亮的开关，不给就只是点一下。 */
  selected?: boolean | undefined;
}

/** 点一下亮起来的小块：筛选、常用值、收成一行的面板。说明是什么用 Badge，能移除的用 Tag。 */
export const Chip = ({ size = "sm", icon, selected, className, children, ...rest }: ChipProps) => (
  <button {...(selected === undefined ? {} : { "aria-pressed": selected })} {...rest} type="button" data-size={size} className={cx("du-foundation-chip", className)}>
    {renderIcon(icon, size === "xs" ? "xs" : "sm")}{children}
  </button>
);
