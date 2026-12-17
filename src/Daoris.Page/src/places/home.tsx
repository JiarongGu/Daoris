import type { Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Icon } from "../atoms/icon.tsx";
import { cast, Facts } from "../molecules/facts.tsx";
import { Ask, Receipt } from "../molecules/permissions.tsx";
import { Unconfirmed } from "../molecules/press.tsx";
import { Board } from "../organisms/board.tsx";
import { Dependencies } from "../organisms/dependencies.tsx";
import { NewSession } from "../organisms/composer.tsx";

export function Home({ page, latest, store, visit }: { page?: Row; latest?: Row; store: Store; visit: (id: string) => void }) {
  const { status, rows } = store.read();
  const board = rows.get("board");
  const asks = status?.asks ?? [], receipt = store.receipts()[0];
  return (
    <Box scroll>
      <Box column="regular">
        <Heading level={1}>{ui("views.home")} · {ui("newSession")}</Heading>
        <Unconfirmed actions={store.actions} />
        {(asks.length > 0 || receipt) && <Box as="section" edge="section" layout="stack">
          <Heading>{ui("asks")} <Text tone="faint">{asks.length}</Text></Heading>
          {asks.map(card => <Ask key={card.version} card={card} actions={store.actions} />)}
          {receipt && <Receipt receipt={receipt} />}
        </Box>}
        {page && <NewSession store={store} page={page} />}
        {board && <Board board={board} rows={rows} />}
        <Dependencies rows={rows} actions={store.actions} turn={store.dependencyPage} />
        {page && <Box as="section" edge="section" layout="stack">
          <Heading>{ui("latest")}</Heading>
          {latest && <>
            <Button variant="ghost" onClick={() => visit(latest.id)}>
              <Text tone="title">{label(latest.title, latest.text)}</Text><Icon name="chevron" />
            </Button>
            <Facts items={[[ui("folder"), latest.folder], [ui("role"), latest.evidence.request?.role],
              [ui("resolved"), cast(latest.evidence.resolved, latest.evidence.missingProvider)]]} />
          </>}
          {page.detail && <Paragraph tone="soft">{say(page.detail)}</Paragraph>}
        </Box>}
      </Box>
    </Box>
  );
}
