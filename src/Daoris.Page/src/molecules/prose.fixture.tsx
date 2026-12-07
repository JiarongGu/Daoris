import { Box } from "../atoms/box.tsx";
import { Prose } from "./prose.tsx";

const written = "A paragraph with **bold**, `code` and a link to [Home](#home).\n\n- one\n- two\n\n1. first\n2. second\n\n```\nnpm run build\n```";

/// Paragraphs, lists, code and a link; Chinese as written; English in its own leading.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Prose text={written} />
      <Prose text={"画廊在开发服务器上显示每个原子和分子，用 Edge 截图。\n\n第二段：“引号”与省略号……"} />
      <Prose text="An English passage keeps English leading in a Chinese window." lang="en" />
    </Box>
  );
}
