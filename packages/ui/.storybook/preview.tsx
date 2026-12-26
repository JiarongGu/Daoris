import type { Preview } from "@storybook/react-vite";
import { useLayoutEffect } from "react";
import "../src/foundation/base.css";
import { WordsProvider } from "../src/foundation/words.tsx";

const choice = (title: string, icon: string, items: Record<string, string>) =>
  ({ description: title, toolbar: { title, icon, dynamicTitle: true, items: Object.entries(items).map(([value, name]) => ({ value, title: name })) } });

export default {
  globalTypes: {
    theme: choice("日夜", "mirror", { light: "浅色", dark: "深色" }),
    density: choice("疏密", "component", { comfortable: "宽松", compact: "紧凑" }),
    textSize: choice("字号", "paragraph", { small: "小", medium: "中", large: "大" }),
    locale: choice("语言", "globe", { zh: "中文", en: "English" }),
  },
  initialGlobals: { theme: "light", density: "comfortable", textSize: "medium", locale: "zh" },
  parameters: { layout: "fullscreen", options: { storySort: { order: ["总览", "原子", "分子", "组织", "页面"] } } },
  decorators: [(Story, { globals: { theme, density, textSize, locale } }) => {
    useLayoutEffect(() => { Object.assign(document.documentElement.dataset, { theme, density, textSize }); }, [theme, density, textSize]);
    return <WordsProvider locale={locale === "en" ? "en" : undefined}><Story /></WordsProvider>;
  }],
} satisfies Preview;
