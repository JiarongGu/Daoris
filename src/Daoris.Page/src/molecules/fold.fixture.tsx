import { Box } from "../atoms/box.tsx";
import { Well } from "../atoms/well.tsx";
import { Fold } from "./fold.tsx";

/// A burst of tool runs as one counted line, opening to one mono line each.
export function Fixture() {
  return <Box className="gallery-stack gallery-wide"><Fold summary="3 tool runs"><Well>{"git status\nnpm run build\nnode --test"}</Well></Fold></Box>;
}
