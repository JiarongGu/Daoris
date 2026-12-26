import { extendIcons } from "../foundation/Icon.tsx";

/* 两个共用图标里没有的动作；其余名字与共用图标相同。 */
export const Icon = extendIcons({
  sync: "M4.25 9A5.9 5.9 0 0 1 15 6.75M15.25 3.75v3.5h-3.5M15.75 11A5.9 5.9 0 0 1 5 13.25M4.75 16.25v-3.5h3.5",
  move: "M3.5 5h5l1.5 2h6.5v8.5h-13zM8 11.25h4.5m0 0-1.75-1.75m1.75 1.75L10.75 13",
});

export type FilesIconName = Parameters<typeof Icon>[0]["name"];
