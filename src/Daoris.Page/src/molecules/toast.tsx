import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import "./toast.css";

/// A short outcome that leaves by itself, `ok` or `error`, with a press to dismiss it; or, as `you`, a wait on the owner that stays (no dismissal) with a door to the place that
/// shows it. It floats, so it alone of the cards has a shadow.
export function ToastItem({ tone, text, dismiss, door }: { tone: "ok" | "error" | "you"; text: string; dismiss?: () => void; door?: { label: string; href: string } }) {
  return (
    <Box className={`toast ${tone}`} role="status">
      <Icon name={tone === "ok" ? "done" : tone === "you" ? "needs" : "failed"} />
      <Text>{text}</Text>
      {door ? <Link href={door.href}>{door.label}</Link> : null}
      {dismiss ? <Button variant="ghost" size="square" aria-label={ui("toast.dismiss")} onClick={dismiss}><Icon name="close" /></Button> : null}
    </Box>
  );
}
