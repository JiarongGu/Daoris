import "./switch.css";

/// One thing on or off. The press is the change. Its label names the thing, which the words beside it may only imply.
export function Switch({ label, on, disabled, title, change }: {
  label: string; on: boolean; disabled?: boolean; title?: string; change: (on: boolean) => void;
}) {
  return <button type="button" role="switch" className="switch" aria-checked={on} aria-label={label} title={title}
    disabled={disabled} onClick={() => change(!on)}><span aria-hidden="true" /></button>;
}
