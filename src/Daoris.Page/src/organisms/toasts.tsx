import { dismiss, useToasts } from "../core/toasts.ts";
import { useGoto } from "../core/host.ts";
import { addressOf } from "../core/router.ts";
import { useRow } from "../core/views.tsx";
import { show, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { ToastItem } from "../molecules/toast.tsx";
import "./toasts.css";

/// A toast that stays for a wait on the owner the shell lists as not yet shown (it goes when the host stops listing it: the wait is shown or over), with a door to the place that shows it.
function Waiting({ id }: { id: string }) {
  const row = useRow(id);
  if (!row?.opens) return null;
  return <ToastItem tone="you" text={show(row.title)} door={{ label: ui("announce.open"), href: addressOf(row.opens) }} />;
}

/// A source that failed to load and is retried: a toast that stays until the host stops listing it (the source is up again).
function Failed({ id }: { id: string }) {
  const row = useRow(id);
  return row ? <ToastItem tone="error" text={show(row.title)} /> : null;
}

/// The toasts that stand over the window, newest last: the short outcomes that leave by themselves, then the waits the host lists in `shell/announced`, which are rows like any other
/// (so a window drawn again keeps them). A click on a notice outside the window opens its place.
export function Toasts() {
  const shown = useToasts();
  const waits = useRow("shell/announced");
  const failed = useRow("shell/failed");
  useGoto();
  return (
    <Box className="toasts">
      {shown.map((t) => <ToastItem key={t.id} tone={t.tone} text={t.text} dismiss={() => dismiss(t.id)} />)}
      {(failed?.children ?? []).map((id) => <Failed key={id} id={id} />)}
      {(waits?.children ?? []).map((id) => <Waiting key={id} id={id} />)}
    </Box>
  );
}
