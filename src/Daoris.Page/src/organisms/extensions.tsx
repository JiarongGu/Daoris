import { useMemo, useState } from "react";
import { Facts, type Fact } from "@daoris/ui/data";
import { Segmented } from "@daoris/ui/forms";
import { Button, Callout, Disclosure, InlineMessage, Loading, Row, Stack, Text } from "@daoris/ui/foundation";
import {
  CapabilityRules, ExtensionCatalog, ExtensionReview, layerKey, pluginItem, serviceChinese, ServiceDesk, serviceEnglish, serviceFindings, ServiceWordsProvider,
  useServiceLog, type CapabilityRule, type ExtensionAction, type ExtensionItem, type ServiceFinding, type ServiceTarget, type ServiceWords,
} from "@daoris/ui/preferences";
import type { ExtensionView, PluginConnector, PluginOffer, PluginPackage, PluginView, SettingsView } from "../gen/views.ts";
import { displays } from "../core/desk.ts";
import { phrase } from "../core/display.ts";
import { extensionsOf, inForce, isListed, layers, panelsOf, spotOf, takesPart, undriven, waitsForStart, type Extension } from "../core/extensions.ts";
import { titled } from "../core/navigation.ts";
import { canRetry, type Actions, type Draft, type Operation } from "../core/press.ts";
import { cellLabel, choiceJson, lockOf, settingsRows, type SettingItem } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { lang, pressLabel, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { PanelList } from "./panels.tsx";
import { ScopeBar } from "./settings.tsx";

type Visit = (place: string, target?: string) => void;
type Editing = { store: Store; view: SettingsView };
type Part = Editing & { query: string; visit: Visit };
type Settings = Map<string, SettingItem>;

const counted = (key: string, number: number) => say({ key: number === 1 ? key + ".one" : key, args: { number: String(number) } });
const joined = (...parts: (string | false | undefined)[]) => parts.filter(Boolean).join(" · ");
const present = <T,>(list: (T | false | undefined)[]) => list.filter((item): item is T => !!item);

/// What became of one press, beside the thing it changed.
function Told({ actions, operation }: { actions: Actions; operation?: Operation }) {
  if (!operation) return null;
  const { request: { verb, row, operationId }, reply } = operation;
  if (!reply) return <Loading layout="inline" label={joined(pressLabel(verb), ui("views.pending"))} />;
  if (reply.refusal) return <Callout live tone="warning" title={say(reply.refusal.words)} actions={canRetry(operation) && <>
    <Button size="sm" onClick={() => void actions.retry(operationId)}>{ui("retry")}</Button>
    <Button size="sm" variant="ghost" onClick={() => actions.discard(operationId)}>{ui("discard")}</Button>
  </>}>{reply.refusal.text}</Callout>;
  return reply.outcome && <InlineMessage tone={row === "settings" && reply.outcome.key !== "settings.saved" ? "warning" : "success"}>{say(reply.outcome)}</InlineMessage>;
}

/// What became of the last save of one setting.
function Kept({ store: { actions, editor }, view, setting }: Editing & { setting: string }) {
  if (editor.pending(setting)) return <Loading layout="inline" label={ui("settings.saving")} />;
  const operation = actions.operation("settings", "write"), sent = operation?.request.payload as Draft | undefined;
  return operation?.reply && sent?.key === setting && sent.scope === view.selected.id && <Told actions={actions} operation={operation} />;
}

/// What a plugin starts, and how each of its programs stands.
function Programs({ items, installed }: { items: PluginConnector[]; installed?: boolean }) {
  return <Stack gap={1}>{items.map(({ name, runs, running, problem }) => <Stack key={name} gap={0}>
    <Text>{joined(name, runs)}</Text>
    {installed && !problem && <Text size="sm" tone="subtle">{running ? counted("plugins.running", running) : ui("plugins.idle")}</Text>}
    {problem && <Text size="sm" tone="warning">{problem}</Text>}
  </Stack>)}</Stack>;
}

const kindsOf = (tools: boolean, skills: boolean, programs: boolean) =>
  present([tools && ui("plugins.toolsTitle"), skills && ui("plugins.skillsTitle"), programs && ui("plugins.programs")]);

// Adding.

/// A plugin the chosen folder holds: what it brings and what installing it will start.
function candidate(store: Store, item: PluginPackage, folder: string): ExtensionItem {
  const { extensions } = store, { id, title, version, author, description, skills, connectors, unused, problem, installed } = item;
  const elsewhere = !!installed && installed !== folder, here = installed === folder;
  return {
    id, title, version, author, description, installed: here, error: problem, kinds: kindsOf(false, skills.length > 0, connectors.length > 0),
    status: here ? { label: ui("extensions.on"), tone: "success" } : undefined,
    progress: extensions.installing() === id ? { label: ui("plugins.installing") } : undefined,
    notice: elsewhere && <Callout tone="warning">{ui("plugins.installedFrom", { folder: installed })}</Callout>,
    contributions: present([skills.length > 0 && { id: "skills", title: ui("plugins.skillsTitle"), hint: skills.join(" · ") },
      unused.length > 0 && { id: "unused", title: ui("plugins.unused"), hint: unused.join(" · ") }]),
    actions: [{ id: "install", label: ui(here ? "plugins.refresh" : "plugins.install"), primary: !here,
      disabled: extensions.busy("plugins") || extensions.busy("extensions") || !!problem || elsewhere }],
  };
}

/// One way in for everything that can be added. The folder says what it is. Only native code asks the person once more, since it runs as Daoris does.
function Adding({ store }: { store: Store }) {
  const { actions, extensions } = store, { kind, folder = "", packages = [], text } = extensions.adding();
  const busy = extensions.busy("plugins") || extensions.busy("extensions"), found = kind === "found" ? packages : [];
  const title = kind === "found" ? ui("extensions.found", { folder }) : kind === "native" ? ui("extensions.native")
    : kind === "reading" ? ui("extensions.reading", { folder }) : kind === "choosing" ? ui("extensions.choosing") : ui("views.badFolder");
  return <>
    {kind && <Box data-command="adding" tabIndex={-1}>
      <ExtensionReview source={kind === "unchosen" ? text : kind === "native" ? ui("extensions.nativeHelp", { folder }) : kind === "found" && ui("extensions.foundHelp")}
        programs={found.flatMap(({ id, title, connectors }) => connectors.map(({ name, runs, problem }) => ({ id: id + "/" + name, name: runs,
          detail: joined(packages.length > 1 && title, problem) })))}
        candidates={found.map(item => candidate(store, item, folder))} onAction={id => {
          const item = found.find(p => p.id === id);
          if (item) void extensions.install(item);
        }}
        actions={kind === "native" ? <>
          <Button size="sm" variant="solid" disabled={busy} onClick={() => void extensions.installNative()}>{ui("extensions.nativeInstall")}</Button>
          <Button size="sm" disabled={busy} onClick={() => void extensions.find()}>{ui("extensions.another")}</Button>
        </> : kind === "unchosen" && <Button size="sm" onClick={() => void extensions.find()}>{ui("extensions.another")}</Button>}
        onClose={extensions.dismiss}
        labels={{ title, programs: ui("plugins.starts"), close: ui(found.some(p => p.installed === folder) ? "extensions.finish" : "press.cancel"),
          expand: ui("extensions.expand"), collapse: ui("extensions.collapse") }} />
    </Box>}
    {kind === "native" && <Told actions={actions} operation={actions.operation("extensions", "install")} />}
    {!kind && <>
      <Told actions={actions} operation={actions.operation("plugins", "install")} />
      <Told actions={actions} operation={actions.operation("extensions", "install")} />
    </>}
    {found.length > 0 && !extensions.installing() && <Told actions={actions} operation={actions.operation("plugins", "install")} />}
  </>;
}

// What was added.

/// Tools and skills by the names their author gave them. Each says who may use it before a role says otherwise.
function Offers({ store, view, title, offers, rows }: Editing & { title: string; offers: PluginOffer[]; rows: Settings }) {
  const { editor } = store, lock = lockOf({ store, view });
  const about = ({ summary, hint, asks }: PluginOffer) => joined(summary, hint, asks && ui("plugins.asks"));
  const rules: CapabilityRule<string>[] = [], plain: PluginOffer[] = [];
  for (const offer of offers) {
    const item = rows.get("defaults.doors." + offer.door), choices = item?.choices;
    if (!item || !choices) { plain.push(offer); continue; }
    const { row, contributions, current } = item, sent = editor.pending(row.key);
    const above = row.declarations.flatMap(({ source, effect }, i) => source.value != null && source.file !== view.selected.file && (effect === "sets" || effect === "overridden")
      ? [{ id: String(i), name: contributions[i]!.from, hint: contributions[i]!.origin, value: source.value }] : []);
    const now = { id: "now", name: current.from, hint: current.origin, value: row.effective.value ?? "" };
    // Without a value of its own the scope follows the last one above it, and that is the one in force.
    const last = above.at(-1), [first = now, ...rest] = row.modified || last?.value === now.value ? above : [...above, now];
    rules.push({
      id: row.key, title: offer.title, inherited: [first, ...rest], options: choices.map(value => ({ value, label: cellLabel(value) })),
      override: sent ? sent.reset ? undefined : String(JSON.parse(sent.text)) : row.modified ? now.value : undefined,
      description: <>{about(offer)} <Kept store={store} view={view} setting={row.key} /></>, locked: lock ?? (row.path ? undefined : ui("settings.readOnly")),
    });
  }
  return offers.length > 0 && <Stack as="section" aria-label={title} gap={2}>
    <Text weight="strong">{title}</Text>
    {rules.length > 0 && <CapabilityRules rules={rules} onChange={(id, value) => {
      const row = rows.get(id)?.row;
      if (row?.path && !lock) void editor.choose(row, value === undefined ? undefined : choiceJson(value));
    }} labels={{ inherit: ui("extensions.inherits"), source: ui("extensions.sources"), restore: ui("settings.reset"), here: ui("settings.here") }} />}
    {plain.map(offer => <Stack key={offer.door} gap={0}><Text>{offer.title}</Text><Text size="sm" tone="subtle">{about(offer)}</Text></Stack>)}
  </Stack>;
}

const concerns = { ready: undefined, changed: "plugins.changed", failed: "plugins.failed", unreadable: "plugins.unreadable" } as const;

/// One installed plugin. Its switch belongs to the scope above it, and everything else to this computer.
function packaged({ store, view }: Editing, item: PluginView, rows: Settings): ExtensionItem {
  const { editor, extensions, actions } = store, { id, title, version, author, description, files, offers, connectors, folder, format, problem } = item;
  const setting = rows.get("plugins." + id)?.row, sent = setting && editor.pending(setting.key), lock = lockOf({ store, view });
  const on = (sent && !sent.reset ? sent.text : setting?.effective.value ?? String(item.enabled)) === "true";
  const concern = concerns[files], busy = extensions.busy("plugins"), told = extensions.about("plugins", id);
  return {
    id: "plugin/" + id, title, version, author, description, installed: true, enabled: on,
    kinds: kindsOf(offers.some(o => o.connector), offers.some(o => !o.connector && !o.hidden), connectors.length > 0),
    terms: [ui("plugins.title"), id, folder ?? "", format ?? "", ...offers.flatMap(o => [o.title, o.summary, o.door]), ...connectors.flatMap(c => [c.name, c.runs])],
    status: connectors.some(c => c.running) ? { label: ui("plugins.inUse"), tone: "success" } : { label: ui(on ? "extensions.on" : "extensions.off") },
    toggle: { label: ui("plugins.use", { name: title }), on, disabled: !setting?.path || !!lock, hint: lock,
      onChange: on => { if (setting) void editor.choose(setting, String(on)); } },
    notice: <>
      {concern && <InlineMessage tone="warning">{ui(concern)} {problem}</InlineMessage>}
      {told.map(op => <Told key={op.request.operationId} actions={actions} operation={op} />)}
      {setting && <Kept store={store} view={view} setting={setting.key} />}
    </>,
    actions: present<ExtensionAction>([
      offers.length > 0 && { id: "permissions", label: ui("plugins.permissions") },
      setting?.modified && !!setting.path && { id: "reset", label: ui("settings.reset"), disabled: !!lock, hint: lock },
      files !== "unreadable" && { id: "refresh", label: ui("plugins.refresh"), primary: !!concern, disabled: busy },
      { id: "remove", label: ui("plugins.remove"), disabled: busy, confirm: { words: ui("plugins.removing", { name: title }), label: ui("roles.remove") } },
    ]),
  };
}

/// What an installed plugin is made of, and who may use each part of it.
function Inside({ store, view, item: { version, author, connectors, unused, folder, format, offers }, rows }: Editing & { item: PluginView; rows: Settings }) {
  return <Stack gap={4}>
    <Facts facts={present<Fact>([
      !!(version || author) && { key: "version", label: ui("plugins.version"), value: joined(version, author) },
      connectors.length > 0 && { key: "programs", label: ui("plugins.programs"), value: <Programs items={connectors} installed /> },
      unused.length > 0 && { key: "unused", label: ui("plugins.unused"), value: unused.join(" · ") },
      !!folder && { key: "folder", label: ui("plugins.folder"), value: joined(folder, format), copy: folder },
    ])} />
    {offers.length > 0 && <Text size="sm" tone="subtle">{ui("plugins.byDefault")}</Text>}
    <Offers store={store} view={view} title={ui("plugins.toolsTitle")} offers={offers.filter(o => o.connector)} rows={rows} />
    <Offers store={store} view={view} title={ui("plugins.skillsTitle")} offers={offers.filter(o => !o.connector && !o.hidden)} rows={rows} />
  </Stack>;
}

/// What can be done with a system extension, wherever it is shown. The next start is what a press changes.
function nativeActs(store: Store, item: Extension): ExtensionAction[] {
  const { name } = item, busy = store.extensions.busy("extensions");
  return isListed(item) ? [{ id: "remove", label: ui("extensions.remove"), disabled: busy,
    confirm: { words: ui("extensions.removing", { name }), label: ui("roles.remove") } }] : [];
}

/// The last change to one system extension.
const NativeTold = ({ store: { actions, extensions }, name }: { store: Store; name: string }) =>
  extensions.about("extensions", name).map(op => <Told key={op.request.operationId} actions={actions} operation={op} />);

/// A system extension among everything else that was added. What it does now has a page of its own.
function native(store: Store, item: Extension, words: ServiceWords): ExtensionItem {
  const { name } = item, { extensions } = store;
  return {
    ...pluginItem(item, words), id: "native/" + name, terms: [ui("extensions.title"), ...(item.now ?? item.next)!.layers.flatMap(l => l.says ?? [])],
    toggle: isListed(item) ? { label: ui("extensions.use", { name }), on: takesPart(item), disabled: extensions.busy("extensions"),
      onChange: on => void extensions.turn(name, on) } : undefined,
    notice: <NativeTold store={store} name={name} />,
    actions: [{ id: "watch", label: ui("extensions.watch") }, ...nativeActs(store, item)],
  };
}

// What they do now.

/// The desk over what the kernel says of every service now. The reading comes with the row while Settings is open. A panel is shown where it can be read
/// from here, and otherwise the way leads to the page that has it.
function Running({ store, entries, all, log, query, visit }: {
  store: Store; entries: ExtensionView[]; all: Extension[]; log: ReturnType<typeof useServiceLog>; query: string; visit: Visit;
}) {
  const { actions, extensions, editor } = store, here = displays(store.read()), { key } = actions.draft("settingsSearch");
  const [aimed, aim] = useState<{ from: string; target: ServiceTarget }>(), { plugin, display } = spotOf(key, all);
  const linked = plugin ? { plugin, layer: display && layerKey({ contract: "displays", name: display }) } : undefined;
  const named = (name: string) => all.find(item => item.name === name)!;
  const panels = (item: Extension) => inForce(item).flatMap(layer => layer.contract === "displays" ? panelsOf(here, layer.name).map(row => ({ layer, row })) : []);
  const stopped = all.flatMap(item => panels(item).flatMap(({ layer, row }): ServiceFinding[] => row.panel!.trouble ? [{
    id: row.id, what: "told", target: { plugin: item.name, layer: layerKey(layer) }, note: row.panel!.trouble,
    title: ui("extensions.stoppedPanel", { name: phrase(row.panel!.title) ?? layer.name ?? item.name }) }] : []));
  const open = (display?: string) => {
    visit("home");
    store.choosePane({ tab: "displays", path: display });
  };
  return <Box data-command={key || "running"} tabIndex={-1}>
    <ServiceDesk plugins={entries} log={log} findings={stopped} query={query} target={aimed && aimed.from === key ? aimed.target : linked}
      onTargetChange={target => {
        const from = "extension/" + target.plugin;
        aim({ from, target });
        if (from !== key) actions.edit("settingsSearch", { key: from });
      }}
      actions={({ name }) => {
        const item = named(name), on = takesPart(item);
        return [...isListed(item) ? [{ id: on ? "disable" : "enable", label: pressLabel(on ? "disable" : "enable"), disabled: extensions.busy("extensions"),
          hint: ui("extensions.restart") }] : [], ...nativeActs(store, item)];
      }}
      onAction={(name, action) => void (action === "remove" ? extensions.removeNative(name) : extensions.turn(name, action === "enable"))}
      layerActions={({ name }, { contract, name: part }) => inForce(named(name)).length > 0 && (contract === "drivers"
        ? <Button size="sm" variant="ghost" onClick={() => void editor.visit("accounts")}>{ui("settings.openAccounts")}</Button>
        : contract === "displays" && <Button size="sm" variant="ghost" onClick={() => open(part)}>{ui("extensions.openDisplay")}</Button>)}
      details={({ name }) => {
        const item = named(name), rows = panels(item).map(({ row }) => row);
        return <>
          <NativeTold store={store} name={name} />
          {rows.length > 0 ? <PanelList rows={rows} visit={visit} />
            : inForce(item).some(layer => layer.contract === "displays") && <Text size="sm" tone="subtle">{ui("extensions.elsewhere")}</Text>}
        </>;
      }} />
  </Box>;
}

/// The work that stopped because what drove it is gone. It is on the record of each conversation, and no reading of a service tells it.
function Undriven({ store, visit }: { store: Store; visit: Visit }) {
  const { rows } = store.read();
  return undriven(store.list("session")).map(([provider, waiting]) => <Callout key={provider} tone="warning"
    title={ui("extensions.undriven", { provider, number: String(waiting.length) })}
    actions={<Row wrap>{waiting.map(row => <Button key={row.id} size="sm" onClick={() => visit(row.id)}>{titled(row, rows)}</Button>)}</Row>}>
    {ui("extensions.undrivenHelp")}
  </Callout>);
}

/// Who supplies each layer of this start. Everything above uses what a layer can do and never asks whose it is.
function Layers({ store, items }: { store: Store; items: Extension[] }) {
  const parts = items.flatMap(item => inForce(item).map(layer => ({ ...layer, by: item.name })));
  const makers = store.read().rows.get("accounts")?.providers?.map(p => p.provider) ?? [];
  // A layer this page has no words for is named as its contract is.
  const contracts = [...new Set([...layers, ...parts.map(p => p.contract)])];
  const supplied = (contract: string) => {
    const brought = parts.filter(p => p.contract === contract), own = contract === "drivers" ? makers.filter(m => !brought.some(b => b.name === m)) : [];
    const built = !layers.includes(contract) || contract === "platform" && brought.length > 0 ? undefined : own.length > 0 ? own.join(" · ") : ui("extensions.builtIn");
    return joined(built, ...brought.map(({ name, by }) => name && name !== by ? `${name} (${by})` : by));
  };
  return <Disclosure title={ui("extensions.layers")} description={ui("extensions.layersHelp")} lazy>
    <Facts facts={contracts.map(contract => ({ key: contract, label: layers.includes(contract) ? say({ key: "extensions." + contract }) : contract, value: <Stack gap={0}>
      <Text>{supplied(contract)}</Text>
      {layers.includes(contract) && <Text size="sm" tone="subtle">{say({ key: `extensions.${contract}.help` })}</Text>}
    </Stack> }))} />
  </Disclosure>;
}

const nothing: never[] = [];

/// Both views stand on one reading. The changes seen since it was opened stay while the person goes from one to the other.
function Everything({ store, view, query, visit, words }: Part & { words: ServiceWords }) {
  const { actions, extensions, editor } = store, { rows: screen } = store.read(), { key } = actions.draft("settingsSearch");
  const plugins = screen.get("plugins")?.plugins ?? nothing, entries = screen.get("extensions")?.extensions ?? nothing;
  const all = extensionsOf(entries), log = useServiceLog(entries), spot = spotOf(key, all), concerns = serviceFindings(entries).length;
  const rows = new Map(settingsRows(view).map(i => [i.row.key, i]));
  const act = (id: string, action: string) => {
    const cut = id.indexOf("/"), name = id.slice(cut + 1), setting = rows.get("plugins." + name)?.row;
    if (action === "watch") actions.edit("settingsSearch", { key: "extension/" + name });
    else if (id.startsWith("native/")) void extensions.removeNative(name);
    else if (action === "permissions") void editor.visit("permissions", { text: "plugin." + name });
    else if (action === "reset") { if (setting) void editor.choose(setting); }
    else void (action === "refresh" ? extensions.refresh(name) : extensions.remove(name));
  };
  return <>
    {all.some(waitsForStart) && <Callout tone="info" live>{ui("extensions.restart")}</Callout>}
    <Told actions={actions} operation={extensions.removed("plugins", plugins.map(p => p.id))} />
    <Told actions={actions} operation={extensions.removed("extensions", all.map(item => item.name))} />
    <Undriven store={store} visit={visit} />
    {entries.length > 0 && <Segmented aria-label={ui("extensions.view")} value={spot.running ? "running" : "added"}
      onValueChange={view => actions.edit("settingsSearch", { key: view === "running" ? view : "" })}
      options={[{ value: "added", label: ui("extensions.view.added") }, { value: "running", label: joined(ui("extensions.view.running"), concerns > 0 && String(concerns)) }]} />}
    {spot.running && entries.length > 0 ? <Running store={store} entries={entries} all={all} log={log} query={query} visit={visit} />
      : plugins.length + all.length > 0 ? <>
        <ExtensionCatalog query={query} onAction={act}
          filters={plugins.length ? type => <Stack gap={2}>
            <ScopeBar store={store} view={view}>{type}</ScopeBar>
            <Text size="sm" tone="subtle">{ui("extensions.where")}</Text>
          </Stack> : undefined}
          items={[...plugins.map(item => packaged({ store, view }, item, rows)), ...all.map(item => native(store, item, words))]}
          details={({ id }) => {
            const item = plugins.find(p => "plugin/" + p.id === id);
            return item && <Inside store={store} view={view} item={item} rows={rows} />;
          }}
          open={spot.card ?? null} onOpenChange={card => actions.edit("settingsSearch", { key: card ?? "" })}
          attributes={({ id }) => ({ "data-command": id, tabIndex: -1 })}
          labels={{ kind: ui("extensions.kind"), all: ui("extensions.kind.all"), empty: ui("noResults"), reset: ui("extensions.clear"),
            expand: ui("extensions.expand"), collapse: ui("extensions.collapse") }} />
      </> : <Text tone="subtle">{ui("plugins.none")}</Text>}
    {!query && <Layers store={store} items={all} />}
  </>;
}

/// Everything added to this Daoris: what gives agents tools and skills, and what changes Daoris itself.
export function Extensions({ store, view, query, visit }: Part) {
  const { extensions } = store, { rows } = store.read(), language = lang;
  const words = useMemo((): ServiceWords => ({ ...language === "zh-Hans" ? serviceChinese : serviceEnglish,
    contracts: Object.fromEntries(layers.map(contract => [contract, say({ key: "extensions." + contract })])) }), [language]);
  const native = rows.has("extensions");
  return <ServiceWordsProvider words={words}>
    <Row justify="between" align="start" gap={4} wrap>
      <Text tone="subtle">{ui("extensions.intro")}</Text>
      <Button variant="solid" icon="plus" data-command="addExtension" disabled={extensions.adding().kind === "choosing"} onClick={() => void extensions.find()}>{ui("extensions.add")}</Button>
    </Row>
    <Adding store={store} />
    {/* What it compares later readings with is the first one, so it begins when that is here. */}
    {native || rows.has("plugins") ? <Everything key={String(native)} store={store} view={view} query={query} visit={visit} words={words} />
      : <Loading label={ui("loading")} />}
  </ServiceWordsProvider>;
}
