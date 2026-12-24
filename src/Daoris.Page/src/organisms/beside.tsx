import type { Pane, Store } from "../core/store.ts";
import { besideOf, type Beside as Kind } from "../core/desk.ts";
import type { Visit } from "../core/navigation.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button, IconButton } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading } from "../atoms/text.tsx";
import { Tabs } from "../molecules/tabs.tsx";
import { Inspector } from "./inspector.tsx";
import { Overview } from "./overview.tsx";
import { Panels } from "./panels.tsx";
import "./beside.css";

export const besideTitle = (kind: string) =>
  kind === "inspect" ? ui("inspect.open") : kind === "work" ? ui("beside.work") : ui("extensions.title");

/// The column beside a page: its overview, an agent's files and changes, or what the extensions show. One head names what is out, leads to the others the
/// page offers, and puts the column away. Only what is read can take the whole window.
export const Beside = part(function Beside({ store, pane, kinds, overlay, full, fill, turn, close, visit }: {
  store: Store; pane: Pane; kinds: Kind[]; overlay: boolean; full: boolean; fill: () => void; turn: (kind: Kind) => void; close: () => void; visit: Visit;
}) {
  const kind = besideOf(pane), several = kinds.length > 1;
  const team = pane.tab === "team", back = () => store.choosePane({ tab: "work" });
  const title = (key: string) => team && key === "work" ? <><Icon name="back" />{besideTitle(key)}</> : besideTitle(key);
  return <>
    <Box region="beside-head" padding="compact" edge="bottom">
      {several ? <Tabs nested panel="beside" label={ui("beside.title")} options={kinds} display={title} value={kind}
        choose={next => { if (next !== kind) turn(next as Kind); else if (team) back(); }} />
        : team ? <Button id="beside-work" variant="ghost" onClick={back}>{title(kind)}</Button> : <Heading>{besideTitle(kind)}</Heading>}
      <Box layout="toolbar">
        {(kind !== "work" || full) && <IconButton small icon={full ? "shrink" : "expand"} label={ui("desk.full")} aria-pressed={full} onClick={fill} />}
        <IconButton small icon="close" label={ui("inspect.close")} onClick={close} />
      </Box>
    </Box>
    <Box region="beside-view" id="beside" role={several ? "tabpanel" : undefined} aria-labelledby={several ? "beside-" + kind : undefined}>
      {kind === "inspect" ? <Inspector key={store.read().place} store={store} pane={pane} visit={visit} overlay={overlay} />
        : kind === "work" ? <Overview store={store} visit={visit} /> : <Panels store={store} visit={visit} />}
    </Box>
  </>;
});
