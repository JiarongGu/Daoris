import { createContext, use, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type HTMLAttributes, type ReactNode } from "react";
import { Hint } from "./hint.tsx";
import { useLatest, useMedia, useRoving } from "./hooks.ts";
import { Icon, type IconName } from "./icon.tsx";
import { cx } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./theme.css";

export type Theme = "light" | "dark";
export type ThemeMode = Theme | "system";
export type Density = "comfortable" | "compact";
export type TextSize = "small" | "medium" | "large";

export interface Appearance {
  mode: ThemeMode;
  density: Density;
  textSize: TextSize;
}

export interface ThemeValue extends Appearance {
  /** 实际显示的日或夜，system 已经换算好。 */
  theme: Theme;
  set: (change: Partial<Appearance>) => void;
}

const initial: Appearance = { mode: "system", density: "comfortable", textSize: "medium" };
const ThemeContext = createContext<ThemeValue>({ ...initial, theme: "light", set: () => undefined });

const allowed = {
  mode: ["system", "light", "dark"],
  density: ["comfortable", "compact"],
  textSize: ["small", "medium", "large"],
} as const;

function parse(text: string | null): Partial<Appearance> {
  if (!text) return {};
  try {
    const read = JSON.parse(text) as Record<string, unknown>;
    return Object.fromEntries(Object.entries(allowed).flatMap(([key, values]) =>
      (values as readonly unknown[]).includes(read[key]) ? [[key, read[key]]] : []));
  } catch {
    return {};
  }
}

function recall(key: string | undefined): Partial<Appearance> {
  if (!key || typeof localStorage === "undefined") return {};
  try { return parse(localStorage.getItem(key)); } catch { return {}; }
}

export interface ThemeProviderProps {
  /** 由外面掌管的外观，给了哪一项哪一项就听外面的。 */
  value?: Partial<Appearance>;
  /** 没有记住过时的初始外观。 */
  initialValue?: Partial<Appearance>;
  onChange?: (next: Appearance) => void;
  /** 写进 localStorage 的键。不给就不记。 */
  storageKey?: string;
  children: ReactNode;
}

/** 管整个页面的外观：把 data-theme、data-density、data-text-size 写在 <html> 上。一个页面放一个。 */
export function ThemeProvider({ value, initialValue, onChange, storageKey, children }: ThemeProviderProps) {
  const systemDark = useMedia("(prefers-color-scheme: dark)");
  const [own, setOwn] = useState<Appearance>(() => ({ ...initial, ...initialValue, ...recall(storageKey) }));
  const mode = value?.mode ?? own.mode;
  const density = value?.density ?? own.density;
  const textSize = value?.textSize ?? own.textSize;
  const theme: Theme = mode === "system" ? (systemDark ? "dark" : "light") : mode;
  const report = useLatest(onChange);

  const current = useRef<Appearance>({ mode, density, textSize });
  useLayoutEffect(() => { current.current = { mode, density, textSize }; }, [mode, density, textSize]);

  const set = useCallback((change: Partial<Appearance>) => {
    const next = { ...current.current, ...change };
    current.current = next;
    setOwn(next);
    if (storageKey) try { localStorage.setItem(storageKey, JSON.stringify(next)); } catch { /* 存不下就只在这一次有效 */ }
    report(next);
  }, [storageKey, report]);

  useEffect(() => {
    if (!storageKey) return;
    const follow = (event: StorageEvent) => {
      if (event.key === storageKey) setOwn((old) => ({ ...old, ...parse(event.newValue) }));
    };
    window.addEventListener("storage", follow);
    return () => window.removeEventListener("storage", follow);
  }, [storageKey]);

  useLayoutEffect(() => {
    const root = document.documentElement;
    const changing = root.dataset.theme !== undefined && root.dataset.theme !== theme;
    if (changing) root.dataset.themeSwitching = "";
    root.dataset.theme = theme;
    root.dataset.density = density;
    root.dataset.textSize = textSize;
    if (!changing) return;
    void root.offsetWidth;
    const frame = requestAnimationFrame(() => { delete root.dataset.themeSwitching; });
    return () => { cancelAnimationFrame(frame); delete root.dataset.themeSwitching; };
  }, [theme, density, textSize]);

  const context = useMemo<ThemeValue>(() => ({ mode, density, textSize, theme, set }), [mode, density, textSize, theme, set]);
  return <ThemeContext value={context}>{children}</ThemeContext>;
}

export const useTheme = (): ThemeValue => use(ThemeContext);

export interface ThemeScopeProps extends HTMLAttributes<HTMLDivElement> {
  /** 不给就跟着外层。 */
  theme?: Theme;
  density?: Density;
  textSize?: TextSize;
}

/** 页面里的一座小岛，有自己的日夜、疏密或字号，外面不受影响。 */
export function ThemeScope({ theme, density, textSize, className, children, ...rest }: ThemeScopeProps) {
  const outer = use(ThemeContext);
  const context = useMemo<ThemeValue>(() => ({
    ...outer,
    theme: theme ?? outer.theme,
    mode: theme ?? outer.mode,
    density: density ?? outer.density,
    textSize: textSize ?? outer.textSize,
  }), [outer, theme, density, textSize]);
  return (
    <div {...rest} className={cx("du-foundation-scope", className)} data-theme={context.theme} data-density={density} data-text-size={textSize}>
      <ThemeContext value={context}>{children}</ThemeContext>
    </div>
  );
}

/** 放进 <head> 最前面的一小段脚本，页面第一次画出来就是对的颜色，不会先白一下。 */
export function themeScript(storageKey: string): string {
  const key = JSON.stringify(storageKey).replace(/</gu, "\\u003c");
  return `(function(){var a={},r=document.documentElement;try{a=JSON.parse(localStorage.getItem(${key}))||{}}catch(e){}`
    + `r.dataset.theme=a.mode==="light"||a.mode==="dark"?a.mode:matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light";`
    + `if(a.density==="compact")r.dataset.density=a.density;if(a.textSize==="small"||a.textSize==="large")r.dataset.textSize=a.textSize})()`;
}

export interface ThemeSwitchProps extends Omit<HTMLAttributes<HTMLDivElement>, "onChange"> {
  /** 图标旁边写出名字。 */
  labels?: boolean;
  /** 不接 ThemeProvider 时自己给值。 */
  value?: ThemeMode;
  onChange?: (mode: ThemeMode) => void;
}

const modes: { mode: ThemeMode; icon: IconName; word: "themeSystem" | "themeLight" | "themeDark" }[] = [
  { mode: "system", icon: "monitor", word: "themeSystem" },
  { mode: "light", icon: "sun", word: "themeLight" },
  { mode: "dark", icon: "moon", word: "themeDark" },
];

/** 浅色、深色、跟随系统三选一。方向键直接切换。 */
export function ThemeSwitch({ labels, value, onChange, className, ...rest }: ThemeSwitchProps) {
  const theme = useTheme();
  const words = useWords();
  const now = value ?? theme.mode;
  const choose = (mode: ThemeMode) => {
    if (value === undefined) theme.set({ mode });
    onChange?.(mode);
  };
  const onKeyDown = useRoving({ selector: "[role=radio]", orientation: "both", onMove: (element) => element.click() });
  return (
    <div role="radiogroup" aria-label={words.theme} onKeyDown={onKeyDown} {...rest} className={cx("du-foundation-theme-switch", className)}>
      {modes.map(({ mode, icon, word }) => {
        const option = (
          <button key={mode} type="button" role="radio" aria-checked={now === mode} aria-label={words[word]} tabIndex={now === mode ? 0 : -1}
            className="du-foundation-theme-option" onClick={() => choose(mode)}>
            <Icon name={icon} size={16} />
            {labels && <span>{words[word]}</span>}
          </button>
        );
        return labels ? option : <Hint key={mode} content={words[word]}>{option}</Hint>;
      })}
    </div>
  );
}
