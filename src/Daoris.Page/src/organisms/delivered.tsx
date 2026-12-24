import { useState } from "react";
import type { Visit } from "../core/navigation.ts";
import type { Pane, Store } from "../core/store.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Reader, takes } from "../molecules/reader.tsx";
import { opens } from "./desk.ts";
import { Opened } from "./files.tsx";
import "./delivered.css";

/// One thing beside its conversation, read by the reader that reads it anywhere else: laid out for its kind, its source and its other versions one press
/// off. What stands around it already names it. How it is being read is kept here, so the column beside the page stays as the person left it.
export const Delivered = part(function Delivered({ store, id, name, path, text, line, written, visit, open }: {
  store: Store; /** The conversation or task it stands beside. */ id: string; name: string; /** Where it stands in the folder. */ path?: string;
  /** Its words, where they were given and stand in no folder. */ text?: string;
  /** Where the agent was at work in it. */ line?: number; written?: number; visit: Visit;
  /** Goes on to another file, named from inside this one. */ open: (path: string) => void;
}) {
  const subject = store.read().rows.get(id), [way, set] = useState<Pane>({ tab: "file", path: path ?? name, line });
  if (!subject) return null;
  const pane = { ...way, observation: written };
  const choose = (to: Pane) => to.path === pane.path ? set(to) : to.path && open(to.path);
  return <Box data-page-slot="" region="output-document">
    {path !== undefined ? <Opened labelled store={store} pane={pane} choose={choose} subject={subject} visit={visit} path={path} saveAs={name} written={written} />
      : <Box layout="stack" padding="regular"><Reader bare store={store} pane={pane} choose={choose} name={name} text={text}
        follow={address => opens({ store, pane, choose }, address)} acts={takes({ store, visit, name, text: async () => ({ text }) })} /></Box>}
  </Box>;
});
