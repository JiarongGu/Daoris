import { useMemo, useState } from "react";
import { groupBy } from "../core/group.ts";
import type { Provider } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Emblem } from "../parts/bits.tsx";
import { Button, Card, Dialog, Empty, Highlight, SearchField } from "../parts/shared.ts";
import { SignIn, type SignInProps } from "./SignIn.tsx";
import "../styles/base.css";
import "../styles/signin.css";

export interface ProviderPickerProps {
  providers: readonly Provider[];
  /** 每家已经连了几个账号。 */
  connected?: Readonly<Record<string, number>>;
  onPick: (provider: string) => void;
  /** 多于几家才有搜索框，默认 6。 */
  searchFrom?: number;
}

const fold = (text: string) => text.normalize("NFKC").toLocaleLowerCase();

/** 挑一家来连接。按组排，写明每家能怎么登录。 */
export function ProviderPicker({ providers, connected = {}, onPick, searchFrom = 6 }: ProviderPickerProps) {
  const words = useAccessWords().signIn, [query, setQuery] = useState("");
  const groups = useMemo(() => {
    const parts = fold(query).split(/\s+/u).filter(Boolean);
    return groupBy(providers.filter((provider) => {
      const text = fold([provider.name, provider.detail, ...provider.aliases ?? [], ...provider.methods.map((method) => method.title)].filter(Boolean).join(" "));
      return parts.every((part) => text.includes(part));
    }), (provider) => provider.group ?? "");
  }, [providers, query]);
  return (
    <div className="du-identity du-identity-providers">
      {providers.length > searchFrom && <SearchField aria-label={words.searchProvider} placeholder={words.searchProvider} value={query} onValueChange={setQuery} />}
      {groups.length === 0 && <Empty size="line" title={words.noProvider} actions={<Button size="sm" variant="ghost" onClick={() => setQuery("")}>{words.clearSearch}</Button>} />}
      {groups.map(([group, list]) => (
        <section key={group} aria-label={group || undefined}>
          {group && <h4>{group}</h4>}
          <div className="du-identity-provider-grid">
            {list.map((provider) => (
              <Card key={provider.id} size="sm" icon={<Emblem name={provider.name} icon={provider.icon} hue={provider.hue} size="md" />} disabled={!!provider.unavailable} onPress={() => onPick(provider.id)}
                title={<Highlight query={query}>{provider.name}</Highlight>} description={provider.unavailable ?? provider.methods.map((method) => method.title).join(" · ")}
                footer={connected[provider.id] ? words.connectedCount(connected[provider.id]!) : undefined} />
            ))}
          </div>
        </section>
      ))}
    </div>
  );
}

export interface ConnectAccountProps extends Omit<SignInProps, "provider" | "account" | "hideHeader"> {
  providers: readonly Provider[];
  /** 选中的那家。null 是还在挑。 */
  provider: string | null;
  onProviderChange: (provider: string | null) => void;
  connected?: ProviderPickerProps["connected"];
}

/** 从挑厂家到登录成功。登录走到一半回去挑别家，会先请宿主取消这一次。 */
export function ConnectAccount({ providers, provider: id, onProviderChange, connected, attempt, onEvent, ...rest }: ConnectAccountProps) {
  const words = useAccessWords().signIn, provider = providers.find((one) => one.id === id), report = useReport(onEvent);
  if (!provider) return <ProviderPicker providers={providers} connected={connected} onPick={onProviderChange} />;
  const moving = attempt?.provider === provider.id && !["done", "failed", "cancelled", "expired"].includes(attempt.phase);
  return (
    <div className="du-identity-connect">
      {providers.length > 1 && attempt?.phase !== "done" && (
        <Button size="sm" variant="ghost" icon="arrowLeft" onClick={() => { if (moving) report.send({ type: "cancel", attempt: attempt.id }, "cancel"); onProviderChange(null); }}>{words.otherProvider}</Button>
      )}
      <SignIn key={provider.id} {...rest} provider={provider} attempt={attempt} onEvent={onEvent} />
    </div>
  );
}

export interface ConnectDialogProps extends ConnectAccountProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

export function ConnectDialog({ open, onOpenChange, ...rest }: ConnectDialogProps) {
  const words = useAccessWords().signIn;
  return <Dialog open={open} onOpenChange={onOpenChange} width="lg" title={words.addTitle} description={rest.provider ? undefined : words.addDetail}><ConnectAccount {...rest} /></Dialog>;
}
