import {
  use, createContext, useCallback, useEffect, useRef, useState,
  type ComponentPropsWithRef, type CSSProperties, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode,
} from "react";
import { announce } from "./announce.ts";
import { Hint } from "./Hint.tsx";
import { useControlled, useCopy, useLatest } from "./hooks.ts";
import { Icon, renderIcon, type IconSize, type IconSource } from "./Icon.tsx";
import { Spinner } from "./Spinner.tsx";
import { Shortcut } from "./Shortcut.tsx";
import { chain, cx, type Size } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./button.css";

export type ButtonVariant = "solid" | "outline" | "soft" | "ghost" | "raised";
export type ButtonTone = "neutral" | "accent" | "danger";
export type ButtonSize = "xs" | Size;

export interface ButtonLook {
  /** solid 一屏只放一个；outline 是默认；soft 与 ghost 依次更轻；raised 是圆头的，浮在会滚动的内容上面，例如“回到最新”。 */
  variant?: ButtonVariant | undefined;
  /** solid 默认 accent，其余默认 neutral。solid 加 neutral 是墨色按钮。 */
  tone?: ButtonTone | undefined;
  size?: ButtonSize | undefined;
}

interface GroupLook extends ButtonLook { disabled?: boolean | undefined }
const GroupContext = createContext<GroupLook>({});

/** 只要按钮的样子时用它，例如路由库自己的链接组件。 */
export function buttonClass({ variant = "outline", tone, size = "md" }: ButtonLook = {}, ...more: (string | false | undefined)[]): string {
  return cx(
    "du-foundation-button",
    `du-foundation-button-${variant}`,
    `du-foundation-button-${tone ?? (variant === "solid" ? "accent" : "neutral")}`,
    `du-foundation-button-${size}`,
    ...more,
  );
}

const glyphSize = { xs: "sm", sm: "sm", md: "md", lg: "md" } as const satisfies Record<ButtonSize, IconSize>;
const soleSize = { xs: "sm", sm: "md", md: "md", lg: "lg" } as const satisfies Record<ButtonSize, IconSize>;

type NativeButton = Omit<ComponentPropsWithRef<"button">, "children">;

interface PressState {
  /** 正在进行：尺寸、文字、焦点都不动，只是不接受第二次按。 */
  busy?: boolean | undefined;
  /** 按下去做的事。返回 Promise 时，完成之前自动显示进行中。 */
  action?: ((event: MouseEvent<HTMLButtonElement>) => unknown) | undefined;
  /** 不能按的原因。写了它就仍可聚焦，停在上面能看到为什么。 */
  disabledReason?: string | undefined;
}

/* Button 与 IconButton 共用的按下规则。 */
function usePress({ busy, action, disabledReason, disabled, onClick, "aria-disabled": told }: PressState & Pick<NativeButton, "disabled" | "onClick" | "aria-disabled">) {
  const group = use(GroupContext);
  const [running, setRunning] = useState(false);
  const mounted = useRef(false);
  const locked = useRef(false);
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; }; }, []);
  const working = Boolean(busy || running);
  // 只写 aria-disabled 的仍留在 Tab 顺序里，按下去同样没有反应。
  const refused = Boolean(disabledReason) || told === true || told === "true";
  const press = (event: MouseEvent<HTMLButtonElement>) => {
    if (working || locked.current || refused) { event.preventDefault(); event.stopPropagation(); return; }
    onClick?.(event);
    if (event.defaultPrevented || !action) return;
    const result = action(event);
    if (!(result instanceof Promise)) return;
    locked.current = true;
    setRunning(true);
    const settle = () => { locked.current = false; if (mounted.current) setRunning(false); };
    // 失败照样抛出去，由调用者或全局的错误处理接住，按钮不吞。
    void result.finally(settle);
  };
  return {
    working,
    props: {
      onClick: press,
      disabled: (disabled ?? group.disabled ?? false) && !disabledReason,
      ...(working ? { "aria-busy": true } : {}),
      ...(working || refused ? { "aria-disabled": true } : {}),
    },
  };
}

export interface ButtonProps extends NativeButton, ButtonLook, PressState {
  children: ReactNode;
  icon?: IconSource | undefined;
  /** 尾部图标，例如下拉箭头。 */
  end?: IconSource | undefined;
  /** 进行中换成这句话。两句话占同一个位置，按钮不会变宽变窄。 */
  busyLabel?: ReactNode;
  /** 占满一行。 */
  block?: boolean | undefined;
  /** 写在按钮里的快捷键。只负责显示，监听由应用决定。 */
  shortcut?: string | undefined;
  /** 悬停或键盘走到时的补充说明。 */
  hint?: ReactNode;
}

export function Button({
  variant, tone, size, icon, end, busy, busyLabel, action, disabledReason, block, shortcut, hint,
  className, children, disabled, onClick, type = "button", ...rest
}: ButtonProps) {
  const group = use(GroupContext);
  const own = size ?? group.size ?? "md";
  const look: ButtonLook = { variant: variant ?? group.variant, tone: tone ?? group.tone, size: own };
  const { working, props } = usePress({ busy, action, disabledReason, disabled, onClick, "aria-disabled": rest["aria-disabled"] });
  const glyph = glyphSize[own];
  const covering = working && !icon && !busyLabel;
  const button = (
    <button {...rest} {...props} type={type} className={buttonClass(look, block && "du-foundation-button-block", covering && "du-foundation-button-covered", className)}>
      {working && (icon || busyLabel) ? <Spinner size={glyph} /> : renderIcon(icon, glyph)}
      {busyLabel ? (
        <span className="du-foundation-button-swap">
          <span className="du-foundation-button-label" aria-hidden={working} data-away={working || undefined}>{children}</span>
          <span className="du-foundation-button-label" aria-hidden={!working} data-away={!working || undefined}>{busyLabel}</span>
        </span>
      ) : <span className="du-foundation-button-label">{children}</span>}
      {shortcut && <Shortcut keys={shortcut} plain className="du-foundation-button-shortcut" />}
      {end && <span className="du-foundation-button-trailing">{renderIcon(end, glyph)}</span>}
      {covering && <span className="du-foundation-button-cover"><Spinner size={glyph} /></span>}
    </button>
  );
  const say = disabledReason ?? hint;
  return say ? <Hint content={say}>{button}</Hint> : button;
}

export interface TextButtonProps extends NativeButton, PressState {
  children: ReactNode;
  icon?: IconSource | undefined;
  end?: IconSource | undefined;
  /** accent 是默认；neutral 用在一串说明的尾巴上，不抢正文。 */
  tone?: ButtonTone | undefined;
  hint?: ReactNode;
}

/** 夹在句子里、跟在说明后面的文字按钮。字号跟着旁边的字走，不占控件的高度。 */
export function TextButton({
  tone = "accent", icon, end, busy, action, disabledReason, hint, className, children, disabled, onClick, type = "button", ...rest
}: TextButtonProps) {
  const { working, props } = usePress({ busy, action, disabledReason, disabled, onClick, "aria-disabled": rest["aria-disabled"] });
  const button = (
    <button {...rest} {...props} type={type} className={cx("du-foundation-text-button", `du-foundation-text-button-${tone}`, working && !icon && "du-foundation-button-covered", className)}>
      {working && icon ? <Spinner size="1em" /> : renderIcon(icon, "1em")}
      {working && !icon ? <><span>{children}</span><span className="du-foundation-button-cover"><Spinner size="1em" /></span></> : children}
      {renderIcon(end, "1em")}
    </button>
  );
  const say = disabledReason ?? hint;
  return say ? <Hint content={say}>{button}</Hint> : button;
}

export interface ButtonLinkProps extends Omit<ComponentPropsWithRef<"a">, "children">, ButtonLook {
  href: string;
  children: ReactNode;
  icon?: IconSource;
  end?: IconSource;
  block?: boolean;
  /** 在外面的浏览器打开。 */
  external?: boolean;
}

/** 样子是按钮，本质是去某个地址，所以能用中键和右键。 */
export function ButtonLink({ variant, tone, size, icon, end, block, external, className, children, ...rest }: ButtonLinkProps) {
  const group = use(GroupContext);
  const words = useWords();
  const own = size ?? group.size ?? "md";
  const tail = end ?? (external ? "external" : undefined);
  return (
    <a {...(external ? { target: "_blank", rel: "noreferrer" } : {})} {...rest}
      className={buttonClass({ variant: variant ?? group.variant, tone: tone ?? group.tone, size: own }, block && "du-foundation-button-block", className)}>
      {renderIcon(icon, glyphSize[own])}
      <span className="du-foundation-button-label">{children}</span>
      {tail && <span className="du-foundation-button-trailing">{renderIcon(tail, glyphSize[own])}</span>}
      {external && <span className="du-foundation-hidden">（{words.opensOutside}）</span>}
    </a>
  );
}

export interface IconButtonProps extends NativeButton, ButtonLook, PressState {
  /** 必填。既是读屏的名字，也是悬停提示。 */
  label: string;
  icon: IconSource;
  round?: boolean;
  /** 开关式按钮的状态。给了它就有 aria-pressed。 */
  pressed?: boolean | undefined;
  /** 提示默认就是 label；给别的内容可以替换，false 不显示。 */
  hint?: ReactNode;
  hintSide?: "top" | "bottom" | "left" | "right";
  shortcut?: string | undefined;
  /** 角上的小点或数字，表示里面有新东西。 */
  badge?: boolean | number;
}

export function IconButton({
  label, icon, variant, tone, size, round, pressed, hint, hintSide, shortcut, badge,
  busy, action, disabledReason, disabled, onClick, className, type = "button", ...rest
}: IconButtonProps) {
  const group = use(GroupContext);
  const own = size ?? group.size ?? "md";
  const { working, props } = usePress({ busy, action, disabledReason, disabled, onClick, "aria-disabled": rest["aria-disabled"] });
  const count = typeof badge === "number" && badge > 0 ? (badge > 99 ? "99+" : String(badge)) : undefined;
  const button = (
    <button aria-label={count ? `${label}（${count}）` : label} {...(pressed === undefined ? {} : { "aria-pressed": pressed })}
      {...rest} {...props} type={type}
      className={buttonClass({ variant: variant ?? group.variant ?? "ghost", tone: tone ?? group.tone, size: own }, "du-foundation-button-sole", round && "du-foundation-button-round", className)}>
      {working ? <Spinner size={soleSize[own]} /> : renderIcon(icon, soleSize[own])}
      {(count || badge === true) && <span aria-hidden="true" className={cx("du-foundation-button-badge", count !== undefined && "du-foundation-button-count")}>{count}</span>}
    </button>
  );
  if (hint === false && !disabledReason) return button;
  return <Hint content={disabledReason ?? hint ?? label} shortcut={disabledReason ? undefined : shortcut} side={hintSide}>{button}</Hint>;
}

export interface ButtonGroupProps extends ComponentPropsWithRef<"div">, ButtonLook {
  /** 这组按钮合起来是做什么的。 */
  label: string;
  /** 拼成一体；false 时只是排在一起，共用尺寸和样式。 */
  attached?: boolean;
  orientation?: "horizontal" | "vertical";
  disabled?: boolean;
}

export function ButtonGroup({ label, attached = true, orientation = "horizontal", variant, tone, size, disabled, className, children, ...rest }: ButtonGroupProps) {
  return (
    <div role="group" aria-label={label} {...rest}
      className={cx("du-foundation-group", attached && "du-foundation-group-attached", orientation === "vertical" && "du-foundation-group-vertical", className)}>
      <GroupContext value={{ variant: variant ?? (attached ? "outline" : undefined), tone, size, disabled }}>{children}</GroupContext>
    </div>
  );
}

export interface ToggleButtonProps extends Omit<ButtonProps, "action" | "busyLabel" | "aria-pressed"> {
  pressed?: boolean;
  defaultPressed?: boolean;
  onPressedChange?: (pressed: boolean) => void;
}

/** 按一下打开、再按一下关上的按钮。文字不要随状态变，变的是样子。 */
export function ToggleButton({ pressed, defaultPressed = false, onPressedChange, onClick, className, ...rest }: ToggleButtonProps) {
  const [on, setOn] = useControlled(pressed, defaultPressed, onPressedChange);
  return <Button {...rest} aria-pressed={on} className={cx("du-foundation-button-toggle", className)} onClick={chain(onClick, () => setOn(!on))} />;
}

export interface CopyButtonProps extends Omit<NativeButton, "value" | "onCopy">, ButtonLook {
  /** 要复制的文字；很长或要现算时给函数。 */
  value: string | (() => string | Promise<string>);
  /** 读屏名字与提示，默认“复制”。 */
  label?: string;
  /** 给了文字就是带字按钮，否则只有图标。 */
  children?: ReactNode;
  onCopied?: () => void;
}

export function CopyButton({ value, label, children, variant, size = "sm", onCopied, onClick, className, ...rest }: CopyButtonProps) {
  const words = useWords();
  const { state, copy } = useCopy();
  const press = chain(onClick, () => {
    void copy(value).then((done) => {
      announce(done ? words.copied : words.copyFailed, done ? "polite" : "assertive");
      if (done) onCopied?.();
    });
  });
  const said = state === "copied" ? words.copied : state === "failed" ? words.copyFailed : label ?? words.copy;
  const mark = (
    <span className="du-foundation-copy" data-state={state} style={{ "--_size": `${(children ? glyphSize : soleSize)[size]}px` } as CSSProperties}>
      <Icon name="copy" size={(children ? glyphSize : soleSize)[size]} />
      <Icon name={state === "failed" ? "alert" : "check"} size={(children ? glyphSize : soleSize)[size]} />
    </span>
  );
  return children
    ? <Button {...rest} variant={variant} size={size} icon={mark} className={className} onClick={press}>{state === "idle" ? children : said}</Button>
    : <IconButton {...rest} variant={variant ?? "ghost"} size={size} icon={mark} label={label ?? words.copy} hint={said} className={className} onClick={press} />;
}

export interface ConfirmButtonProps extends Omit<ButtonProps, "onClick" | "action"> {
  /** 第二次按下时执行。返回 Promise 会显示进行中。 */
  onConfirm: () => unknown;
  /** 等待第二次按下时显示的话。 */
  confirmLabel?: ReactNode;
  /** 多久不按就恢复原样，毫秒。 */
  resetAfter?: number;
}

/** 按两次才执行。适合可以挽回但不想误触的事；移开焦点、按 Esc 或过一会儿都会恢复。 */
export function ConfirmButton({ onConfirm, confirmLabel, resetAfter = 4000, tone, children, onBlur, onKeyDown, className, ...rest }: ConfirmButtonProps) {
  const words = useWords();
  const [armed, setArmed] = useState(false);
  const since = useRef(0);
  useEffect(() => {
    if (!armed) return;
    const timer = setTimeout(() => setArmed(false), resetAfter);
    return () => clearTimeout(timer);
  }, [armed, resetAfter]);
  return (
    <Button {...rest} tone={armed ? "danger" : tone} aria-live="polite" className={cx("du-foundation-button-confirm", className)}
      onBlur={chain(onBlur, () => setArmed(false))}
      onKeyDown={chain(onKeyDown, (event: KeyboardEvent) => { if (event.key === "Escape" && armed) { event.stopPropagation(); setArmed(false); } })}
      action={() => {
        if (!armed) { since.current = performance.now(); setArmed(true); return undefined; }
        // 双击不算确认：两次之间要看得见那句话。
        if (performance.now() - since.current < 350) return undefined;
        setArmed(false);
        return onConfirm();
      }}>
      {armed ? confirmLabel ?? words.confirm : children}
    </Button>
  );
}

export interface HoldButtonProps extends Omit<ButtonProps, "onClick" | "action" | "busyLabel"> {
  onConfirm: () => void;
  /** 要按住多久，毫秒。 */
  duration?: number;
}

/** 按住一段时间才执行，松开就算了。鼠标、触摸、空格与回车都一样；读屏的激活直接执行。 */
export function HoldButton({
  onConfirm, duration = 900, tone = "danger", children, className, style, hint, disabled, disabledReason, busy,
  onPointerDown, onPointerUp, onPointerLeave, onPointerCancel, onKeyDown, onKeyUp, onBlur, ...rest
}: HoldButtonProps) {
  const words = useWords();
  const [holding, setHolding] = useState(false);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const confirm = useLatest(onConfirm);
  const blocked = Boolean(disabled || disabledReason || busy);
  const stop = useCallback(() => { clearTimeout(timer.current); setHolding(false); }, []);
  const start = () => {
    if (blocked) return;
    clearTimeout(timer.current);
    setHolding(true);
    timer.current = setTimeout(() => { setHolding(false); confirm(); }, duration);
  };
  useEffect(() => () => clearTimeout(timer.current), []);
  const holdKey = (event: KeyboardEvent) => event.key === " " || event.key === "Enter";
  return (
    <Button {...rest} tone={tone} hint={hint ?? words.holdToConfirm} disabled={disabled} disabledReason={disabledReason} busy={busy}
      data-holding={holding || undefined} style={{ ...style, "--_hold": `${duration}ms` } as CSSProperties} className={cx("du-foundation-button-hold", className)}
      onPointerDown={chain(onPointerDown, (event: PointerEvent) => { if (event.button === 0) start(); })}
      onPointerUp={chain(onPointerUp, stop)} onPointerLeave={chain(onPointerLeave, stop)} onPointerCancel={chain(onPointerCancel, stop)}
      onBlur={chain(onBlur, stop)}
      onKeyDown={chain(onKeyDown, (event: KeyboardEvent) => {
        if (event.key === "Escape") stop();
        if (!holdKey(event)) return;
        event.preventDefault();
        if (!event.repeat) start();
      })}
      onKeyUp={chain(onKeyUp, (event: KeyboardEvent) => { if (holdKey(event)) { event.preventDefault(); stop(); } })}
      onContextMenu={(event) => { if (holding) event.preventDefault(); }}
      onClick={(event) => { if (event.detail === 0 && !blocked) confirm(); }}>
      {children}
    </Button>
  );
}
