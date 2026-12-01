import { useHost } from "../core/host.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Note } from "../molecules/note.tsx";
import "./silent.css";

/// Said when the host stops answering: what the window shows is the last it said, and when. It draws over the window and covers nothing of it, so the rows, the composer and its
/// unsent words all stay as they are; it goes when the host speaks again.
export function Silent() {
  const host = useHost();
  if (!host.silent) return null;
  return <Box className="silent"><Note tone="caution">{host.when ? ui("silent.words", { time: host.when }) : ui("silent.never")}</Note></Box>;
}
