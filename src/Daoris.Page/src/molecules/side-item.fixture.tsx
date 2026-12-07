import { Box } from "../atoms/box.tsx";
import { at, later } from "../gallery/rows.ts";
import { SideItem } from "./side-item.tsx";

/// In the side panel's width: the current one, the owner's, a long title cut, one that opens nothing, and one without a line under it.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide gallery-narrow">
      <SideItem href="#s/one" data="s/one" state="Working" title="Rebuild the gallery" sub="daoris · main" iso={at} current />
      <SideItem href="#s/two" data="s/two" state="NeedsYou" title="整理设置页的文字" sub="daoris" iso={later} current={false} />
      <SideItem href="#s/three" data="s/three" state="Failed" title="A long title that runs past the side panel's width and is cut" sub="shenora" iso={at} current={false} />
      <SideItem data="s/four" state="Done" title="Opens nothing" current={false} />
      <SideItem href="#s/five" data="s/five" state="Idle" title="No line under it" current={false} />
    </Box>
  );
}
