import { en, FormsProvider, SearchField, zh } from "@daoris/ui/forms";
import { Button, Loading, Row } from "@daoris/ui/foundation";
import { SettingsShell } from "@daoris/ui/preferences";
import { wayBack } from "../core/navigation.ts";
import { settingsRows, type Section } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { lang, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Requests } from "../organisms/attention.tsx";
import { Accounts } from "../organisms/accounts.tsx";
import { Companions } from "../organisms/companions.tsx";
import { Extensions } from "../organisms/extensions.tsx";
import { Permissions } from "../organisms/permissions.tsx";
import { AllSettings, General, Notices, pagesOf, Roles } from "../organisms/settings.tsx";

const parts = { general: General, accounts: Accounts, companions: Companions, roles: Roles, permissions: Permissions, extensions: Extensions, all: AllSettings };

/// The sections stand beside the one being read, or above it in a narrow window, and over them the way back to the work. A search stays in its section and says
/// what it would find elsewhere.
export const Settings = part(function Settings({ store, visit, leave }: { store: Store; visit: (place: string, target?: string) => void; leave: () => void }) {
  const { actions, editor } = store, { settings: view, status, rows } = store.read();
  const { text: query, kind } = actions.draft("settingsSearch"), section = (kind || "general") as Section, Part = parts[section];
  const elsewhere = query.trim() && section !== "all" ? settingsRows(view, query).length : 0;
  const shown = view && <Part store={store} view={view} query={query} visit={visit} />;
  return <FormsProvider words={lang === "zh-Hans" ? zh : en} locale={lang === "zh-Hans" ? "zh-Hans-CN" : "en"}><Box scroll region="settings">
    <SettingsShell id="settings" title={ui("views.settings")} back={{ label: wayBack(rows, store.origin()), keys: "Escape", onBack: leave }} pages={pagesOf(store)} page={section} onPageChange={id => void editor.visit(id as Section)}
      width={view?.general.layout === "wide" ? "full" : "reading"} panel={{ "data-command": section }}
      before={!!status?.asks.length && <Requests store={store} />}
      actions={<SearchField aria-label={ui("settings.search")} placeholder={ui("settings.search")} value={query} onValueChange={text => actions.edit("settingsSearch", { text })} />}>
      <Notices store={store} />
      {!view ? !actions.operation("settings", "read")?.reply && <Loading label={ui("loading")} /> : <>
        {shown}
        {elsewhere > 0 && <Row><Button size="sm" variant="ghost" icon="search" onClick={() => void editor.visit("all", { text: query })}>{ui("settings.elsewhere", { number: String(elsewhere) })}</Button></Row>}
      </>}
    </SettingsShell>
  </Box></FormsProvider>;
});
