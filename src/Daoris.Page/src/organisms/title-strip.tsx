import { ui } from "../core/translate.ts";
import type { Row } from "../gen/views.ts";
import { useCaption } from "../core/window.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Mark } from "../atoms/mark.tsx";
import { ResizeHandle } from "../atoms/resize-handle.tsx";
import { Text } from "../atoms/text.tsx";
import "./title-strip.css";

export function TitleStrip({ shown, toggle, search, updates, visit }: {
  shown: boolean; toggle: () => void; search: () => void; updates: Row[]; visit: (place: string) => void;
}) {
  const caption = useCaption();
  return (
    <Box as="header" region="title-strip" fill="page" padding="start" selectable={false} edge="bottom" data-strip=""
      onPointerDown={caption.onPointerDown} onMouseDown={caption.onMouseDown} onDoubleClick={caption.onDoubleClick} onContextMenu={caption.onContextMenu}>
      {caption.hosted && !caption.maximized &&
        <ResizeHandle edge="top" onPointerDown={caption.onResize} />}
      <Button size="square" variant="ghost" onClick={toggle} aria-expanded={shown} title={ui("sidebar")} aria-label={ui("sidebar")}><Icon name="side" /></Button>
      <Mark /><Text tone="strong">{ui("views.shell")}</Text>
      <Button variant="ghost" onClick={search} title={ui("searchAll")}><Icon name="search" /><Text tone="preview">{ui("search")}</Text></Button>
      <Box aria-live="polite">
        {updates[0] && <Button variant="ghost" onClick={() => visit(updates[0]!.id)}
          title={ui("sessionUpdate", { title: updates[0].text ?? ui("views.session") })}>
          <Text tone="live">● {updates.length}</Text><Text tone="caption">{ui("unread")}</Text>
        </Button>}
      </Box>
      {caption.hosted && <Box region="title-strip-room" reference={caption.room} aria-hidden="true">
        <Box region="caption-slot" /><Box region="caption-slot" /><Box region="caption-slot" />
      </Box>}
    </Box>
  );
}
