import { useId, useRef, useState, type KeyboardEvent } from "react";
import { cx } from "./core/foundation.ts";
import { AppsScene } from "./demo/apps.tsx";
import { BrowserScene } from "./demo/browser.tsx";
import { LibraryScene } from "./demo/library.tsx";
import { CallRecorder, CallStrip } from "./demo/shell.tsx";
import { SlidesScene } from "./demo/slides.tsx";
import { StatesScene } from "./demo/states.tsx";
import { WorkbenchScene } from "./demo/workbench.tsx";
import { ArtifactsProvider, englishArtifacts } from "./index.ts";
import "./demo/demo.css";

const scenes = [
  { id: "workbench", label: "工作台", Scene: WorkbenchScene, full: true },
  { id: "library", label: "产物库与模板", Scene: LibraryScene, full: false },
  { id: "slides", label: "幻灯片", Scene: SlidesScene, full: true },
  { id: "browser", label: "浏览器", Scene: BrowserScene, full: true },
  { id: "apps", label: "应用与权限", Scene: AppsScene, full: false },
  { id: "states", label: "各种情形", Scene: StatesScene, full: false },
] as const;

/** 产物与应用工作台的示例。内容、助手、网站和分享都在这一页里假装，不登录、不联网、不改动任何文件。 */
export default function Demo() {
  const [at, setAt] = useState(0);
  const [english, setEnglish] = useState(false);
  const tabs = useRef<HTMLDivElement>(null);
  const id = useId();
  const current = scenes[at] ?? scenes[0];
  const walk = (event: KeyboardEvent) => {
    const next = { ArrowRight: (at + 1) % scenes.length, ArrowLeft: (at - 1 + scenes.length) % scenes.length, Home: 0, End: scenes.length - 1 }[event.key];
    if (next === undefined) return;
    event.preventDefault();
    setAt(next);
    tabs.current?.querySelectorAll<HTMLElement>("[role=tab]")[next]?.focus();
  };
  return (
    <ArtifactsProvider words={english ? englishArtifacts : {}}>
      <CallRecorder>
        <div className={cx("du-artifacts-demo")} data-full={current.full || undefined}>
          <header className="du-artifacts-demo-head">
            <div ref={tabs} role="tablist" aria-label="示例" onKeyDown={walk}>
              {scenes.map((scene, index) => <button key={scene.id} type="button" role="tab" id={`${id}-${scene.id}`} aria-selected={index === at} aria-controls={`${id}-body`} tabIndex={index === at ? 0 : -1} onClick={() => setAt(index)}>{scene.label}</button>)}
            </div>
            <p>本地示例，不联网，也不连接模型</p>
            <button type="button" aria-pressed={english} onClick={() => setEnglish(!english)}>组件文案用英文</button>
          </header>
          <div role="tabpanel" id={`${id}-body`} aria-labelledby={`${id}-${current.id}`} className="du-artifacts-demo-body"><current.Scene key={current.id} /></div>
          <CallStrip />
        </div>
      </CallRecorder>
    </ArtifactsProvider>
  );
}
