import type { Row } from "../gen/views.ts";
import { standing } from "../core/navigation.ts";
import { label, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { ItemWords } from "./item.tsx";

/// One task or conversation as every list draws it: its mark, its title and when it last moved, below them where it stands, and where the list has
/// room its first words. Words the person began to write there and has not sent take their place, so an unfinished message is found again. `title`
/// names it more fully and `where` says its project, for a list that mixes several. `tight` puts the first words beside where it stands. It draws inside a button, so it holds no control of its own.
export function Entry({ row, preview, unsent, title, where, tight }: { row: Row; preview?: string; unsent?: string; title?: string; where?: string; tight?: boolean }) {
  const state = <EntryState row={row} where={where} />;
  const words = unsent ? <Text tone="preview"><Text tone="live">{ui("editor.draft")}</Text> {unsent}</Text> : preview && <Text tone="preview">{preview}</Text>;
  return <ItemWords mark={<Signal kind={row.signal ?? "rest"} />} title={title ?? label(row.title, row.text) ?? ""} trail={<Time brief iso={row.quiet ?? row.at} />}
    lines={tight ? [<>{state}{words && <Box as="span" data-item-words="">{words}</Box>}</>] : [state, words]} />;
}

export function EntryState({ row, where }: { row: Row; where?: string | undefined }) {
  const { navigation: nav } = row;
  return <>
    <Text tone={row.signal === "you" ? "attention" : "state"}>{standing(row)}</Text>
    {row.from && <Text tone="caption"><Icon name="branch" /> {ui("branch.opened")}</Text>}
    {nav?.unread && <Text tone="live">● {ui("unread")}</Text>}
    {nav?.muted && <Text tone="caption">{ui("muted")}</Text>}
    {where && <Text tone="meta">{where}</Text>}
  </>;
}

/// One agent at work, or one part, where the task around it is already named: its mark, its name and the role it was given.
export function Agent({ row }: { row: Row }) {
  return <Box as="span" data-agent="">
    <Signal kind={row.signal ?? "rest"} />
    <Text tone="preview">{row.who ?? label(row.title, row.text)}</Text>
    {row.groups?.role && <Text tone="caption">{row.groups.role}</Text>}
  </Box>;
}
