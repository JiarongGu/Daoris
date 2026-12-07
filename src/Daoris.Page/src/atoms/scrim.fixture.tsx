import { ui } from "../core/translate.ts";
import { Scrim } from "./scrim.tsx";
import { Paragraph, Text } from "./text.tsx";

/// The veil over the window, with the page under it.
export function Fixture() {
  return <><Paragraph>{ui("boundary.behind")}</Paragraph><Scrim onClose={() => {}}><Text tone="strong">{ui("keys.close")}</Text></Scrim></>;
}
