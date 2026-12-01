import { dismiss, useToasts } from "../core/toasts.ts";
import { Box } from "../atoms/box.tsx";
import { ToastItem } from "../molecules/toast.tsx";
import "./toasts.css";

/// The toasts that stand over the window, newest last.
export function Toasts() {
  const shown = useToasts();
  return <Box className="toasts">{shown.map((t) => <ToastItem key={t.id} tone={t.tone} text={t.text} dismiss={() => dismiss(t.id)} />)}</Box>;
}
