import { useRef, useState, type ComponentProps, type ReactNode } from "react";
import { copy } from "../core/clipboard.ts";
import { ui } from "../core/translate.ts";
import { Icon, type IconName } from "./icon.tsx";
import "./button.css";

type Native = Pick<ComponentProps<"button">, "ref" | "children" | "title" | "disabled" | "onClick" | "aria-label" | "aria-expanded" | "aria-current" |
  "role" | "id" | "tabIndex" | "aria-selected" | "aria-pressed" | "aria-checked" | "aria-controls" | "aria-haspopup" | "aria-description">;

/// Every press in the window. One `primary` in a view moves the work on; `default` is any other act, `ghost` one that waits quietly among words,
/// `danger` one that ends or removes something.
/// A press on its way (`busy`) takes no second one and keeps the focus, which a disabled button would drop. One that cannot be pressed at all is
/// `disabled`, and its `title` says why.
export function Button({ size = "sm", variant = "default", full, busy, children, title, disabled, onClick, command, ref,
  "aria-label": label, "aria-expanded": expanded, "aria-current": current, "aria-haspopup": popup, "aria-checked": checked,
  role, id, tabIndex, "aria-selected": selected, "aria-pressed": pressed, "aria-controls": controls, "aria-description": description }: {
  full?: boolean; busy?: boolean; command?: string;
  size?: "sm" | "square" | "tight" | "nav" | "brand"; variant?: "default" | "ghost" | "primary" | "danger";
} & Native) {
  return <button type="button" ref={ref} title={title} disabled={disabled && !busy} onClick={busy ? undefined : onClick}
    role={role} id={id} tabIndex={tabIndex} aria-selected={selected} aria-pressed={pressed} aria-checked={checked} aria-controls={controls}
    data-command={command} aria-label={label} aria-expanded={expanded} aria-current={current} aria-haspopup={popup}
    aria-description={description} aria-busy={busy || undefined} aria-disabled={busy || undefined}
    className={`button ${variant} ${size}${full ? " full" : ""}`}>{children}</button>;
}

/// A button that is only its mark. The label is its name and its tip, so it is never a riddle.
export function IconButton({ icon, label, small, variant = "ghost", busy, disabled, onClick, command, ref, id,
  "aria-expanded": expanded, "aria-pressed": pressed, "aria-controls": controls, "aria-haspopup": popup }: {
  icon: IconName; label: string; small?: boolean; busy?: boolean; command?: string; variant?: "default" | "ghost" | "primary" | "danger";
} & Pick<Native, "ref" | "id" | "disabled" | "onClick" | "aria-expanded" | "aria-pressed" | "aria-controls" | "aria-haspopup">) {
  return <Button ref={ref} id={id} size={small ? "tight" : "square"} variant={variant} title={label} aria-label={label} busy={busy} disabled={disabled}
    onClick={onClick} command={command} aria-expanded={expanded} aria-pressed={pressed} aria-controls={controls} aria-haspopup={popup}><Icon name={icon} /></Button>;
}

/// Puts words on the clipboard and says so where it was pressed, until the pointer or the focus moves on.
export function Copy({ text, label = ui("copy") }: { text: string; label?: string }) {
  const [told, tell] = useState<"copied" | "copyFailed">();
  const take = async () => tell(await copy(text) ? "copied" : "copyFailed");
  const rest = () => tell(undefined);
  return <span className="copy" onPointerLeave={rest} onBlur={rest}>
    <IconButton small icon={told === "copied" ? "check" : told ? "alert" : "copy"} label={told ? ui(told) : label} onClick={() => void take()} />
    <span className="unseen" role="status">{told && ui(told)}</span>
  </span>;
}

/// The platform's own file dialog, many files at once. The same file can be picked again to replace what it gave before.
export function FilePick({ children, disabled, quiet, pick }: {
  children: ReactNode; disabled?: boolean; quiet?: boolean; pick: (files: File[]) => void;
}) {
  const input = useRef<HTMLInputElement>(null);
  return <>
    <Button disabled={disabled} variant={quiet ? "ghost" : "default"} onClick={() => input.current?.click()}><Icon name="attach" />{children}</Button>
    <input ref={input} type="file" multiple hidden onChange={event => {
      const files = [...event.currentTarget.files ?? []];
      event.currentTarget.value = "";
      if (files.length) pick(files);
    }} />
  </>;
}

/// The platform's own download of a text as a plain UTF-8 file.
export function Download({ children, name, text }: { children: ReactNode; name: string; text: string }) {
  return <a className="button default sm" download={name} href={"data:text/plain;charset=utf-8," + encodeURIComponent(text)}>{children}</a>;
}

/// The platform's own download of something that has to be read first. `read` gives its bytes, or nothing where they could not be had.
export function Save({ name, read, children, title, label }: {
  name: string; read: () => Promise<Blob | undefined>; children: ReactNode; title?: string; label?: string;
}) {
  const link = useRef<HTMLAnchorElement>(null);
  const [reading, wait] = useState(false);
  const save = async () => {
    wait(true);
    try {
      const file = await read();
      if (!file || !link.current) return;
      const address = URL.createObjectURL(file);
      link.current.href = address;
      link.current.click();
      // The browser takes hold of the file as the click is handled. A moment later it no longer needs the address.
      setTimeout(() => URL.revokeObjectURL(address), 60_000);
    } finally { wait(false); }
  };
  return <>
    <Button variant="ghost" title={title} aria-label={label} disabled={reading} onClick={() => void save()}>{children}</Button>
    <a ref={link} download={name} hidden />
  </>;
}
