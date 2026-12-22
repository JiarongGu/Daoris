import { useRef, type ComponentProps, type ReactNode } from "react";
import "./button.css";

/// The platform's own file dialog, many files at once. The same file can be picked again to replace what it gave before.
export function FilePick({ children, disabled, pick }: { children: ReactNode; disabled?: boolean; pick: (files: File[]) => void }) {
  const input = useRef<HTMLInputElement>(null);
  return <>
    <Button disabled={disabled} onClick={() => input.current?.click()}>{children}</Button>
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

export function Button({ size = "sm", variant = "default", full, children, title, disabled, onClick, command,
  "aria-label": label, "aria-expanded": expanded, "aria-current": current, "aria-haspopup": popup,
  role, id, tabIndex, "aria-selected": selected, "aria-controls": controls, "aria-description": description }: {
  full?: boolean;
  command?: string;
  size?: "sm" | "square"; variant?: "default" | "ghost" | "primary" | "danger";
} & Pick<ComponentProps<"button">, "children" | "title" | "disabled" | "onClick" | "aria-label" | "aria-expanded" | "aria-current" |
  "role" | "id" | "tabIndex" | "aria-selected" | "aria-controls" | "aria-haspopup" | "aria-description">) {
  return <button type="button" title={title} disabled={disabled} onClick={onClick}
    role={role} id={id} tabIndex={tabIndex} aria-selected={selected} aria-controls={controls}
    data-command={command} aria-label={label} aria-expanded={expanded} aria-current={current} aria-haspopup={popup}
    aria-description={description}
    className={`button ${variant} ${size}${full ? " full" : ""}`}>{children}</button>;
}
