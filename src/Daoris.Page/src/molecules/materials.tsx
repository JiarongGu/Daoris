import { useState, type ClipboardEvent } from "react";
import { AttachmentTray } from "@daoris/ui/prompt";
import type { KeptFile } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { attach, inline, lengthy, paste, pasteFiles } from "../core/materials.ts";
import { pictureOf, usePicture } from "../core/pictures.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, FilePick } from "../atoms/button.tsx";
import { CodeView } from "../atoms/code.tsx";
import { DocumentPreview } from "../atoms/document.tsx";
import { Picture } from "../atoms/picture.tsx";
import { size } from "../atoms/size.ts";
import { Text } from "../atoms/text.tsx";
import { attachmentsOf, fileActs } from "./draft.ts";
import { Fold } from "./facts.tsx";

/// Files dropped on the words or pasted into them go with them, and so does a passage too long to read in a message. An office program puts a
/// picture beside the text it copies: the text is what was meant.
export function fileInput({ actions }: Store, row: string) {
  return {
    carries: (data: DataTransfer | null) => !!data?.types.includes("Files"),
    drop(data: DataTransfer) { void attach(actions, row, [...data.files]); },
    paste(event: ClipboardEvent) {
      const text = event.clipboardData.getData("text/plain");
      const files = [...event.clipboardData.files].filter(file => !text || !file.type.startsWith("image/"));
      if (!files.length && !lengthy(text)) return;
      event.preventDefault();
      if (files.length) void pasteFiles(actions, row, files, number => ui("materials.picture", { number: String(number) }));
      else paste(actions, row, text, number => ui("materials.pasted", { number: String(number) }));
    },
  };
}

export function AddFiles({ store: { actions }, row, done }: { store: Store; row: string; done?: () => void }) {
  return <FilePick quiet pick={files => { void attach(actions, row, files); done?.(); }}>{ui("materials.add")}</FilePick>;
}

export type Current = { name: string; text: string; revision: number; file?: KeptFile };

/// The files that go with the words, on the same cards as in every other box. A text or a picture opens under them, and a text can move into the words.
/// `done` returns to the words.
export function Picked({ store, row, current = [], done }: {
  store: Store; row: string; current?: readonly Current[]; done?: () => void;
}) {
  const { actions } = store, draft = actions.draft(row), [shown, show] = useState<string>(), opened = draft.materials?.find(file => file.name === shown), picture = usePicture(store, pictureOf(opened?.file));
  const files = attachmentsOf(draft, store.pictures, current), acts = fileActs(actions, row);
  if (!files.length) return null;
  return <Box layout="stack" region="materials">
    <AttachmentTray items={files} onOpen={id => show(shown === id ? undefined : id)} onRemove={id => { acts.onRemove(id); done?.(); }}
      onRetry={acts.onRetry} onRetryAll={acts.onRetryAll} onClear={acts.onClear} />
    {opened?.file && pictureOf(opened.file) && <Picture key={opened.name} name={opened.name} source={picture} missing={ui("picture.missing")} />}
    {opened && !opened.file && <>
      <CodeView path={opened.name} text={opened.text} wrapped />
      <Box layout="toolbar"><Button variant="ghost" onClick={() => { inline(actions, row, opened.name); done?.(); }}>{ui("materials.intoText")}</Button></Box>
    </>}
  </Box>;
}

type Open = (name: string, revision: number) => void;

/// Files that came with a task or a change to it: each by its name and version, and what a text says behind it. `open` reads one on the desk,
/// where its versions can be compared and it can be taken away. Of many the first stand here and the rest are drawn once they are asked for.
export function Files({ materials, open }: { materials: readonly Current[]; open?: Open }) {
  const [all, show] = useState(false), first = materials.length > 7 ? 6 : materials.length;
  const lines = (some: readonly Current[]) => some.map(({ name, text, revision, file }) => {
    const about = <><Text tone="strong">{name}</Text><Text tone="caption">{ui("materials.revision", { number: String(revision) })}</Text>
      {file ? <Text tone="caption">{size(file.bytes)}</Text> : !text && <Text tone="muted">{ui("materials.empty")}</Text>}</>;
    const beside = open && <Button variant="ghost" onClick={() => open(name, revision)}>{ui("desk.beside")}</Button>;
    return file ? <Box key={name} layout="toolbar">{about}{beside}</Box> : <Fold key={name} summary={about}>
      <DocumentPreview path={name} text={text} complete />
      {beside && <Box layout="toolbar">{beside}</Box>}
    </Fold>;
  });
  return <>{lines(materials.slice(0, first))}
    {first < materials.length && <Fold lazy open={all} onToggle={show} summary={<Text tone="caption">{ui("handout.files.more", { number: String(materials.length - first) })}</Text>}>
      {lines(materials.slice(first))}</Fold>}</>;
}

/// The task's materials as they stand now.
export function Materials({ materials, open }: { materials?: readonly Current[]; open?: Open }) {
  if (!materials?.length) return null;
  return <Box layout="stack" region="materials">
    <Text tone="strong">{ui("materials")}</Text>
    <Files materials={materials} open={open} />
  </Box>;
}
