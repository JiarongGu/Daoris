import { useState } from "react";
import {
  Button, ButtonGroup, Heading, Row, Text, ThemeScope, ThemeSwitch, ToastProvider, useMedia,
  type Density, type TextSize, type ThemeMode,
} from "./index.ts";
import { ControlsChapter } from "./demo/controls.tsx";
import { DesignChapter } from "./demo/design.tsx";
import { DisplayChapter } from "./demo/display.tsx";
import { FeedbackChapter } from "./demo/feedback.tsx";
import "./demo/demo.css";

const chapters = [["color", "颜色"], ["text", "文字"], ["icons", "图标"], ["buttons", "按钮"], ["status", "身份与状态"], ["display", "卡片与信息"], ["feedback", "反馈"], ["loading", "加载"], ["empty", "空与错"]] as const;
const densities: [Density, string][] = [["comfortable", "宽松"], ["compact", "紧凑"]];
const textSizes: [TextSize, string][] = [["small", "小"], ["medium", "中"], ["large", "大"]];

/** 外观只改这一页里的小岛，不动外层页面。mode 为空时跟着外层。 */
export default function Demo() {
  const systemDark = useMedia("(prefers-color-scheme: dark)");
  const outer = typeof document === "undefined" ? undefined : document.documentElement.dataset.theme;
  const [mode, setMode] = useState<ThemeMode>(outer === "dark" || outer === "light" ? outer : "system");
  const [density, setDensity] = useState<Density>("comfortable");
  const [textSize, setTextSize] = useState<TextSize>("medium");
  const theme = mode === "system" ? (systemDark ? "dark" : "light") : mode;
  return (
    <ThemeScope theme={theme} density={density} textSize={textSize} className="du-foundation-demo">
      <ToastProvider>
        <header className="du-foundation-demo-hero">
          <Heading level={1} size="3xl" display>基础与反馈</Heading>
          <Text as="p" tone="subtle">颜色、文字、图标、按钮、状态、加载与空白。其他目录都建立在它们上面。</Text>
          <Row gap={4} wrap>
            <ThemeSwitch value={mode} onChange={setMode} labels />
            <ButtonGroup label="疏密" size="sm">{densities.map(([id, name]) => <Button key={id} aria-pressed={density === id} onClick={() => setDensity(id)}>{name}</Button>)}</ButtonGroup>
            <ButtonGroup label="字号" size="sm">{textSizes.map(([id, name]) => <Button key={id} aria-pressed={textSize === id} onClick={() => setTextSize(id)}>{name}</Button>)}</ButtonGroup>
          </Row>
        </header>
        <nav className="du-foundation-demo-nav" aria-label="本页内容">
          {chapters.map(([id, name]) => <button key={id} type="button" onClick={() => document.getElementById(`foundation-${id}`)?.scrollIntoView({ behavior: "smooth", block: "start" })}>{name}</button>)}
        </nav>
        <DesignChapter />
        <ControlsChapter />
        <DisplayChapter />
        <FeedbackChapter />
      </ToastProvider>
    </ThemeScope>
  );
}
