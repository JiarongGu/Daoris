// The words of the list and of the details, in the language of the conversation.
import { useMemo } from "react";
import { listEn, listZh, type ConversationListWords } from "../core/list-words";
import { useConversationSettings } from "../ConversationProvider";

export function useListWords(changes?: Partial<ConversationListWords>): ConversationListWords {
  const { locale } = useConversationSettings(), base = locale.toLowerCase().startsWith("zh") ? listZh : listEn;
  return useMemo(() => changes ? { ...base, ...changes } : base, [base, changes]);
}
