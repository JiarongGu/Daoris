import { useState } from "react";
import "../foundation/base.css";
import { Segmented } from "./base.ts";
import { Desk } from "./demo/Desk.tsx";
import { GatherStates, ReturnStates, RewriteStates } from "./demo/States.tsx";
import "./demo/demo.css";

const sections = { desk: "走一遍", gather: "取材", rewrite: "改写与放回", back: "回到会话" } as const;
type Section = keyof typeof sections;

/** 全部是本地的假桌面和假数据，不碰真实的桌面、剪贴板与系统通知。 */
export default function CompanionDemo() {
  const [at, setAt] = useState<Section>("desk");
  return (
    <div className="du-companion-demo">
      <Segmented aria-label="看哪一部分" value={at} onValueChange={setAt} options={Object.entries(sections).map(([value, label]) => ({ value: value as Section, label }))} />
      {at === "desk" && <Desk />}
      {at === "gather" && <GatherStates />}
      {at === "rewrite" && <RewriteStates />}
      {at === "back" && <ReturnStates />}
    </div>
  );
}
