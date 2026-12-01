import { dismiss, useToasts } from "../core/toasts.ts";
import { useAnnounced } from "../core/host.ts";
import { addressOf } from "../core/router.ts";
import { show, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { ToastItem } from "../molecules/toast.tsx";
import "./toasts.css";

/// The toasts that stand over the window, newest last: the short outcomes that leave by themselves, then a toast that stays for each wait on the owner the host says is not yet
/// shown (it goes when the host stops listing it: the wait is shown or over), each with a door to the place that shows it.
export function Toasts() {
  const shown = useToasts();
  const waits = useAnnounced();
  return (
    <Box className="toasts">
      {shown.map((t) => <ToastItem key={t.id} tone={t.tone} text={t.text} dismiss={() => dismiss(t.id)} />)}
      {waits.map((w) => <ToastItem key={w.row} tone="you" text={show(w.text)} door={{ label: ui("announce.open"), href: addressOf(w.opens) }} />)}
    </Box>
  );
}
