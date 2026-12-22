import type { ClipboardEvent, DragEvent } from "react";
import type { Store } from "../core/store.ts";
import { attach, detach } from "../core/materials.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, FilePick } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Fold } from "./facts.tsx";

export function fileInput(store: Store, row: string) {
  const receive = (event: DragEvent | ClipboardEvent) => {
    const files = "dataTransfer" in event ? event.dataTransfer.files : event.clipboardData.files;
    if (!files.length) return;
    event.preventDefault();
    void attach(store.actions, row, Array.from(files));
  };
  return {
    onDragOver(event: DragEvent) { if (event.dataTransfer.types.includes("Files")) event.preventDefault(); },
    onDrop: receive, onPaste: receive,
  };
}

type Current = { name: string; text: string; revision: number };

/// The files picked for this draft, each by its own name: removable, marked when empty or when it replaces the task's current version.
export function Picked({ store, row, current = [] }: { store: Store; row: string; current?: readonly Current[] }) {
  const { actions } = store;
  const { materials = [], unreadable, reading } = actions.draft(row);
  return <Box layout="stack" region="materials">
    <Box layout="toolbar">
      <FilePick pick={files => void attach(actions, row, files)}>{ui("materials.add")}</FilePick>
      {!!reading && <Text tone="wait">{ui("materials.reading")}</Text>}
    </Box>
    {unreadable && <Text tone="warning">{ui("materials.unreadable", { names: unreadable.join(", ") })}</Text>}
    {materials.map(({ name, text }) => {
      const old = current.find(m => m.name === name);
      return <Box key={name} layout="toolbar">
        <Text tone="strong">{name}</Text>
        {!text && <Text tone="muted">{ui("materials.empty")}</Text>}
        {old && <Text tone="caption">{ui("materials.replaces", { number: String(old.revision) })}</Text>}
        <Button onClick={() => detach(actions, row, name)}>{ui("roles.remove")}</Button>
      </Box>;
    })}
  </Box>;
}

/// The task's materials as they stand now: each file's current version and its exact text.
export function Materials({ materials }: { materials?: readonly Current[] }) {
  if (!materials?.length) return null;
  return <Box layout="stack" region="materials">
    <Text tone="strong">{ui("materials")}</Text>
    {materials.map(({ name, text, revision }) => <Fold key={name} summary={<>
      <Text tone="strong">{name}</Text><Text tone="caption">{ui("materials.revision", { number: String(revision) })}</Text>
      {!text && <Text tone="muted">{ui("materials.empty")}</Text>}
    </>}><Paragraph lines>{text}</Paragraph></Fold>)}
  </Box>;
}
