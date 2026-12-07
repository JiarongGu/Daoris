import { Box } from "./box.tsx";
import { Well } from "./well.tsx";

const output = Array.from({ length: 40 }, (_, n) => `line ${n + 1}: ok`).join("\n");

/// A file's text from its start, and an agent's last lines kept in view.
export function Fixture() {
  return <Box className="gallery-stack gallery-wide"><Well>{"# README\n\nA file's text, as written."}</Well><Well follow>{output}</Well></Box>;
}
