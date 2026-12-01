import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import "./toast.css";

/// A short outcome that leaves by itself: `ok` or `error`, with a press to dismiss it. It floats, so it alone of the cards has a shadow.
export function ToastItem({ tone, text, dismiss }: { tone: "ok" | "error"; text: string; dismiss: () => void }) {
  return (
    <Box className={`toast ${tone}`} role="status">
      <Icon name={tone === "ok" ? "done" : "failed"} />
      <Text>{text}</Text>
      <Button variant="ghost" size="square" aria-label={ui("toast.dismiss")} onClick={dismiss}><Icon name="close" /></Button>
    </Box>
  );
}
