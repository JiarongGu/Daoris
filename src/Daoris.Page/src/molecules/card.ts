import type { PermissionData } from "@daoris/ui/conversation";
import type { Permission, Row } from "../gen/views.ts";
import { kept } from "../core/kept.ts";
import { askRow } from "../core/press.ts";
import { label, lang, rule, say, scoped, ui } from "../core/translate.ts";
import { agent, companionIn } from "./people.ts";

/// A live card as the answer it asks for. Its choices are the host's, in the host's order. `about` says what it is for where the input alone would name it by a number.
export function permissionOf(card: Permission, session?: Row, about?: string): PermissionData {
  return kept(card, "card", [lang, session?.who, session?.named, about], () => {
    const id = askRow(card);
    return {
      id, from: companionIn(session) ?? agent(session?.who ?? card.role), title: say(card.action), state: "waiting", deadline: card.deadline, reason: label(card.prompt),
      // Without an input, what it would use is all there is to decide on.
      call: { kind: "tool", name: card.subject, target: about || card.input || card.doors.join(" · ") || undefined, input: card.input },
      choices: card.choices.map((choice, i) => ({ id: String(i), label: scoped(choice), effect: choice.key === "refuse" ? "refuse" : "allow" })),
      risk: card.earlier ? "high" : undefined,
      warning: card.earlier && [ui("views.earlierGrant"), ...Object.entries(card.earlier).map(([name, declaration]) => rule(name, declaration))].join(" "),
    };
  });
}
