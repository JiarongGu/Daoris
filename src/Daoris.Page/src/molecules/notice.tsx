import type { ReactNode } from "react";
import type { Words } from "../gen/views.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon, Spinner } from "../atoms/icon.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import "./notice.css";

const marks = { note: "info", attention: "alert", fail: "alert", ok: "check" } as const;

/// Something the reader should know before going on, where it matters, with what can be done about it beside it. `attention` waits on the person,
/// `fail` says a thing did not happen, `ok` that it did, and a `note` only tells. A `strip` runs across the whole window.
/// It interrupts a reader who listens only when it is `urgent`, as a failure is.
export function Notice({ tone = "note", title, children, acts, strip, urgent = tone === "fail" }: {
  tone?: keyof typeof marks; title?: ReactNode; children?: ReactNode; acts?: ReactNode; strip?: boolean; urgent?: boolean;
}) {
  return <Box data-notice={tone} data-notice-strip={strip ? "" : undefined} role={urgent ? "alert" : "status"}>
    <Box data-notice-words="">
      <Box as="span" data-notice-mark=""><Icon name={marks[tone]} /></Box>
      <Box data-notice-body="">{title && <Text tone="strong">{title}</Text>}{children}</Box>
    </Box>
    {acts && <Box data-notice-acts="">{acts}</Box>}
  </Box>;
}

/// A reading on its way. The words say what is being read; without any it says so plainly.
export function Loading({ children = ui("loading") }: { children?: ReactNode }) {
  return <Box data-waiting="" role="status"><Spinner /><Text>{children}</Text></Box>;
}

/// A place with nothing in it yet, or nothing that matches. It says which, and offers the way on when there is one.
export function Empty({ children, detail, acts }: { children: ReactNode; detail?: ReactNode; acts?: ReactNode }) {
  return <Box data-nothing="">
    <Paragraph tone="soft">{children}</Paragraph>
    {detail && <Text tone="caption">{detail}</Text>}
    {acts && <Box layout="toolbar">{acts}</Box>}
  </Box>;
}

/// A reading that did not come. What was said stays exact, and trying again is one press.
export function Failed({ refusal: { words, text }, retry }: { refusal: { words: Words; text?: string }; retry?: () => void }) {
  return <Notice tone="fail" acts={retry && <Button onClick={retry}>{ui("retry")}</Button>}><Text>{say(words)} {text}</Text></Notice>;
}
