import "./kbd.css";

/// A key as it is printed on a keyboard: the combo of a binding, drawn on the sunken ground in mono.
export function Kbd({ children }: { children: string }) {
  return <kbd className="kbd">{children}</kbd>;
}
