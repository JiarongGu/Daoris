import { createContext, use, useCallback, useId, useMemo, useState, type ComponentPropsWithRef, type HTMLAttributes, type ReactNode } from "react";
import { useControlled, useRoving } from "./hooks.ts";
import { Icon, renderIcon, type IconSource } from "./icon.tsx";
import { cx, type RootProps } from "./utils.ts";
import "./disclosure.css";

export interface CollapseProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  open: boolean;
  /** 第一次打开时才把内容放进页面，之后一直留着。 */
  lazy?: boolean;
}

/** 高度平滑展开与收起。收起时里面的东西不能被键盘走到，也不会被读到。 */
export function Collapse({ open, lazy, className, children, ref, ...rest }: CollapseProps) {
  const [opened, setOpened] = useState(open);
  if (open && !opened) setOpened(true);
  return (
    <div ref={ref} {...rest} inert={!open} data-open={open || undefined} className={cx("du-foundation-collapse", className)}>
      <div className="du-foundation-collapse-inner">{!lazy || opened || open ? children : null}</div>
    </div>
  );
}

interface GroupValue { open: ReadonlySet<string>; toggle: (id: string) => void }
const DisclosureContext = createContext<GroupValue | undefined>(undefined);

export interface DisclosureProps extends Omit<ComponentPropsWithRef<"div">, "title"> {
  title: ReactNode;
  /** 标题下面的一行说明，收起时也看得见。 */
  description?: ReactNode;
  icon?: IconSource;
  /** 标题右侧的补充，例如数量或状态。 */
  end?: ReactNode;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** 放在 DisclosureGroup 里时用它认自己。 */
  id?: string;
  disabled?: boolean;
  lazy?: boolean;
  /** plain 只有一行字；boxed 有边框，单独放时更像一个物件。 */
  variant?: "plain" | "boxed";
  /** 标题的大纲级别；不给就只是按钮。 */
  level?: 2 | 3 | 4 | 5 | 6;
}

export function Disclosure({ title, description, icon, end, open, defaultOpen = false, onOpenChange, id, disabled, lazy, variant = "plain", level, className, children, ...rest }: DisclosureProps) {
  const auto = useId();
  const own = id ?? auto;
  const group = use(DisclosureContext);
  const [alone, setAlone] = useControlled(open, defaultOpen, onOpenChange);
  const shown = group ? group.open.has(own) : alone;
  const press = () => { if (group) { group.toggle(own); onOpenChange?.(!shown); } else setAlone(!shown); };
  const head = (
    <button type="button" id={`${own}-head`} aria-expanded={shown} aria-controls={`${own}-body`} disabled={disabled} className="du-foundation-disclosure-head" onClick={press}>
      <Icon name="chevronRight" size="sm" className="du-foundation-disclosure-chevron" />
      {icon && <span className="du-foundation-disclosure-icon">{renderIcon(icon, "md")}</span>}
      <span className="du-foundation-disclosure-words">
        <span className="du-foundation-disclosure-title">{title}</span>
        {description && <span className="du-foundation-disclosure-description">{description}</span>}
      </span>
      {end && <span className="du-foundation-disclosure-aside">{end}</span>}
    </button>
  );
  const Tag = level ? (`h${level}` as const) : undefined;
  return (
    <div {...rest} data-open={shown || undefined} className={cx("du-foundation-disclosure", `du-foundation-disclosure-${variant}`, className)}>
      {Tag ? <Tag className="du-foundation-disclosure-heading">{head}</Tag> : head}
      <Collapse open={shown} {...(lazy ? { lazy } : {})} id={`${own}-body`} role="region" aria-labelledby={`${own}-head`}>
        <div className="du-foundation-disclosure-body">{children}</div>
      </Collapse>
    </div>
  );
}

export interface DisclosureGroupProps extends Omit<ComponentPropsWithRef<"div">, "onChange" | "defaultValue"> {
  /** 打开着的那些，对应每个 Disclosure 的 id。 */
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: (open: string[]) => void;
  /** 允许同时打开几个。默认一次一个。 */
  multiple?: boolean;
}

const nothing: readonly string[] = [];

/** 一组可展开的项，上下方向键在标题之间走。 */
export function DisclosureGroup({ value, defaultValue = nothing, onChange, multiple, className, onKeyDown, children, ...rest }: DisclosureGroupProps) {
  const [open, setOpen] = useControlled<readonly string[]>(value, defaultValue, (next) => onChange?.([...next]));
  const toggle = useCallback((id: string) => {
    setOpen(open.includes(id) ? open.filter((other) => other !== id) : multiple ? [...open, id] : [id]);
  }, [open, setOpen, multiple]);
  const context = useMemo(() => ({ open: new Set(open), toggle }), [open, toggle]);
  const move = useRoving({ selector: ".du-foundation-disclosure-head", orientation: "vertical" });
  return (
    <div {...rest} className={cx("du-foundation-disclosures", className)} onKeyDown={(event) => { onKeyDown?.(event); move(event); }}>
      <DisclosureContext value={context}>{children}</DisclosureContext>
    </div>
  );
}
