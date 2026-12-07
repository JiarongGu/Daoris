import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Button, Link } from "./button.tsx";
import { Icon } from "./icon.tsx";

const variants = ["primary", "default", "ghost", "danger", "search"] as const;

/// Each variant at each size, pressed, held and disabled; and a link to a place.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      {variants.map((variant) => (
        <Box key={variant} className="gallery-row">
          <Button variant={variant}>{ui("lines.act.say")}</Button>
          <Button variant={variant} size="sm">{ui("map.act.refresh")}</Button>
          <Button variant={variant} size="square" aria-label={ui("rail.close")}><Icon name="close" /></Button>
          <Button variant={variant} size="sm-square" aria-label={ui("map.act.add")}><Icon name="plus" /></Button>
          <Button variant={variant} aria-pressed>{ui("account.next")}</Button>
          <Button variant={variant} holding>{ui("lines.act.stop")}</Button>
          <Button variant={variant} disabled>{ui("act.sending")}</Button>
        </Box>
      ))}
      <Link href="#settings/accounts">{ui("place.accounts")}</Link>
    </Box>
  );
}
