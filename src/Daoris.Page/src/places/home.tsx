import type { Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Ask, Receipt } from "../molecules/permissions.tsx";
import { Unconfirmed } from "../molecules/press.tsx";
import { Board } from "../organisms/board.tsx";
import { Dependencies } from "../organisms/dependencies.tsx";
import { NewSession } from "../organisms/composer.tsx";

export function Home({ page, store }: { page?: Row; store: Store }) {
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
        {page?.detail && <Paragraph tone="soft">{say(page.detail)}</Paragraph>}
      </Box>
    </Box>
  );
}
