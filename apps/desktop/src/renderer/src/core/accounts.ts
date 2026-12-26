// Signing in. The host opens the maker's own page and answers once the person is done there, so that it is under way is known here.
import { useSyncExternalStore } from "react";
import { call, type Account } from "./store.ts";

interface Under { agent: string; accountId?: string; /** The person gave it up. */ left?: true }
let under: Under | undefined;
const readers = new Set<() => void>();
const set = (next: Under | undefined) => { under = next; for (const read of readers) read(); };
export const useSigningIn = () => useSyncExternalStore(read => { readers.add(read); return () => { readers.delete(read); }; }, () => under);

export async function leaveSignIn() {
  if (!under) return;
  under.left = true;
  await call("accounts.cancelSignIn", { agent: under.agent });
}

/** To an account that is there, or to another one. Rejects with why it came to nothing, but not where the person gave it up. */
export async function signIn(agent: string, accountId?: string) {
  await leaveSignIn();
  const own: Under = { agent, accountId };
  set(own);
  try {
    await (accountId ? call("accounts.signIn", { agent, accountId }) : call("accounts.add", { agent }));
  } catch (error) {
    if (!own.left) throw error;
  } finally {
    if (under === own) set(undefined);
  }
}

export const windowsOf = ({ limits }: Account, say: { session: string; weekly: string }) => (["session", "weekly"] as const).flatMap(id => {
  const window = limits?.[id];
  return window ? [{ id, label: say[id], used: window.usedPercent / 100, resetsAt: window.resetsAt ?? undefined, readAt: limits?.updatedAt, level: window.usedPercent >= 100 ? "spent" as const : window.usedPercent >= 85 ? "close" as const : "clear" as const }] : [];
});
