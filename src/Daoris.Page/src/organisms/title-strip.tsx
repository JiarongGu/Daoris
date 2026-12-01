import { comboOf } from "../core/keys.ts";
import { show as open } from "../core/overlay.ts";
import { toggleRail, toggleSide, useRailShown, useSideShown } from "../core/rail.ts";
import { addressOf, goBack, goForward, useHistory } from "../core/router.ts";
import { show, ui } from "../core/translate.ts";
import { useBindings } from "../core/use-keys.ts";
import { useRow } from "../core/views.tsx";
import { useCaption } from "../core/window.ts";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Count } from "../atoms/chip.tsx";
import { Icon, type Glyph } from "../atoms/icon.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Text } from "../atoms/text.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./title-strip.css";

/// A region's toggle as the core words it, where the place has the region: pressed is shown (the window keeps whether it is), and its key is printed in its tip.
function Toggle({ id, glyph, shown, combo, onPress }: { id: string; glyph: Glyph; shown: boolean; combo: string; onPress: () => void }) {
  const row = useRow(id);
  if (!row) return null;
  const label = `${show(row.title)} (${combo})`;
  return <Button size="square" variant="ghost" onClick={onPress} aria-pressed={shown} title={label} aria-label={label}><Icon name={glyph} /></Button>;
}

/// What waits on the owner, the one count in the window, as the core words it: its mark, its words (its count alone where the strip is narrow, and nothing there
/// when the row carries no count), and a press that goes where the row says.
function Waits() {
  const row = useRow("strip/waiting");
  if (!row) return null;
  const words = show(row.title);
  return (
    <Box className="title-strip-waits" data-quiet={row.detail ? undefined : ""}>
      <Link href={addressOf(row.opens ?? "home")} label={words}>
        <StateMark state={row.state} quiet><Box className="title-strip-words"><Text>{words}</Text></Box></StateMark>
        {row.detail ? <Count tone="you">{show(row.detail)}</Count> : null}
      </Link>
    </Box>
  );
}

/// The window's own title bar: the mark and Back and Forward; the command centre, which says where the owner is and opens the palette; what waits on the owner,
/// the toggles of the regions the place has, and the room where the window paints its caption buttons. Its own space is the window's caption (`useCaption`).
export function TitleStrip() {
  const caption = useCaption();
  const title = useRow("strip/title");
  const reach = useHistory();
  const table = useBindings();
  const palette = ui("keys.palette");
  return (
    <Box as="header" className="title-strip" label={ui("strip.label")} data-strip="" data-maximized={caption.maximized ? "yes" : "no"}
      onPointerDown={caption.onPointerDown} onDoubleClick={caption.onDoubleClick} onContextMenu={caption.onContextMenu}>
      {caption.hosted ? <Box className="title-strip-sizer" aria-hidden="true" onPointerDown={caption.onResize} /> : null}
      <Box className="title-strip-start" data-strip="">
        <Box className="title-strip-mark" data-strip=""><Icon name="mark" /></Box>
        <Button size="square" variant="ghost" onClick={goBack} disabled={!reach.back} title={ui("strip.back")} aria-label={ui("strip.back")}><Icon name="back" /></Button>
        <Button size="square" variant="ghost" onClick={goForward} disabled={!reach.forward} title={ui("strip.forward")} aria-label={ui("strip.forward")}><Icon name="chevron" /></Button>
      </Box>
      <Box className="title-strip-centre" data-strip="">
        <Button variant="search" onClick={() => open({ kind: "palette", side: false })} title={palette} aria-label={title ? `${palette}: ${show(title.title)}` : palette}>
          <Icon name="search" /><Text>{title ? show(title.title) : ""}</Text><Kbd>{comboOf(table, "palette") ?? ""}</Kbd>
        </Button>
      </Box>
      <Box className="title-strip-end" data-strip="">
        <Waits />
        <Toggle id="strip/side" glyph="side" shown={useSideShown()} combo={comboOf(table, "side") ?? ""} onPress={toggleSide} />
        <Toggle id="strip/rail" glyph="rail" shown={useRailShown()} combo="Ctrl+Alt+B" onPress={toggleRail} />
        {caption.hosted ? <Box className="title-strip-room" reference={caption.room} aria-hidden="true"><Box /><Box /><Box /></Box> : null}
      </Box>
    </Box>
  );
}
