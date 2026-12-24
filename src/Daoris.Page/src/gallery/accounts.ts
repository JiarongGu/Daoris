// The accounts of the played home, and a sign-in that can be followed from the press to the account that is ready. Those in its settings file are shown, so one
// that is added, renamed or removed there changes here. A provider's page is played by the code handed back to it.
import type { AccountView, PressReply, ProviderView, SignInPrompt } from "../gen/views.ts";
import { moment } from "../core/clock.ts";
import { keepingOf, type Definition } from "../core/accounts.ts";

const link = "https://example.org/login", minutes = 60_000;
export const prompted = (fields: Partial<SignInPrompt> = {}): SignInPrompt => ({ link, returns: false, pastes: false, given: false, until: moment(-9 * minutes - 41_000), ...fields });

const account: AccountView = { name: "", enabled: true, phase: "signedOut", ready: false, busy: false, canConnect: true, local: false, usage: [] };
const signing: Partial<AccountView> = { phase: "signingIn", busy: true, operation: "sign-in" };
/// Each way a sign-in can stand, side by side (`settings-sign-in`).
const shown = (): Record<string, Partial<AccountView>[]> => ({
  Meadow: [
    { name: "home", local: true, home: "/desk/.meadow", phase: "signedIn", ready: true, identity: "you@example.org" },
    { name: "studio", ...signing, step: "waiting", prompt: prompted({ pastes: true }) },
    { name: "again", phase: "signedIn", ready: true, identity: "you@example.org" },
    { name: "late", problem: { key: "accounts.signInTimeout" } },
  ],
  Grove: [
    { name: "code", ...signing, step: "waiting", prompt: prompted({ code: "ABCD-1234" }) },
    { name: "reading", ...signing, step: "reading" },
    { name: "opening", ...signing, step: "starting" },
    { name: "swapped", phase: "signedIn", ready: true, identity: "night@example.org", was: "day@example.org" },
    { name: "left", was: "you@example.org" },
    { name: "missing", local: true, problem: { key: "accounts.noProgram" } },
  ],
});

/// What the sample's settings file holds for them.
export const signInDefinitions = (): Record<string, Definition[]> => Object.fromEntries(Object.entries(shown()).map(([provider, list]) =>
  [provider, list.map(({ name, local }) => ({ name: name!, env: local ? {} : { [provider.toUpperCase() + "_HOME"]: `/desk/accounts/${provider}/${name}` } }))]));

export function openAccounts(state: string, drivers: ProviderView[], defined: () => Record<string, Definition[]>) {
  const held = new Map<string, Partial<AccountView>>(), id = (provider: string, name: string) => provider + "/" + name;
  const made = (group: ProviderView, item: Definition): AccountView => {
    const { name, env, enabled = true, site } = item, home = env[group.homeVariable ?? ""] ?? group.siteHome;
    const known = (state === "settings-sign-in" ? shown()[group.provider]?.find(one => one.name === name) : undefined) ?? group.accounts.find(one => one.name === name);
    return { ...account, home, local: keepingOf(group, item) === "local", ...known, name, enabled, site, ...held.get(id(group.provider, name)) };
  };
  const all = () => drivers.map(group => ({ ...group, accounts: (defined()[group.provider] ?? []).map(item => made(group, item)) }));
  function press(verb: string, { provider = "", account: name = "", method, address = "" }: Record<string, string> = {}): PressReply {
    const group = all().find(one => one.provider === provider), now = group?.accounts.find(one => one.name === name), put = (fields: Partial<AccountView>) =>
      held.set(id(provider, name), { ...held.get(id(provider, name)), ...fields });
    const still = { busy: false, step: undefined, prompt: undefined, operation: undefined, problem: undefined };
    if (!group || !now) return { retryable: false };
    if (verb === "login") put({ ...signing, problem: undefined, step: "waiting", prompt: prompted(method === "code" ? { code: "WXYZ-5678" } : { pastes: true }) });
    if (verb === "cancel") put({ ...still, phase: "signedOut", ready: false });
    if (verb === "return") put(address.includes(" ") ? { prompt: { ...now.prompt!, problem: "accounts.pasteWrong" } }
      : { ...still, phase: "signedIn", ready: true, identity: address + "@example.org", readAt: moment(), models: ["Spring"] });
    return { retryable: false };
  }
  return { all, press };
}
