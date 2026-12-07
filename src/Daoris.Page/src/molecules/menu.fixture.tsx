import { useEffect } from "react";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Menu } from "./menu.tsx";

const none = () => {};

/// A menu opened on arriving, with its head and three items (one with its tip), on the overlay ground.
export function Fixture() {
  useEffect(() => {
    // A resize closes a menu, and a capture resizes the window as it takes its picture: here a resize stops before the menu hears it.
    const hold = (event: Event) => event.stopImmediatePropagation();
    window.addEventListener("resize", hold, true);
    document.querySelector<HTMLElement>(".menu-list")?.showPopover();
    return () => window.removeEventListener("resize", hold, true);
  }, []);
  return (
    <Box className="gallery-row">
      <Menu label={ui("lines.act.hand-over")} head={<Text tone="faint">{ui("lines.act.hand-over.tip")}</Text>} items={[
        { label: ui("lines.act.hand-to", { agent: "claude-code" }), choose: none },
        { label: ui("lines.act.hand-to", { agent: "codex" }), choose: none },
        { label: ui("lines.act.finish"), tip: ui("lines.act.finish.tip"), choose: none },
      ]} />
    </Box>
  );
}
