import { useState } from "react";
import { WordsProvider, chinese, english as englishWords } from "../foundation/words.tsx";
import { AccessProvider, IdentitySwitcher, ReconnectNotice, byUrgency, needsPerson } from "./index.ts";
import { Button, Menu, Segmented } from "./parts/shared.ts";
import { brokenLinks, useHost } from "./demo/host.ts";
import { Accounts, Connectors, Devices, FirstRun, Login, PairDialog, People, Upkeep } from "./demo/pages.tsx";
import { StateGallery } from "./demo/states.tsx";
import "./demo/demo.css";

type Page = "start" | "people" | "accounts" | "connectors" | "devices" | "upkeep";
const pages: readonly { value: Page; label: string }[] = [
  { value: "start", label: "首次开始" }, { value: "people", label: "身份与组织" }, { value: "accounts", label: "账号与密钥" }, { value: "connectors", label: "连接器与授权" }, { value: "devices", label: "设备" }, { value: "upkeep", label: "断开与记录" },
];

/** 账户与接入。人物、厂家、密钥全是编的，只活在这一页里：不登录、不联网、不打开网页。 */
export default function Demo() {
  const [view, setView] = useState<"live" | "states">("live"), [page, setPage] = useState<Page>("accounts");
  const [narrow, setNarrow] = useState(false), [failing, setFailing] = useState(false), [conceal, setConceal] = useState(false), [english, setEnglish] = useState(false);
  const host = useHost(failing), { world } = host, urgent = byUrgency(brokenLinks(world)).find((link) => needsPerson(link.state) && link.waiting && !world.later.includes(link.id));
  return (
    <WordsProvider words={english ? englishWords : chinese}><AccessProvider locale={english ? "en" : "zh"} conceal={conceal}>
      <div className="du-identity-demo" data-narrow={narrow || undefined}>
        <header className="du-identity-demo-head">
          <div><h1>账户与接入</h1><p>人物、厂家和密钥都是编的，不登录也不联网。刷新就回到开头。</p></div>
          <div className="du-identity-demo-line">
            <Segmented size="sm" aria-label="看什么" value={view} onValueChange={setView} options={[{ value: "live", label: "走一遍" }, { value: "states", label: "各种处境" }]} />
            <Menu label="造一种情形" align="end" trigger={<Button size="sm" icon="sliders">造一种情形</Button>} entries={[
              { id: "failing", label: "让操作都失败", description: "看各处怎么说清楚", checked: failing, keepOpen: true, onSelect: () => setFailing(!failing) },
              { id: "narrow", label: "放进窄窗口", checked: narrow, keepOpen: true, onSelect: () => setNarrow(!narrow) },
              { id: "conceal", label: "遮住邮箱", description: "录屏时用", checked: conceal, keepOpen: true, onSelect: () => setConceal(!conceal) },
              { id: "english", label: "界面用英文", description: "示例内容仍是中文", checked: english, keepOpen: true, onSelect: () => setEnglish(!english) },
              { type: "separator" },
              { id: "empty", label: "什么都没连过", onSelect: host.empty },
              { id: "reset", label: "回到开头", onSelect: host.reset },
            ]} />
          </div>
        </header>
        <div className="du-identity-demo-nav">{view === "live" && <Segmented aria-label="哪一页" value={page} onValueChange={setPage} options={pages} />}</div>
        {view === "states" ? <StateGallery /> : (
          <div className="du-identity-demo-window" key={host.round}>
            <nav aria-label="窗口侧栏"><IdentitySwitcher identities={world.identities} current={world.current} invitations={world.invitations} onEvent={(event) => { if (event.type === "manage" || event.type === "add") setPage("people"); else return host.identity(event); }} /></nav>
            <main>
              {urgent && page !== "upkeep" && page !== "start" && <ReconnectNotice look="banner" link={urgent} onEvent={host.reconnect} deferrable />}
              {page === "start" && <FirstRun host={host} onEnter={setPage} />}
              {page === "people" && <People host={host} />}
              {page === "accounts" && <Accounts host={host} />}
              {page === "connectors" && <Connectors host={host} />}
              {page === "devices" && <Devices host={host} />}
              {page === "upkeep" && <Upkeep host={host} />}
            </main>
            <Login host={host} />
            <PairDialog host={host} />
          </div>
        )}
      </div>
    </AccessProvider></WordsProvider>
  );
}
