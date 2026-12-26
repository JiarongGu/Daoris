import { Person } from "../../foundation/person.tsx";
import type { Actor } from "../types.ts";
import { Avatar, type AvatarSize } from "./foundation.ts";
import "./parts.css";
import "../browser/browser.css";

/* ---------- 时间与人 ---------- */

/** 小头像加名字。nameless 时名字只给读屏。 */
export const Byline = ({ actor, nameless, size = "xs" }: { actor: Actor; nameless?: boolean | undefined; size?: AvatarSize | undefined }) =>
  <Person name={actor.name} nameless={nameless} avatar={actor.avatar ?? <Avatar decorative kind={actor.kind === "agent" ? "agent" : "person"} name={actor.name} size={size} />} />;

/* ---------- 空、提醒、进度 ---------- */


