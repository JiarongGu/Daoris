import type { SVGProps } from "react";

/** 空白处的小画。只用线、一块软底和一点主色，跟着日夜走。 */
export type IllustrationName = "chat" | "folder" | "search" | "inbox" | "plug" | "done" | "broken" | "offline";

const drawings: Record<IllustrationName, { soft: string; line: string; accent: string }> = {
  chat: {
    soft: "M22 22h44a8 8 0 0 1 8 8v20a8 8 0 0 1-8 8H42L30 68V58h-8a8 8 0 0 1-8-8V30a8 8 0 0 1 8-8Z",
    line: "M22 22h44a8 8 0 0 1 8 8v20a8 8 0 0 1-8 8H42L30 68V58h-8a8 8 0 0 1-8-8V30a8 8 0 0 1 8-8ZM28 36h32M28 45h20",
    accent: "M84 26c1 6.5 4 9.5 10 10.5-6 1-9 4-10 10.5-1-6.5-4-9.5-10-10.5 6-1 9-4 10-10.5Z",
  },
  folder: {
    soft: "M20 32a6 6 0 0 1 6-6h16l7 8h31a6 6 0 0 1 6 6v24a6 6 0 0 1-6 6H26a6 6 0 0 1-6-6Z",
    line: "M20 62V32a6 6 0 0 1 6-6h16l7 8h31a6 6 0 0 1 6 6v3M20 64l8-19a4 4 0 0 1 3.7-2.5h56.3a3.5 3.5 0 0 1 3.3 4.8L84 66.2a6 6 0 0 1-5.6 3.8H24a4 4 0 0 1-4-6Z",
    accent: "M52 56h14M59 49v14",
  },
  search: {
    soft: "M66 40a20 20 0 1 1-40 0 20 20 0 0 1 40 0Z",
    line: "M66 40a20 20 0 1 1-40 0 20 20 0 0 1 40 0ZM60.5 54.5 78 72M80 26h10M84 36h12M80 46h7",
    accent: "M38 40h16",
  },
  inbox: {
    soft: "M20 48l9-22a5 5 0 0 1 4.6-3h40.8a5 5 0 0 1 4.6 3l9 22v16a6 6 0 0 1-6 6H26a6 6 0 0 1-6-6Z",
    line: "M20 48l9-22a5 5 0 0 1 4.6-3h40.8a5 5 0 0 1 4.6 3l9 22v16a6 6 0 0 1-6 6H26a6 6 0 0 1-6-6ZM20 48h18l5 9h22l5-9h18",
    accent: "M46 39l6 6 11-12",
  },
  plug: {
    soft: "M36 36h26v10a13 13 0 0 1-26 0Z",
    line: "M43 22v14M55 22v14M33 36h32M36 36v10a13 13 0 0 0 26 0V36M49 59v5a8 8 0 0 0 8 8h12a8 8 0 0 0 8-8v-4",
    accent: "M77 52v-7M69 48l-4-4M85 48l4-4",
  },
  done: {
    soft: "M76 46a22 22 0 1 1-44 0 22 22 0 0 1 44 0Z",
    line: "M76 46a22 22 0 1 1-44 0 22 22 0 0 1 44 0ZM22 32h.1M18 50h.1M86 28h.1M90 48h.1M84 66h.1M26 66h.1",
    accent: "M44 47l7 7 13-15",
  },
  broken: {
    soft: "M24 28a6 6 0 0 1 6-6h48a6 6 0 0 1 6 6v36a6 6 0 0 1-6 6H30a6 6 0 0 1-6-6Z",
    line: "M50 70H30a6 6 0 0 1-6-6V28a6 6 0 0 1 6-6h28M66 22h12a6 6 0 0 1 6 6v36a6 6 0 0 1-6 6H62M24 33h30M65 33h19M32 27.5h.1M37 27.5h.1M42 27.5h.1",
    accent: "M62 18l-6 16 8 9-9 11 7 8-6 14",
  },
  offline: {
    soft: "M38 66a14 14 0 0 1-2-27.8 19 19 0 0 1 36.7 4.3A12 12 0 0 1 71 66Z",
    line: "M38 66a14 14 0 0 1-2-27.8A19 19 0 0 1 52 26M62 28a19 19 0 0 1 10.7 14.5A12 12 0 0 1 80 62M56 66H38",
    accent: "M30 22l48 52",
  },
};

export interface IllustrationProps extends Omit<SVGProps<SVGSVGElement>, "name"> {
  name: IllustrationName;
  size?: number;
}

export function Illustration({ name, size = 108, ...rest }: IllustrationProps) {
  const { soft, line, accent } = drawings[name];
  return (
    <svg viewBox="0 0 108 88" width={size} height={(size * 88) / 108} fill="none" strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} aria-hidden="true" focusable="false" {...rest}>
      <path d={soft} fill="var(--du-muted)" transform="translate(3 4)" />
      <path d={line} stroke="var(--du-line-strong)" />
      <path d={accent} stroke="var(--du-accent)" strokeWidth={2.4} />
    </svg>
  );
}
