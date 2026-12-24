import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Mark } from "../atoms/mark.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Segments } from "../molecules/tabs.tsx";
import { setLanguage } from "../core/translate.ts";
import { chapters, frameAddress, states } from "./frames.ts";
import { beside, find, matching, type Said } from "./guide.ts";
import { galleryOrigin, fit, readView, viewAddress, widths, type Answer, type Ask, type View } from "./link.ts";
import "./studio.css";

const words = {
  title: { zh: "道衍界面预览", en: "Daoris preview" },
  sample: { zh: "全是样例数据。没有连接账号，也没有智能体在运行。", en: "Sample data only. No account is connected and no agent is running." },
  list: { zh: "可以打开的状态", en: "States to open" },
  search: { zh: "查找状态", en: "Find a state" },
  none: { zh: "没有符合的状态。", en: "No state matches." },
  clear: { zh: "清除查找", en: "Clear" },
  back: { zh: "返回上一次打开的状态", en: "Back to the last state" },
  step: { zh: "第 {at} 步，共 {of} 步", en: "Step {at} of {of}" },
  previousStep: { zh: "上一步", en: "Back a step" },
  nextStep: { zh: "下一步", en: "Next" },
  previous: { zh: "上一个", en: "Previous" },
  next: { zh: "下一个", en: "Next" },
  again: { zh: "重来", en: "Start over" },
  copy: { zh: "复制链接", en: "Copy link" },
  copied: { zh: "已复制", en: "Copied" },
  uncopied: { zh: "没能复制。地址栏里就是这个链接。", en: "It could not be copied. The address bar holds this link." },
  alone: { zh: "单独打开", en: "Open alone" },
  compare: { zh: "并排对照", en: "Side by side" },
  width: { zh: "窗口宽度", en: "Window width" },
  fill: { zh: "铺满", en: "Fill" },
  scaled: { zh: "缩小到 {scale}%", en: "Shown at {scale}%" },
  language: { zh: "语言", en: "Language" },
  theme: { zh: "主题", en: "Theme" },
  light: { zh: "浅色", en: "Light" },
  dark: { zh: "深色", en: "Dark" },
  opening: { zh: "正在打开窗口…", en: "Opening the window…" },
  failed: { zh: "窗口没能打开", en: "The window could not open" },
  silent: { zh: "页面没有回应。看一下开发服务器的输出，然后重试。", en: "The page did not answer. Check the dev server’s output, then try again." },
  retry: { zh: "重试", en: "Try again" },
  unknown: { zh: "没有叫“{id}”的状态", en: "No state is called “{id}”" },
  unknownHint: { zh: "链接可能来自另一个版本。可以从左边另选一个。", en: "The link may come from another version. Choose another state from the list." },
  start: { zh: "从头看一件事", en: "Follow one piece of work" },
  missed: { zh: "窗口打开了，但这个样例要展开的部分不在页面上：{why}", en: "The window is open, but the part this sample unfolds is not on the page: {why}" },
} satisfies Record<string, Said>;

type Say = (said: Said, args?: Record<string, string | number>) => string;
const speak = (lang: View["lang"]): Say => (said, args = {}) =>
  (lang === "en" ? said.en : said.zh).replace(/\{(\w+)\}/g, (_, name: string) => String(args[name] ?? ""));

const darkSystem = () => matchMedia("(prefers-color-scheme: dark)").matches;
const thin = matchMedia("(max-width: 860px)");
const watchThin = (changed: () => void) => {
  thin.addEventListener("change", changed);
  return () => thin.removeEventListener("change", changed);
};

// The address bar always holds the link to what is on screen. Another state is a step the browser's Back returns from; a width, a language or a theme is
// the same place seen differently.
function useView() {
  const [view, show] = useState(() => readView(location.search, darkSystem()));
  const depth = (history.state as { depth?: number } | null)?.depth ?? 0;
  const go = (change: Partial<View>) => {
    const next = { ...view, ...change }, moves = next.state !== view.state;
    history[moves ? "pushState" : "replaceState"]({ depth: moves ? depth + 1 : depth }, "", viewAddress(next));
    show(next);
  };
  useEffect(() => {
    history.replaceState({ depth }, "", viewAddress(view));
    const visit = () => show(readView(location.search, darkSystem()));
    window.addEventListener("popstate", visit);
    return () => window.removeEventListener("popstate", visit);
  }, []);
  return { view, go, canReturn: depth > 0 };
}

type Heard = { state: "opening" | "drawn" | "failed"; missed?: string; why?: string };

// One window stays loaded and draws whatever it is asked for, so changing a state, a language or a theme never flashes a blank page, and the last two keep
// what was typed. It answers each request, and says by itself when a press inside it moved the story on.
function useWindow(view: View, moved: (id: string) => void) {
  const frame = useRef<HTMLIFrameElement>(null);
  const at = useRef({ turn: 0, id: "", listening: false });
  const [heard, hear] = useState<Heard>({ state: "opening" });
  const [mount, remount] = useState(0);
  const { state: id, theme, lang } = view;
  const known = states.includes(id);
  const tell = (ask: Ask) => frame.current?.contentWindow?.postMessage(ask, galleryOrigin());
  const draw = () => {
    if (!known) return;
    at.current.id = id;
    tell({ gallery: "draw", turn: ++at.current.turn, id, theme, lang });
  };
  useEffect(() => { if (at.current.listening && id !== at.current.id) draw(); }, [id]);
  useEffect(() => { if (at.current.listening) tell({ gallery: "look", theme, lang }); }, [theme, lang]);
  useEffect(() => {
    const listen = ({ source, data }: MessageEvent<Answer>) => {
      if (!frame.current || source !== frame.current.contentWindow) return;
      if (data.gallery === "here") {
        at.current.listening = true;
        draw();
      }
      else if (data.turn !== at.current.turn) return;
      else if (data.gallery === "moved") {
        at.current.id = data.id;
        moved(data.id);
      }
      else if (data.gallery === "drawn") hear({ state: "drawn", missed: data.missed });
      else hear({ state: "failed", why: data.why });
    };
    window.addEventListener("message", listen);
    return () => window.removeEventListener("message", listen);
  });
  return {
    frame, mount, heard, known,
    // The page finished loading and its script never got as far as listening: the server or the script failed.
    loaded: () => {
      if (frame.current?.contentDocument?.documentElement.dataset.gallery === "live") return;
      at.current.listening = false;
      hear({ state: "failed" });
    },
    next: () => tell({ gallery: "next" }),
    again: () => {
      if (at.current.listening) { draw(); return; }
      hear({ state: "opening" });
      remount(mount + 1);
    },
  };
}

function useRoom() {
  const area = useRef<HTMLElement>(null);
  const [room, measure] = useState<{ width: number; height: number }>();
  useLayoutEffect(() => {
    const watch = new ResizeObserver(([entry]) => {
      const { width, height } = entry!.contentRect;
      measure({ width, height });
    });
    watch.observe(area.current!);
    return () => watch.disconnect();
  }, []);
  return { area, room };
}

/// A page drawn at its own size and shown at another, so what it lays out for a width is what that width gives.
export function Scaled({ width, height, scale, children }: { width: number; height: number; scale: number; children: ReactNode }) {
  return <div style={{ flex: "none", width: width * scale, height: height * scale, overflow: "hidden" }}>
    <div style={{ width, height, transform: scale < 1 ? `scale(${scale})` : undefined, transformOrigin: "0 0" }}>{children}</div>
  </div>;
}

function Rail({ view, say, open, search }: { view: View; say: Say; open: (id: string) => void; search: RefObject<HTMLInputElement | null> }) {
  const [query, edit] = useState("");
  const [opened, unfold] = useState(() => new Set(["market"]));
  const list = useRef<HTMLElement>(null);
  const here = find(view.state)?.group.key;
  const groups = matching(query), first = groups[0]?.states[0];
  useEffect(() => { if (here) unfold(prior => prior.has(here) ? prior : new Set(prior).add(here)); }, [here]);
  // Only another state, or its group unfolding, moves the list. Folding any other group leaves it where it is.
  useEffect(() => { list.current?.querySelector('[aria-current="page"]')?.scrollIntoView({ block: "nearest" }); }, [view.state, !!here && opened.has(here)]);
  // The arrows walk from the search box down the states on show, as they do in the window's own list.
  function walk(event: KeyboardEvent<HTMLElement>) {
    if (event.nativeEvent.isComposing || event.keyCode === 229) return;
    if (event.key === "Escape" && query) {
      event.stopPropagation();
      edit("");
      search.current?.focus();
    }
    if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
    const items = [search.current, ...event.currentTarget.querySelectorAll<HTMLElement>("[data-region=studio-list] button")];
    const index = items.indexOf(event.target as HTMLInputElement);
    if (index < 0) return;
    event.preventDefault();
    items[(index + (event.key === "ArrowDown" ? 1 : -1) + items.length) % items.length]?.focus();
  }
  return <Box as="nav" region="studio-rail" fill="page" padding="compact" edge="end" shadow="floating" label={say(words.list)} onKeyDown={walk}>
    <Box layout="stack" padding="small">
      <Box region="studio-brand"><Mark /><Heading level={1}>{say(words.title)}</Heading></Box>
      <Text tone="caption">{say(words.sample)}</Text>
      <Field search={search} label={say(words.search)} value={query} edit={edit} submit={() => { if (first) open(first.id); }} />
    </Box>
    <Box region="studio-list" reference={list}>
      {!groups.length && <Box layout="stack" padding="compact">
        <Paragraph tone="soft">{say(words.none)}</Paragraph>
        <Box layout="toolbar"><Button onClick={() => { edit(""); search.current?.focus(); }}>{say(words.clear)}</Button></Box>
      </Box>}
      {groups.map(({ key, title, note, states }) => {
        const shown = !!query.trim() || opened.has(key);
        return <Box as="section" region="studio-group" key={key}>
          <Button variant="ghost" full aria-expanded={shown} disabled={!!query.trim()} onClick={() => {
            const next = new Set(opened);
            if (!next.delete(key)) next.add(key);
            unfold(next);
          }}><Icon name="chevron" /><Text tone="strong">{say(title)}</Text><Text tone="faint">{states.length}</Text></Button>
          {shown && note && <Box padding="compact"><Text tone="caption">{say(note)}</Text></Box>}
          {shown && states.map(({ id, title }) => <Button key={id} variant="ghost" full aria-current={id === view.state ? "page" : undefined}
            onClick={() => open(id)}>
            {chapters.includes(id) && <Text tone="faint">{chapters.indexOf(id) + 1}</Text>}<Text tone="title">{say(title)}</Text>
          </Button>)}
        </Box>;
      })}
    </Box>
  </Box>;
}

/// The gallery's first page: the real window at work on sample data, with everything there is to see one press away. `doors` lead to its other pages.
export function Studio({ doors }: { doors: { href: string; title: Said }[] }) {
  const { view, go, canReturn } = useView();
  const preview = useWindow(view, id => go({ state: id }));
  const { area, room } = useRoom();
  const narrow = useSyncExternalStore(watchThin, () => thin.matches);
  const [drawer, setDrawer] = useState(false);
  const [copied, setCopied] = useState<boolean>();
  const search = useRef<HTMLInputElement>(null), opener = useRef<HTMLElement>(null), wasOpen = useRef(false);
  const say = speak(view.lang), { heard } = preview;
  const place = find(view.state), step = chapters.indexOf(view.state);
  const size = room && fit(view.width, room), before = beside(view.state, -1), after = beside(view.state, 1);

  useLayoutEffect(() => {
    document.documentElement.dataset.theme = view.theme;
    setLanguage(view.lang);
  }, [view.theme, view.lang]);
  useEffect(() => { document.title = [place && say(place.state.title), say(words.title)].filter(Boolean).join(" · "); }, [view.state, view.lang]);
  useEffect(() => setCopied(undefined), [view]);
  useEffect(() => { if (!narrow) setDrawer(false); }, [narrow]);
  // The page behind the list takes no focus until the list has gone, so the button that opened it gets its focus back afterwards.
  useEffect(() => {
    if (drawer) search.current?.focus();
    else if (wasOpen.current && narrow) opener.current?.querySelector("button")?.focus();
    wasOpen.current = drawer;
  }, [drawer]);

  const close = () => setDrawer(false);
  const open = (id: string) => {
    if (drawer) close();
    go({ state: id });
  };
  const copy = () => {
    // Without a secure address there is no clipboard to write to.
    const writing: Promise<void> = navigator.clipboard ? navigator.clipboard.writeText(location.href) : Promise.reject();
    writing.then(() => setCopied(true), () => setCopied(false));
  };

  return <Box region="studio" data-narrow={narrow || undefined} onKeyDown={event => {
    if (event.key === "Escape" && drawer && !event.nativeEvent.isComposing && event.keyCode !== 229) close();
  }}>
    {(!narrow || drawer) && <Rail view={view} say={say} open={open} search={search} />}
    {drawer && <Box region="studio-backdrop" onPointerDown={close} />}
    <Box as="main" region="studio-work" inert={drawer}>
      <Box as="header" region="studio-bar" padding="regular" edge="bottom">
        <Box region="studio-head">
          <Box layout="toolbar" reference={opener}>
            {narrow && <Button size="square" variant="ghost" aria-expanded={drawer} title={say(words.list)} aria-label={say(words.list)}
              onClick={() => setDrawer(true)}><Icon name="side" /></Button>}
            <Button size="square" variant="ghost" disabled={!canReturn} title={say(words.back)} aria-label={say(words.back)}
              onClick={() => history.back()}><Icon name="back" /></Button>
          </Box>
          <Box region="studio-title" aria-live="polite">
            <Heading>{place ? say(place.state.title) : say(words.unknown, { id: view.state })}
              {step >= 0 && <Text tone="faint">{say(words.step, { at: step + 1, of: chapters.length })}</Text>}</Heading>
            {place?.state.note && <Paragraph tone="soft">{say(place.state.note)}</Paragraph>}
          </Box>
          {preview.known && <Box layout="toolbar">
            <Button disabled={!before} onClick={() => go({ state: before! })}>{say(step >= 0 ? words.previousStep : words.previous)}</Button>
            {/* The story goes on in the window as it stands, by the same events a press in it sends. */}
            <Button variant={step >= 0 ? "primary" : "default"} disabled={!after}
              onClick={() => { if (step >= 0 && heard.state === "drawn") preview.next(); else go({ state: after! }); }}>
              {say(step >= 0 ? words.nextStep : words.next)}</Button>
            <Button variant="ghost" onClick={preview.again}>{say(words.again)}</Button>
          </Box>}
        </Box>
        <Box region="studio-tools">
          <Segments label={say(words.width)} options={widths.map(String)} value={String(view.width)} choose={width => go({ width: Number(width) })}
            display={width => Number(width) ? width : say(words.fill)} />
          <Segments label={say(words.language)} options={["zh-Hans", "en"]} value={view.lang} choose={lang => go({ lang: lang as View["lang"] })}
            display={lang => lang === "en" ? "English" : "中文"} />
          <Segments label={say(words.theme)} options={["light", "dark"]} value={view.theme} choose={theme => go({ theme: theme as View["theme"] })}
            display={theme => say(words[theme as View["theme"]])} />
          <Box layout="toolbar">
            <Button variant="ghost" onClick={copy}>{say(copied ? words.copied : words.copy)}</Button>
            {preview.known && <>
              <a className="button ghost sm" href={frameAddress(view.state, view)} target="_blank" rel="noreferrer">{say(words.alone)}</a>
              <a className="button ghost sm" href={"?id=" + view.state}>{say(words.compare)}</a>
            </>}
            {doors.map(({ href, title }) => <a key={href} className="button ghost sm" href={href}>{say(title)}</a>)}
          </Box>
          <Box role="status">
            {copied === false && <Text tone="notice">{say(words.uncopied)}</Text>}
            {size && size.scale < 1 && <Text tone="caption">{say(words.scaled, { scale: Math.round(size.scale * 100) })}</Text>}
          </Box>
        </Box>
        {preview.known && heard.missed && <Text tone="notice">{say(words.missed, { why: heard.missed })}</Text>}
      </Box>
      <Box region="studio-stage" fill="page" padding="regular">
        <Box region="studio-room" reference={area}>
          {size && <Scaled width={size.width} height={size.height} scale={size.scale}>
            <iframe key={preview.mount} ref={preview.frame} title={place ? say(place.state.title) : say(words.title)} src="gallery.html?live"
              width={size.width} height={size.height} onLoad={preview.loaded} />
          </Scaled>}
        </Box>
        {!preview.known ? <Box region="studio-cover" fill="page" role="alert"><Box layout="stack">
          <Heading>{say(words.unknown, { id: view.state })}</Heading>
          <Paragraph tone="soft">{say(words.unknownHint)}</Paragraph>
          <Box layout="toolbar"><Button variant="primary" onClick={() => go({ state: chapters[0]! })}>{say(words.start)}</Button></Box>
        </Box></Box> : heard.state === "opening" ? <Box region="studio-cover" fill="page" role="status">
          <Text tone="soft">{say(words.opening)}</Text>
        </Box> : heard.state === "failed" && <Box region="studio-cover" fill="page" role="alert"><Box layout="stack">
          <Heading>{say(words.failed)}</Heading>
          <Paragraph tone="soft" lines>{heard.why ?? say(words.silent)}</Paragraph>
          <Box layout="toolbar"><Button variant="primary" onClick={preview.again}>{say(words.retry)}</Button></Box>
        </Box></Box>}
      </Box>
    </Box>
  </Box>;
}
