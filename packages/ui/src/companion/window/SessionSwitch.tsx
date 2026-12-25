import { Button, Icon, Menu, StateMark, type MenuEntry } from "../base.ts";
import type { SessionRef } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./window.css";

export interface SessionSwitchProps {
  /** 最近的会话，按宿主给的先后列。 */
  sessions: readonly SessionRef[];
  /** 现在接着哪一个。null 是新会话。 */
  value: string | null;
  onChange: (session: string | null) => void;
  disabled?: boolean;
}

/** 这一句放进哪个会话：新开一个，或者接着最近的。 */
export function SessionSwitch({ sessions, value, onChange, disabled }: SessionSwitchProps) {
  const words = useCompanionWords();
  const now = sessions.find((session) => session.id === value);
  const entries: MenuEntry[] = [
    { id: "", label: words.window.fresh, description: words.window.freshDetail, icon: <Icon name="compose" />, checked: value === null, onSelect: () => onChange(null) },
    ...(sessions.length ? [{ type: "separator" as const }, { type: "label" as const, label: words.window.recent }] : []),
    ...sessions.map((session): MenuEntry => ({
      id: session.id, label: session.title, checked: session.id === value, onSelect: () => onChange(session.id),
      icon: session.state ? <StateMark state={session.state} iconOnly size="md" /> : <Icon name="chat" />,
      description: session.project,
    })),
  ];
  return (
    <Menu label={words.window.session} entries={entries}
      trigger={<Button variant="ghost" size="xs" trailing="chevronDown" disabled={disabled} aria-label={`${words.window.session}，${now?.title ?? words.window.fresh}`} className="du-companion-session">{now?.title ?? words.window.fresh}</Button>} />
  );
}
