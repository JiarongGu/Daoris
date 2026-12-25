import {
  createContext, useContext, useId, useLayoutEffect, useMemo, useRef, useState,
  type FormEvent, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactElement, type ReactNode, type RefObject,
} from "react";
import { InlineMessage } from "../../foundation/feedback.tsx";
import { TextField } from "../../forms/inputs/Text.tsx";
import { isComposing, prefersStill, reasonOf } from "../../foundation/utils.ts";
import { fold } from "../core/search";
import { useLabels, useSize } from "../core/labels";
import { focusables, loopTab, Portal, useLayer, usePresence, type DismissReason } from "../core/layers";
import { Button, IconButton } from "../../foundation/button.tsx";
import { cx, useControlled, useEvent, useSlot, type Size } from "../core/react";
import { ResizeEdge } from "../layout/ResizeEdge";
import "../core/tokens.css";
import "./dialog.css";

const Closing = createContext<(reason?: DismissReason) => void>(() => {});
/** Closes the dialog or drawer this is called in, going through its `beforeClose`. */
export const useDialogClose = () => useContext(Closing);

/** Makes the caller's own button close the dialog it stands in. */
export function DialogClose({ children }: { children: ReactElement }) {
  const close = useContext(Closing), ref = useRef<HTMLElement>(null);
  return useSlot(children, { onClick: () => close("close") }, ref);
}

/** A small push that says the dialog heard and will not go. */
const refuse = (panel: HTMLElement | null) => {
  if (!prefersStill()) panel?.animate([{ scale: 1 }, { scale: 1.012 }, { scale: 1 }], { duration: 180, easing: "ease-out" });
};

export interface CloseRules {
  /** False takes away every way out but the caller's own buttons. */
  dismissable?: boolean;
  /** While something is on its way the dialog stays. */
  busy?: boolean;
  /** Asked before it closes. False, or a promise of false, keeps it open. */
  beforeClose?: (reason: DismissReason) => boolean | void | Promise<boolean | void>;
}

function useClosing({ dismissable = true, busy = false, beforeClose }: CloseRules, panel: RefObject<HTMLElement | null>, shut: (reason: DismissReason) => void) {
  const asking = useRef(false);
  return useEvent((reason: DismissReason = "close") => {
    if (asking.current) return;
    if (busy || !dismissable && reason !== "close") { refuse(panel.current); return; }
    const answer = beforeClose?.(reason);
    if (answer instanceof Promise) {
      asking.current = true;
      void answer.then(yes => yes === false ? refuse(panel.current) : shut(reason), () => refuse(panel.current)).finally(() => { asking.current = false; });
    } else if (answer === false) refuse(panel.current); else shut(reason);
  });
}

/** A press that begins and ends on the ground behind. Marking words in a field and letting go outside is not one. */
function useGround(close: (reason: DismissReason) => void) {
  const began = useRef(false);
  return {
    onPointerDown: (event: PointerEvent) => { began.current = event.target === event.currentTarget && event.button === 0; },
    onClick: (event: MouseEvent) => { if (began.current && event.target === event.currentTarget) close("outside"); began.current = false; },
  };
}

/** Notes on the panel whether more lies above or below what is in sight, for the hairlines under the head and over the foot. */
function useEdges(body: RefObject<HTMLElement | null>, panel: RefObject<HTMLElement | null>, live: boolean) {
  useLayoutEffect(() => {
    const own = body.current, on = panel.current;
    if (!live || !own || !on) return;
    const read = () => {
      on.toggleAttribute("data-above", own.scrollTop > 1);
      on.toggleAttribute("data-below", own.scrollTop + own.clientHeight < own.scrollHeight - 1);
    };
    read();
    const watch = new ResizeObserver(read);
    watch.observe(own);
    for (const child of own.children) watch.observe(child);
    own.addEventListener("scroll", read, { passive: true });
    return () => { watch.disconnect(); own.removeEventListener("scroll", read); };
  }, [body, panel, live]);
}

const field = '[data-autofocus], input:not([type="hidden"]):not([disabled]):not([type="checkbox"]):not([type="radio"]), textarea:not([disabled]), select:not([disabled]), [contenteditable="true"]';
/** A field to write in, then the act the dialog is for, then the dialog itself. Never its close button. */
const starting = (body: HTMLElement | null, panel: HTMLElement) =>
  body?.querySelector<HTMLElement>(field) ?? panel.querySelector<HTMLElement>("[data-du-nav-start]") ?? panel;

export interface DialogProps extends CloseRules {
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean, reason: DismissReason) => void;
  trigger?: ReactElement;
  title: ReactNode;
  description?: ReactNode;
  /** Beside the title, before the close button. */
  actions?: ReactNode;
  children?: ReactNode;
  footer?: ReactNode;
  /** Beside the footer's buttons, at the start: a note, a link, a box to tick. */
  footerStart?: ReactNode;
  width?: "sm" | "md" | "lg" | "xl" | "full";
  size?: Size;
  role?: "dialog" | "alertdialog";
  hideClose?: boolean;
  /** No room around the content: a list or a picture that reaches the edges. */
  flush?: boolean;
  /** What went wrong, said over the footer. */
  error?: ReactNode;
  /** Something here is not saved yet: leaving is asked about first. */
  dirty?: boolean;
  /** Makes the whole dialog a form: Enter in a field sends it, Ctrl Enter from anywhere. */
  onSubmit?: (event: FormEvent<HTMLFormElement>) => void;
  initialFocus?: RefObject<HTMLElement | null>;
  returnFocus?: RefObject<HTMLElement | null>;
  className?: string;
}

/** Something that has to be finished before going on. The page behind is out of reach until it is. */
export function Dialog({
  open: held, defaultOpen = false, onOpenChange, trigger, title, description, actions, children, footer, footerStart, error, dirty = false, width = "md", size, role = "dialog", hideClose, flush,
  dismissable = true, busy, beforeClose, onSubmit, initialFocus, returnFocus, className,
}: DialogProps) {
  const labels = useLabels(), own = useSize(size), id = useId(), reason = useRef<DismissReason>("trigger");
  const panel = useRef<HTMLElement>(null), body = useRef<HTMLDivElement>(null), anchor = useRef<HTMLElement>(null);
  const [open, setOpen] = useControlled(held, defaultOpen, next => onOpenChange?.(next, reason.current));
  const [asking, setAsking] = useState(false);
  if (asking && !(dirty && open)) setAsking(false);
  const shut = (why: DismissReason) => { reason.current = why; setOpen(false); };
  const close = useClosing({ dismissable, busy, beforeClose: why => { if (dirty) { setAsking(true); return false; } return beforeClose?.(why); } }, panel, shut);
  const ground = useGround(close), scene = useRef<HTMLDivElement>(null), present = usePresence(open, scene);
  const { wrap } = useLayer({
    open, panel, onDismiss: close, modal: true, outside: false,
    focus: node => initialFocus?.current ?? starting(body.current, node), returnTo: () => returnFocus?.current ?? (trigger ? anchor.current : null),
  });
  useEdges(body, panel, present);
  const words = <>
    <header className="du-navigation-dialog-head">
      <div className="du-navigation-dialog-words">
        <h2 id={id + "-title"} className="du-navigation-dialog-title">{title}</h2>
        {description && <p id={id + "-detail"} className="du-navigation-dialog-detail">{description}</p>}
      </div>
      {actions}
      {dismissable && !hideClose && <IconButton size="sm" icon="close" label={labels.close} aria-disabled={busy || undefined} onClick={() => close("close")} />}
    </header>
    {children != null && <div ref={body} className="du-navigation-dialog-body du-navigation-scroll">{children}</div>}
    {error && <div className="du-navigation-dialog-error"><InlineMessage tone="danger">{error}</InlineMessage></div>}
    {(footer || footerStart || asking) && <footer className="du-navigation-dialog-foot">
      {(footerStart || asking) && <div className="du-navigation-dialog-foot-start">{asking ? <span role="alert">{labels.unsavedAsk}</span> : footerStart}</div>}
      <div className="du-navigation-dialog-acts">{asking
        ? <><Button type="button" onClick={() => setAsking(false)}>{labels.keepEditing}</Button><Button type="button" variant="solid" tone="danger" onClick={() => shut("close")}>{labels.discard}</Button></>
        : footer}</div>
    </footer>}
  </>;
  const shared = {
    role, "aria-modal": true, "aria-labelledby": id + "-title", "aria-describedby": description ? id + "-detail" : undefined, "aria-busy": busy || undefined, tabIndex: -1,
    "data-du-nav-layer": "", "data-width": width, "data-flush": flush ? "" : undefined, "data-size": own, className: cx("du-navigation-dialog du-navigation-scope", className),
    onKeyDown: (event: KeyboardEvent<HTMLElement>) => {
      if (onSubmit && event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); (panel.current as HTMLFormElement | null)?.requestSubmit(); }
      loopTab(event);
    },
  } as const;
  const inside = wrap(<Closing value={close}>{words}</Closing>);
  return <>
    {trigger && <Opener trigger={trigger} anchor={anchor} open={open} toggle={() => { reason.current = "trigger"; setOpen(true); }} />}
    {present && <Portal open={open} from={() => anchor.current}>
      <div ref={scene} className="du-navigation-ground" data-state={open ? "open" : "closed"} {...ground}>
        {onSubmit
          ? <form {...shared} ref={panel as RefObject<HTMLFormElement | null>} noValidate={false}
              // A form in a dialog inside this one is not this one's.
              onSubmit={event => { event.preventDefault(); if (event.target === event.currentTarget && !busy) onSubmit(event); }}>{inside}</form>
          : <div {...shared} ref={panel as RefObject<HTMLDivElement | null>}>{inside}</div>}
      </div>
    </Portal>}
  </>;
}

function Opener({ trigger, anchor, open, toggle }: { trigger: ReactElement; anchor: RefObject<HTMLElement | null>; open: boolean; toggle: () => void }) {
  return useSlot(trigger, { onClick: toggle, "aria-haspopup": "dialog", "aria-expanded": open }, anchor);
}

export interface ConfirmOptions {
  title: ReactNode;
  description?: ReactNode;
  confirmLabel?: string;
  cancelLabel?: string;
  /** Danger is for what cannot be taken back. The focus then starts on the way out. */
  tone?: "accent" | "danger";
  /** A word to type before it can be confirmed. */
  word?: string;
}
export interface ConfirmDialogProps extends ConfirmOptions {
  /** More than words: what exactly will go, a box to tick. */
  children?: ReactNode;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** A promise keeps the dialog, busy, until it is done. One that fails says why and lets the person try again. */
  onConfirm: () => void | Promise<unknown>;
  onCancel?: () => void;
  size?: Size;
}

/** One question with two answers, each named for what it does. */
export function ConfirmDialog({ open, onOpenChange, onConfirm, onCancel, title, description, children, confirmLabel, cancelLabel, tone = "accent", word, size }: ConfirmDialogProps) {
  const labels = useLabels(), id = useId(), cancel = useRef<HTMLButtonElement>(null);
  const [busy, setBusy] = useState(false), [problem, setProblem] = useState<string | null>(null), [typed, setTyped] = useState("");
  const [was, setWas] = useState(open), run = useRef(0);
  if (was !== open) {
    setWas(open);
    if (open) { setBusy(false); setProblem(null); setTyped(""); }
  }
  const ready = !word || fold(typed.trim()) === fold(word);
  const accept = async () => {
    if (!ready || busy) return;
    const own = ++run.current;
    setProblem(null);
    try {
      const going = onConfirm();
      if (going instanceof Promise) { setBusy(true); await going; }
      if (own === run.current) onOpenChange(false);
    } catch (error) {
      if (own === run.current) setProblem(reasonOf(error, labels.failed));
    } finally {
      if (own === run.current) setBusy(false);
    }
  };
  return <Dialog open={open} onOpenChange={next => { if (!next) { onCancel?.(); onOpenChange(false); } }} role="alertdialog" width="sm" size={size} title={title} description={description} hideClose busy={busy} error={problem}
    onSubmit={() => void accept()} initialFocus={tone === "danger" && !word ? cancel : undefined}
    footer={<>
      <DialogClose><Button ref={cancel} aria-disabled={busy || undefined}>{cancelLabel ?? labels.cancel}</Button></DialogClose>
      <Button type="submit" variant="solid" tone={tone} busy={busy} aria-disabled={!ready || undefined} data-du-nav-start="">{confirmLabel ?? labels.confirm}</Button>
    </>}>
    {children || word ? <div className="du-navigation-confirm">
      {children}
      {word && <label className="du-navigation-confirm-word" htmlFor={id}><span>{labels.typeToConfirm(word)}</span>
        <TextField id={id} value={typed} onChange={setTyped} autoComplete="off" spellCheck={false} disabled={busy} data-autofocus="" /></label>}
    </div> : null}
  </Dialog>;
}

type Ask = ConfirmOptions & { onConfirm?: () => void | Promise<unknown> };

/** `const [ask, dialog] = useConfirm()` and, wherever `dialog` is drawn, `if (await ask({ title })) …`. */
export function useConfirm(): readonly [(options: Ask) => Promise<boolean>, ReactNode] {
  const [asked, setAsked] = useState<Ask | null>(null), [open, setOpen] = useState(false), answer = useRef<((yes: boolean) => void) | null>(null);
  const settle = useEvent((yes: boolean) => { answer.current?.(yes); answer.current = null; });
  const ask = useEvent((options: Ask) => new Promise<boolean>(resolve => {
    // A second question takes the first one's place, which counts as no.
    settle(false);
    answer.current = resolve;
    setAsked(options);
    setOpen(true);
  }));
  useLayoutEffect(() => () => settle(false), [settle]);
  const { onConfirm, ...words } = asked ?? { title: "" } as Ask;
  const dialog = <ConfirmDialog {...words} open={open} onOpenChange={setOpen} onCancel={() => settle(false)}
    onConfirm={() => { const going = onConfirm?.(); return going instanceof Promise ? going.then(() => settle(true)) : settle(true); }} />;
  return useMemo(() => [ask, dialog] as const, [ask, asked, open]);
}

export interface DrawerProps extends CloseRules {
  open: boolean;
  onOpenChange: (open: boolean, reason: DismissReason) => void;
  side?: "left" | "right" | "bottom";
  title?: ReactNode;
  description?: ReactNode;
  /** The name when there is no title. */
  label?: string;
  actions?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
  /** Its width, or its height at the bottom. */
  breadth?: number;
  defaultBreadth?: number;
  minBreadth?: number;
  maxBreadth?: number;
  onBreadthChange?: (breadth: number) => void;
  /** Lets its edge be dragged. */
  resizable?: boolean;
  /** False leaves the page beside it in use. */
  modal?: boolean;
  /** Keeps it, and what it puts out of reach, to one part of the page. That part needs a position of its own. */
  container?: HTMLElement | null;
  /** Only the content, with no head and no room around it. */
  bare?: boolean;
  size?: Size;
  className?: string;
}

/** A page's own side room, slid in over it. */
export function Drawer({
  open, onOpenChange, side = "right", title, description, label, actions, footer, children, breadth: held, defaultBreadth = side === "bottom" ? 320 : 380, minBreadth = 240, maxBreadth = 720,
  onBreadthChange, resizable, modal = true, container, bare, size, className, dismissable = true, busy, beforeClose,
}: DrawerProps) {
  const labels = useLabels(), own = useSize(size), id = useId(), panel = useRef<HTMLDivElement>(null), body = useRef<HTMLDivElement>(null), scene = useRef<HTMLDivElement>(null);
  const [breadth, setBreadth] = useControlled(held, defaultBreadth, onBreadthChange);
  const close = useClosing({ dismissable, busy, beforeClose }, panel, why => onOpenChange(false, why));
  const ground = useGround(close), present = usePresence(open, scene);
  const { wrap } = useLayer({ open, panel, onDismiss: close, modal, outside: false, escape: modal, focus: bare ? node => focusables(node)[0] : node => starting(body.current, node) });
  useEdges(body, panel, present && !bare);
  if (!present) return null;
  return <Portal open={open} container={container}>
    <div ref={scene} className="du-navigation-ground" data-drawer={side} data-modal={modal ? "" : undefined} data-state={open ? "open" : "closed"} {...ground}>
      <div ref={panel} role={modal ? "dialog" : "complementary"} aria-modal={modal || undefined} aria-label={title ? undefined : label} aria-labelledby={title ? id : undefined} tabIndex={-1}
        data-du-nav-layer="" data-size={own} data-side={side} className={cx("du-navigation-drawer du-navigation-scope", className)} onKeyDown={modal ? loopTab : undefined}
        style={{ [side === "bottom" ? "height" : "width"]: breadth }}>
        {resizable && <ResizeEdge upright={side !== "bottom"} way={side === "left" ? 1 : -1} value={breadth} min={minBreadth} max={maxBreadth} className="du-navigation-drawer-edge"
          label={(side === "bottom" ? labels.resizeRow : labels.resize)(label ?? (typeof title === "string" ? title : ""))} onChange={setBreadth} onReset={() => setBreadth(defaultBreadth)} />}
        {wrap(<Closing value={close}>{bare ? children : <>
          {(title || dismissable) && <header className="du-navigation-dialog-head">
            <div className="du-navigation-dialog-words">{title && <h2 id={id} className="du-navigation-dialog-title">{title}</h2>}{description && <p className="du-navigation-dialog-detail">{description}</p>}</div>
            {actions}
            {dismissable && <IconButton size="sm" icon="close" label={labels.close} onClick={() => close("close")} />}
          </header>}
          <div ref={body} className="du-navigation-dialog-body du-navigation-scroll">{children}</div>
          {footer && <footer className="du-navigation-dialog-foot"><div className="du-navigation-dialog-acts">{footer}</div></footer>}
        </>}</Closing>)}
      </div>
    </div>
  </Portal>;
}
