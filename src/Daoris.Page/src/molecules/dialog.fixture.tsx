import { ui } from "../core/translate.ts";
import { Heading, Paragraph } from "../atoms/text.tsx";
import { Dialog } from "./dialog.tsx";

/// The floating box on its scrim, at the shortcuts sheet's width.
export function Fixture() {
  return (
    <Dialog className="gallery-dialog" label={ui("keys.title")} onClose={() => {}}>
      <Heading level={2}>{ui("keys.title")}</Heading>
      <Paragraph tone="faint">{ui("palette.hint")}</Paragraph>
    </Dialog>
  );
}
