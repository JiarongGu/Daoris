import { Component, useEffect, useRef, useState, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { collections, entries, searchCatalog } from "./collections.ts";
import declarations from "virtual:daoris-declarations";
import { CodeGroup, CodeBlock } from "../src/developer/index.ts";
import { Markdown } from "../src/documents/index.ts";
import { Scenarios } from "./scenarios.tsx";
import "./catalog.css";

const paths = {
  search: "M16.5 16.5 21 21 M18 10.5a7.5 7.5 0 1 1-15 0 7.5 7.5 0 1 1 15 0",
  sun: "M12 2v2 M12 20v2 M2 12h2 M20 12h2 M5 5l1.5 1.5 M17.5 17.5 19 19 M19 5l-1.5 1.5 M6.5 17.5 5 19 M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0",
  moon: "M20 15A9 9 0 0 1 9 4a9 9 0 1 0 11 11Z",
  menu: "M4 6h16M4 12h16M4 18h16", x: "M6 6l12 12M6 18 18 6",
  arrow: "M5 12h14m-6-6 6 6-6 6", reset: "M3 10a9 9 0 1 1 2 8 M3 4v6h6",
  open: "M13 4h7v7m0-7L9 15M9 4H4v16h16v-5",
  full: "M3 4h18v13H3zM12 17v4m-5 0h10",
  tablet: "M5 3h14v18H5zM11 18h2", phone: "M7 2h10v20H7zM11 19h2",
  home: "M3 4h8v6H3z M15 4h6v10h-6z M3 14h8v6H3z M15 18h6v2h-6z"
};

function Glyph({ d, size = 18 }: { d: string; size?: number }) {
  return <svg aria-hidden="true" width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.65" strokeLinejoin="round" strokeLinecap="round"><path d={d} /></svg>;
}
function Brand() {
  return <svg aria-hidden="true" width="30" height="30" viewBox="0 0 32 32" fill="currentColor">
    <path d="M15 2 2 15l13-4ZM17 2v9l13 4ZM2 17l13 13v-9ZM17 30l13-13-13 4Z"/>
    <path d="m16 11 5 5-5 5-5-5z" opacity=".58"/>
  </svg>;
}

const modes = ["交互预览", "公开接口", "示例源码"] as const;
const sizes = [
  ["自适应", paths.full, "100%"], ["平板 768", paths.tablet, "768px"], ["手机 390", paths.phone, "390px"],
] as const;

function Code({ text }: { text: string }) {
  return <CodeBlock value={text} language="typescript" defaultWrap defaultExpanded />;
}

class Fault extends Component<{ children: ReactNode }, { error?: Error }> {
  state: { error?: Error } = {};
  static getDerivedStateFromError(error: Error) { return { error }; }
  render() {
    return this.state.error ? <p role="alert">示例加载失败 · {this.state.error.message}</p> : this.props.children;
  }
}

function Source({ files, term }: { files: Record<string, string>; term?: string }) {
  const items = Object.entries(files).map(([path, value]) => {
    const highlights = term ? value.split("\n").flatMap((line, i) =>
      line.includes(term) ? [{ start: i + 1, end: i + 1 }] : []) : [];
    return { id: path, label: path, value, path, lineNumbers: true, defaultExpanded: true, highlights };
  });
  items.sort((a, b) => Number(!!b.highlights.length) - Number(!!a.highlights.length)
    || Number(b.id === "Demo.tsx") - Number(a.id === "Demo.tsx"));
  return <div className="cat-source"><CodeGroup label="示例文件" items={items} /></div>;
}

function Preview({ item, dark, page, focus }: { item: typeof entries[number]; dark: boolean; page: number; focus?: string }) {
  const [size, resize] = useState(0);
  const [key, restart] = useState(0);
  const src = "?example=" + item.id + "#view/" + item.id + "/" + (dark ? "dark" : "light");
  const frame = useRef<HTMLIFrameElement>(null);
  const [initial] = useState(src);
  const [opened, setOpened] = useState(page === 0);
  useEffect(() => { if (page === 0) setOpened(true); }, [page]);
  function sendTheme() {
    frame.current?.contentWindow?.postMessage({ previewTheme: dark ? "dark" : "light" }, "*");
  }
  useEffect(sendTheme, [dark]);
  const [widthName, , width] = sizes[size];
  const spec = item.api.includes(focus ?? "") ? focus : item.components[0] ?? item.api[0];
  const symbol = spec ? declarations[item.group]?.[spec] : undefined;
  const anchor = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (focus && page === 1) anchor.current?.scrollIntoView({ block: "start" });
  }, [focus, page]);
  return <>
    <div className="cat-toolbar">
      <nav aria-label="展示方式">{modes.map((label, i) => i === 1 && !item.api.length ? null :
        <a key={label} href={"#/" + item.id + "/" + i + (focus ? "/" + focus : "")} aria-current={page === i ? "page" : undefined}>{label}</a>)}</nav>
      {page === 0 && <div className="cat-utilities" aria-label="预览尺寸">
        {sizes.map(([name, d], i) => <button className="cat-tool" key={name} aria-pressed={i === size} aria-label={name} title={name} onClick={() => resize(i)}><Glyph d={d} /></button>)}
        <span className="cat-pipe" />
        <button className="cat-tool" aria-label="重置示例" title="重置示例" onClick={() => restart(n => n + 1)}><Glyph d={paths.reset} /></button>
        {document.fullscreenEnabled && <button className="cat-tool" aria-label="全屏预览" title="全屏预览 · Esc 退出" onClick={() => {
          const node = frame.current;
          if (node) void node.requestFullscreen().catch(() => node.focus());
        }}><Glyph d="M9 4H4v5m11-5h5v5M4 15v5h5m11-5v5h-5" /></button>}
        <a className="cat-tool" aria-label="独立打开" title="独立打开" href={src} target="_blank" rel="noreferrer"><Glyph d={paths.open} /></a>
      </div>}
    </div>
    {page === 0 && !item.Demo && <p role="status">交互示例正在制作中。</p>}
    {opened && item.Demo && <div className="cat-board" hidden={page !== 0}>
      <iframe key={item.id + key} ref={frame} src={initial} onLoad={sendTheme} allowFullScreen title={item.title + " · " + widthName} style={{ width }} />
    </div>}
    {page === 1 && <section className="cat-api">
      <Code text={'import { ' + spec + ' } from "@daoris/ui/' + item.id + '";\nimport "@daoris/ui/style.css";'} />
      {[item.components, item.api.filter(name => !item.components.includes(name))].map((names, i) =>
        names.length ? <section key={i}>
          <h2>{i ? "其他公开导出" : "组件"} <small>{names.length}</small></h2>
          <div className="cat-chips">{names.map(name =>
            <a key={name} aria-current={name === spec ? "true" : undefined} href={"#/" + item.id + "/1/" + name}>{name}</a>)}</div>
        </section> : null)}
      {spec && <div className="cat-signature" ref={anchor}>
        <h2>{spec}</h2>
        {symbol?.note && <p>{symbol.note}</p>}
        <Code text={item.group + "." + spec + (symbol ? "  " + symbol.signature : "")} />
        {!!symbol?.fields.length && <div className="cat-table" tabIndex={0}>
          <table><caption>组件参数</caption>
            <thead><tr><th>名称</th><th>类型</th><th>说明</th></tr></thead>
            <tbody>{symbol.fields.map(field => <tr key={field.name + ":" + field.type}>
              <td><code>{field.name}</code> {field.required && <small>必填</small>}</td>
              <td><code>{field.type}</code></td><td>{field.note}</td>
            </tr>)}</tbody>
          </table>
        </div>}
      </div>}
      {item.manual && <><h2>使用说明</h2><div className="cat-manual"><Markdown text={item.manual} headingShift={2} /></div></>}
    </section>}
    {page === 2 && <Source files={item.sources} term={focus} />}
  </>;
}

function Catalog() {
  const [hash, navigate] = useState(location.hash);
  const [dark, theme] = useState(document.documentElement.dataset.theme === "dark");
  const [query, search] = useState("");
  const [drawer, toggle] = useState(false);
  const input = useRef<HTMLInputElement>(null);
  const [, id, mode, focus] = hash.split("/");
  const item = entries.find(group => group.id === id);
  const scenarios = id === "scenarios";
  const match = query.trim().toLowerCase();
  const { groups, demos, results } = searchCatalog(match);
  const page = (mode === "1" && item?.api.length) || mode === "2" ? Number(mode) : 0;
  const componentCount = collections.reduce((count, group) => count + group.components.length, 0);
  const total = collections.reduce((count, group) => count + group.api.length, 0);

  useEffect(() => {
    function go() {
      navigate(location.hash);
      toggle(false);
      search("");
      window.scrollTo({ top: 0 });
    }
    function press(event: KeyboardEvent) {
      if (event.isComposing || event.defaultPrevented) return;
      if (event.key === "Escape") { search(""); toggle(false); input.current?.blur(); }
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        toggle(true);
        requestAnimationFrame(() => input.current?.select());
      }
    }
    window.addEventListener("hashchange", go);
    window.addEventListener("keydown", press);
    return () => {
      window.removeEventListener("hashchange", go);
      window.removeEventListener("keydown", press);
    };
  }, []);
  useEffect(() => {
    const value = dark ? "dark" : "light";
    document.documentElement.dataset.theme = value;
    try { localStorage.setItem("daoris.ui.theme", value); } catch { /* File previews can be read-only. */ }
  }, [dark]);
  useEffect(() => { document.title = (item?.title ?? (scenarios ? "场景清单" : "全部组件")) + " · 道衍组件库"; }, [item, scenarios]);
  return <div className="cat-shell">
    {drawer && <button aria-label="收起目录" className="cat-shade" onClick={() => toggle(false)} />}
    <aside className="cat-rail" data-visible={drawer}>
      <a href="#/" className="cat-logo" onClick={() => { search(""); toggle(false); }}><Brand /><b>道衍</b><span>组件库</span></a>
      <label className="cat-filter">
        <Glyph d={paths.search} size={17} />
        <input type="search" ref={input} placeholder="搜索组件或用法" aria-label="搜索组件" value={query} onChange={e => search(e.target.value)}
          onKeyDown={event => {
            if (event.key !== "Enter" || event.nativeEvent.isComposing || (!groups.length && !demos.length)) return;
            const exact = [...groups, ...demos].find(entry => entry.title === match || entry.group.toLowerCase() === match);
            const symbol = results[0];
            const first = exact ?? symbol?.item ?? groups[0] ?? demos[0];
            location.hash = "#/" + first.id + (!exact && symbol ? "/1/" + symbol.name : "");
            toggle(false); search("");
          }} />
        {!query && <kbd>Ctrl K</kbd>}
      </label>
      <nav className="cat-menu" aria-label="组件目录" onClick={event => {
        if ((event.target as Element).closest("a")) { search(""); toggle(false); }
      }}>
        {!match && <><a href="#/" aria-current={!item && !scenarios ? "page" : undefined}><Glyph d={paths.home} />全部组件</a>
          <a href="#/scenarios" aria-current={scenarios ? "page" : undefined}><Glyph d="M3 6l2 2 4-4m3 2h9M3 13l2 2 4-4m3 2h9M12 20h9" />场景清单</a></>}
        {demos.length > 0 && <><div className="cat-caption">组合示例</div>
          {demos.map(example => <a key={example.id} href={"#/" + example.id} aria-current={item === example ? "page" : undefined}>
            <Glyph d={example.icon} />{example.title}</a>)}</>}
        <div className="cat-caption">{match ? "搜索结果" : "组件分类"}</div>
        {!groups.length && !demos.length && <p>没有匹配的组件</p>}
        {groups.map(group => <div key={group.id}>
          <a href={"#/" + group.id} aria-current={item === group ? "page" : undefined}>
            <Glyph d={group.icon} />{group.title}<small title={group.api.length + " 项公开导出"}>{group.components.length || "—"}</small>
          </a>
          {match && results.filter(hit => hit.item === group).map(({name, description}) =>
            <a key={name} className="cat-result" title={description} href={"#/" + group.id + "/1/" + name}>{name}
              {description && <span>{description}</span>}
            </a>)}
        </div>)}
      </nav>
      <footer>Daoris UI<span>React · TypeScript</span></footer>
    </aside>
    <main className="cat-main">
      <header className="cat-head">
        <button className="cat-tool cat-toggle" aria-label="打开目录" onClick={() => toggle(true)}><Glyph d={paths.menu} /></button>
        <a href="#/">组件库</a><span>/</span>{item?.title ?? (scenarios ? "场景清单" : "总览")}
        <button className="cat-tool cat-theme" title={dark ? "切换到浅色" : "切换到深色"} onClick={() => theme(!dark)}>
          <Glyph d={dark ? paths.sun : paths.moon} />{dark ? "浅色" : "深色"}
        </button>
      </header>
      <div className="cat-body">
        <section className="cat-intro">
          <div className="cat-kicker">{item?.group ?? "DAORIS UI"}</div>
          <h1>{item?.title ?? (scenarios ? "场景清单" : "组件总览")}</h1>
          <p>{scenarios ? "按使用场景查找组件。下列项目是验证目标，示例使用本地数据，实际操作由宿主执行。" : item?.description ?? (collections.length + " 个分类，" + total + " 项公开导出，其中 " + componentCount + " 项为组件。选择一组查看交互、接口与用法。")}</p>
        </section>
        {scenarios ? <Scenarios /> : item ? <Preview key={id} item={item} dark={dark} page={page} focus={focus} /> :
          <>{!!demos.length && <div className="cat-examples">{demos.map(example =>
            <a key={example.id} href={"#/" + example.id}>
              <span><Glyph d={example.icon} size={21} />{example.id === "desk" ? "三栏桌面 · 南塘图书馆" : "组合示例"}</span>
              <h2>{example.title}<Glyph d={paths.arrow} /></h2>
              <p>{example.description}</p>
            </a>)}</div>}
          <div className="cat-grid">{groups.map(group => <a key={group.id} className="cat-card" href={"#/" + group.id}>
            <div><span className="cat-badge"><Glyph d={group.icon} size={23} /></span><small>{group.api.length ? group.components.length + " 个组件" : "制作中"}</small></div>
            <h2>{group.title}<Glyph d={paths.arrow} size={17} /></h2>
            <p>{group.description}</p>
          </a>)}</div></>}
      </div>
    </main>
  </div>;
}

const [, group, color, section] = location.hash.split("/");
const standalone = location.hash.startsWith("#view/");
let scheme = standalone ? color : "";
if (!scheme) {
  try { scheme = localStorage.getItem("daoris.ui.theme") ?? ""; } catch { /* Session theme only. */ }
}
document.documentElement.dataset.theme = scheme || (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light");
const demo = entries.find(item => item.id === group);
const Demo: React.ComponentType<{ initialSection?: string }> | undefined = demo?.Demo;
if (standalone) {
  document.title = (demo?.title ?? "示例") + " · Daoris UI";
  window.addEventListener("message", event => {
    const next = event.data?.previewTheme;
    if (event.source === window.parent && (next === "light" || next === "dark")) {
      document.documentElement.dataset.theme = next;
    }
  });
}
createRoot(document.getElementById("catalog")!).render(<Fault>
  {standalone ? <div className="cat-scene">{Demo ? <Demo initialSection={section} /> : <p>找不到示例</p>}</div> : <Catalog />}
</Fault>);
