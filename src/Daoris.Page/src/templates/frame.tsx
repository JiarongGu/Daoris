import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { TitleStrip } from "../organisms/title-strip.tsx";
import "./frame.css";

/// The window's frame: the title strip across the top, mounted once above every place so that the focus in it, the window's maximized state and the caption room it
/// reports outlive a move from one place to another, and the place below it.
export function Frame({ children }: { children: ReactNode }) {
  return <Box className="frame"><TitleStrip /><Box className="frame-place">{children}</Box></Box>;
}
