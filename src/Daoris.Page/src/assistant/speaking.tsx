import { useCallback, type ReactNode } from "react";
import { contextChinese, contextEnglish, ContextWordsProvider } from "@daoris/ui/context";
import { ConversationProvider, type Participant } from "@daoris/ui/conversation";
import { developerChinese, developerEnglish, DeveloperWordsProvider } from "@daoris/ui/developer";
import { chinese, ClipboardWriter, english, WordsProvider } from "@daoris/ui/foundation";
import { enLabels, NavigationProvider, zhLabels } from "@daoris/ui/navigation";
import { OperationsProvider } from "@daoris/ui/operations";
import { PromptProvider, promptWordsEn, promptWordsZh } from "@daoris/ui/prompt";
import { CompanionAvatar } from "../atoms/CompanionAvatar.tsx";
import { copy } from "../core/clipboard.ts";
import type { Store } from "../core/store.ts";
import { lang, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";

/// Gives the components the window's language, and the page's own words where they name something the page does. A companion has the same face in all of them, as
/// the settings have it now. `now` holds their clock for a sample.
export const Speaking = part(function Speaking({ store, now, children }: { store: Store; now?: number; children: ReactNode }) {
  const companions = store.read().settings?.companions;
  const faces = useCallback(({ face: id = "", name }: Participant, size: number) =>
    <CompanionAvatar person={companions?.find(one => one.id === id) ?? { id, name, instructions: "" }} size={size} />, [companions]);
  const chinesePage = lang === "zh-Hans", { queue, send } = chinesePage ? promptWordsZh : promptWordsEn;
  return <ClipboardWriter.Provider value={copy}><WordsProvider words={chinesePage ? chinese : english}>
    <NavigationProvider labels={chinesePage ? zhLabels : enLabels}>
      <DeveloperWordsProvider words={chinesePage ? developerChinese : developerEnglish}>
        <ConversationProvider locale={chinesePage ? "zh-CN" : "en"} now={now} faces={faces}>
          <ContextWordsProvider words={chinesePage ? contextChinese : contextEnglish}>
            <OperationsProvider locale={lang} now={now}><PromptProvider locale={lang} words={{
              queue: { ...queue, now: ui("queue.now"), steer: ui("press.advance"), edit: ui("press.revise"), remove: ui("press.unsay") },
              send: { ...send, how: { ...send.how, steer: [ui("press.advance"), ui("press.advance")] } },
            }}>{children}</PromptProvider></OperationsProvider>
          </ContextWordsProvider>
        </ConversationProvider>
      </DeveloperWordsProvider>
    </NavigationProvider>
  </WordsProvider></ClipboardWriter.Provider>;
});
