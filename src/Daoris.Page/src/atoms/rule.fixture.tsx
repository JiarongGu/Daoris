import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Rule } from "./rule.tsx";

/// Plain, labelled (a step where the work moved) and dashed (the read mark).
export function Fixture() {
  return <Box className="gallery-stack gallery-wide"><Rule /><Rule label={ui("transcript.newest")} /><Rule dashed /></Box>;
}
