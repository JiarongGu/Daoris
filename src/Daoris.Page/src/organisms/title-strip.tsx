import { ui } from "../core/translate.ts";
import { useCaption } from "../core/window.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Mark } from "../atoms/mark.tsx";
import { ResizeHandle } from "../atoms/resize-handle.tsx";
import { Text } from "../atoms/text.tsx";
import "./title-strip.css";

export function TitleStrip({ shown, toggle }: { shown: boolean; toggle: () => void }) {
  const caption = useCaption();
  return (
    <Box as="header" region="title-strip" fill="page" padding="start" selectable={false} edge="bottom" data-strip=""
      onPointerDown={caption.onPointerDown} onMouseDown={caption.onMouseDown} onDoubleClick={caption.onDoubleClick} onContextMenu={caption.onContextMenu}>
      {caption.hosted && !caption.maximized &&
        <ResizeHandle edge="top" onPointerDown={caption.onResize} />}
      <Button size="square" variant="ghost" onClick={toggle} aria-expanded={shown} title={ui("sidebar")} aria-label={ui("sidebar")}><Icon name="side" /></Button>
      <Mark /><Text tone="strong">{ui("views.shell")}</Text>
      {caption.hosted && <Box region="title-strip-room" reference={caption.room} aria-hidden="true">
        <Box region="caption-slot" /><Box region="caption-slot" /><Box region="caption-slot" />
      </Box>}
    </Box>
  );
}
