import { dismiss, useToasts } from "../core/toasts.ts";
import { useGoto } from "../core/host.ts";
import { addressOf } from "../core/router.ts";
import { usePress, useRow } from "../core/views.tsx";
import { show, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { ToastItem } from "../molecules/toast.tsx";
import "./toasts.css";

/// The one toast of the window, at the top right under the strip: a short outcome that leaves by itself, else the soonest wait on the owner the host lists in `shell/announce` (it says how many
/// more wait, opens the place that shows it, and its close counts every wait as shown), else a source that failed to load and is retried. The host decides which waits there are and in which order;
/// a window drawn again keeps the toast, which is a row like any other. A click on a notice outside the window opens its place.
export function Toasts() {
  const outcome = useToasts().at(-1);
  const wait = useRow("shell/announce");
  const failing = useRow("shell/failed")?.children ?? [];   // the page counts the children and no other number
  const failed = useRow(failing[0] ?? "");
  const press = usePress();
  useGoto();
  const more = wait?.figures?.more ?? 0;
  return (
    <Box className="toasts">
      {outcome ? <ToastItem tone={outcome.tone} text={outcome.text} dismiss={() => dismiss(outcome.id)} />
        : wait?.opens ? <ToastItem tone="you" text={more > 0 ? `${show(wait.title)} · ${ui("announce.more", { n: String(more) })}` : show(wait.title)} door={{ label: ui("announce.open"), href: addressOf(wait.opens) }} dismiss={() => void press(wait.id, "dismiss", wait.version)} />
        : failed ? <ToastItem tone="error" text={failing.length > 1 ? `${show(failed.title)} · ${ui("failed.more", { n: String(failing.length - 1) })}` : show(failed.title)} /> : null}
    </Box>
  );
}
