import { useEffect, useRef, useState } from "react";
import { CodeDisplay } from "@daoris/ui/identity";
import { Field, TextField } from "@daoris/ui/forms";
import { Button, ButtonLink, Callout, CopyButton, Row, Spinner, Stack, Text } from "@daoris/ui/foundation";
import { Countdown } from "@daoris/ui/operations";
import type { AccountView, ProviderView, SignInPrompt } from "../../gen/views.ts";
import { pressLabel, say, ui } from "../../core/translate.ts";

type Press = (verb: string, more?: { method?: string; address?: string }) => void;

/// What the page left the person with, where it cannot come back by itself: a code it showed, or the address the browser could not open. It is worth one
/// sign-in, so it stays in this field alone.
function Handing({ prompt: { pastes, given, problem }, press }: { prompt: SignInPrompt; press: Press }) {
  const [text, edit] = useState("");
  const submit = () => { if (text.trim()) press("return", { address: text.trim() }); };
  return <Field label={ui(pastes ? "accounts.pasted" : "accounts.returned")} hint={ui(given ? "accounts.given" : pastes ? "accounts.pasteHelp" : "accounts.returnHelp")} error={problem && say({ key: problem })}>
    <TextField spellCheck={false} autoComplete="off" value={text} onValueChange={edit} onKeyDown={event => { if (event.key === "Enter" && !event.nativeEvent.isComposing) submit(); }}
      end={<Button size="xs" variant="ghost" disabled={!text.trim()} onClick={submit}>{pressLabel("return")}</Button>} />
  </Field>;
}

/// A sign-in from its start until the provider has taken it. Every state can be left, and the page can be asked for again or by the other way.
export function SignIn({ item: { step, prompt }, provider: { provider, byCode, accounts }, press }: { item: AccountView; provider: ProviderView; press: Press }) {
  const box = useRef<HTMLDivElement>(null), waiting = step === "waiting" && prompt;
  // The button that led here is gone and left the keyboard on the page or on this account's card, so the next thing to press takes it. One that is
  // busy elsewhere keeps it.
  useEffect(() => {
    const at = document.activeElement;
    if (step === "reading" || at && !at.contains(box.current)) return;
    const next = waiting ? box.current?.querySelector<HTMLElement>("[data-start]") : step === "starting" ? box.current : undefined;
    next?.focus();
  }, [step, !!waiting]);
  const coded = byCode && !!prompt?.code;
  return <Stack ref={box} tabIndex={-1} data-step={step} style={{ outline: "none" }}>
    <Callout live tone="accent" icon={waiting ? "key" : <Spinner size={16} />}
      title={<Row wrap justify="between">
        <Text>{ui(waiting ? "accounts.waiting" : step === "reading" ? "accounts.signedInReading" : "accounts.starting", { provider })}</Text>
        {waiting && prompt.until && <Text size="sm" tone="subtle" weight="normal"><Countdown to={prompt.until} prefix={time => ui("accounts.left", { time })} /></Text>}
      </Row>}
      actions={<>
        {waiting && byCode && <Button size="sm" variant="ghost" onClick={() => press("login", { method: coded ? undefined : "code" })}>{ui(coded ? "accounts.byPage" : "accounts.byCode")}</Button>}
        {waiting && <Button size="sm" variant="ghost" icon="refresh" onClick={() => press("login", { method: coded ? "code" : undefined })}>{ui("accounts.renew")}</Button>}
        <Button size="sm" variant="ghost" onClick={() => press("cancel")}>{pressLabel("cancel")}</Button>
      </>}>
      {!waiting ? step === "starting" && ui("accounts.startingHelp") : <Stack gap={3}>
        {prompt.code && <Row wrap><Text weight="medium">{ui("accounts.code")}</Text><CodeDisplay code={prompt.code} label={ui("accounts.code")} /><CopyButton value={prompt.code} /></Row>}
        {/^https?:\/\/\S+$/i.test(prompt.link) && <Row wrap>
          <ButtonLink size="sm" variant="solid" data-start="" external href={prompt.link}>{ui("accounts.openPage")}</ButtonLink>
          <CopyButton variant="outline" value={prompt.link}>{ui("accounts.copyLink")}</CopyButton>
        </Row>}
        <Stack gap={1}>
          <Text size="sm" tone="subtle">{ui(prompt.code ? "accounts.codeHelp" : "accounts.waitingHelp")}</Text>
          {accounts.length > 1 && <Text size="sm" tone="subtle">{ui("accounts.otherBrowser")}</Text>}
        </Stack>
        {(prompt.returns || prompt.pastes) && <Handing prompt={prompt} press={press} />}
      </Stack>}
    </Callout>
  </Stack>;
}
