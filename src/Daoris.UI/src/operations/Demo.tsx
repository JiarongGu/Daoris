import { useState } from "react";
import { ToastProvider } from "../foundation/toast.tsx";
import { OperationsProvider } from "./index.ts";
import { Button, Menu, Segmented } from "./parts/shared.ts";
import { LiveCenter } from "./demo/center.tsx";
import { useHost } from "./demo/host.ts";
import { StateGallery } from "./demo/states.tsx";
import "./demo/demo.css";

type View = "center" | "states";

/** 运行与调度中心。全部数据都是编的，只活在这一页里：不连接任何服务，不读这台电脑。 */
export default function Demo() {
  const [view, setView] = useState<View>("center"), [narrow, setNarrow] = useState(false), [trouble, setTrouble] = useState(false), [english, setEnglish] = useState(false);
  const host = useHost(trouble), { world } = host;
  return (
    <OperationsProvider {...(english ? { locale: "en-GB" } : {})}>
      <ToastProvider>
        <div className="du-operations-demo">
          <header className="du-operations-demo-head">
            <div><h1>运行与调度</h1><p><b>本地示例</b>人物、额度和进度都是编的，不连接任何服务。刷新就回到开头。</p></div>
            <div>
              <Segmented<View> size="sm" aria-label="看什么" value={view} onValueChange={setView} options={[{ value: "center", label: "调度台" }, { value: "states", label: "各种处境" }]} />
              <Menu label="造一种情形" align="end" trigger={<Button size="sm" icon="sliders">造一种情形</Button>} entries={[
                { type: "label", label: "从现在起" },
                { id: "trouble", label: "让操作都失败", description: "按什么都会说清楚没成", checked: trouble, keepOpen: true, onSelect: () => setTrouble(!trouble) },
                { id: "narrow", label: "放进窄窗口", description: "看各处怎么折", checked: narrow, keepOpen: true, onSelect: () => setNarrow(!narrow) },
                { id: "english", label: "界面用英文", description: "示例里的内容仍是中文", checked: english, keepOpen: true, onSelect: () => setEnglish(!english) },
                { type: "separator" },
                { id: "drop", label: "和那台电脑断开", disabled: world.link.state !== "online", onSelect: host.drop },
                { id: "clear", label: "全都清空", onSelect: host.clear },
                { id: "reset", label: "回到开头", onSelect: host.reset },
              ]} />
            </div>
          </header>
          {view === "center" ? <div className="du-operations-demo-window" data-narrow={narrow || undefined}><LiveCenter host={host} /></div> : <div data-narrow={narrow || undefined} className="du-operations-demo-gallery"><StateGallery /></div>}
        </div>
      </ToastProvider>
    </OperationsProvider>
  );
}
