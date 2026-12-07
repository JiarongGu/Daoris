import { Box } from "../atoms/box.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Heading, Paragraph } from "../atoms/text.tsx";
import { later, row } from "../gallery/rows.ts";
import { Card } from "./card.tsx";
import { EntryLine } from "./entry-line.tsx";

export const rows = [
  row("window/five-hour", { class: "glance", title: { authored: "5-hour" }, detail: { authored: "38% used" }, figures: { share: 38 }, waitsOn: { authored: "resets 14:00" } }),
  row("window/week", { class: "glance-late", title: { authored: "Weekly" }, detail: { authored: "100% used" }, figures: { share: 100 } }),
  row("plan", { class: "glance", title: { authored: "Max plan" } }),
];
const wait = row("entry", { state: "Waiting", deadline: later });
const account = row("account", { children: rows.map((r) => r.id) });

/// A wait with its sentence and deadline, and an account with its plan and its two window slots, one full.
export function Fixture() {
  return (
    <Box className="gallery-stack gallery-wide">
      <Card as="div" className="entry-card">
        <Disclosure summary={<EntryLine row={wait} name={<Heading level={3}>Ask the reviewer</Heading>} sub="daoris · main" sentence="Nobody is cast as reviewer" />}><Paragraph>…</Paragraph></Disclosure>
      </Card>
      <Card as="div" className="entry-card">
        <Disclosure summary={<EntryLine row={account} name={<Heading level={3}>Work account</Heading>} sub="Claude" slots />}><Paragraph>…</Paragraph></Disclosure>
      </Card>
    </Box>
  );
}
