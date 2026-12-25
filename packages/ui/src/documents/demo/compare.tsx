import { useMemo, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { DocumentCompare, TextDiff } from "../index.ts";
import { article, later, sources } from "./data.ts";
import { Piece } from "./kit.tsx";

const plain = { before: "周末两天不营业，会提前贴出告示。", after: "只有搬主书架的周六、周日不营业，会提前三周贴出告示。" };

/** 版本对比：左右对照或合并显示，只看改动，逐处走动。右边的字改了马上重新比。 */
export function Compare() {
  const [pair, setPair] = useState<"versions" | "same">("versions");
  const [typed, setTyped] = useState(plain.after);
  const after = useMemo(() => (pair === "versions" ? later : article), [pair]);
  return (
    <>
      <div className="du-documents-demo-line">
        <Button size="xs" aria-pressed={pair === "versions"} onClick={() => setPair("versions")}>两个版本</Button>
        <Button size="xs" aria-pressed={pair === "same"} onClick={() => setPair("same")}>同一版比自己</Button>
        <span>窄的地方自动合并成一栏。</span>
      </div>
      <DocumentCompare className="du-documents-demo-compare" before={article} after={after} sources={sources} beforeLabel="上周五的版本" afterLabel={pair === "versions" ? "今天的版本" : "上周五的版本"} />
      <Piece title="一句话的改动" text="下面随便改，上面逐词标出增删。汉字按词断开，不会一个字一个字地碎。" wide>
        <p className="du-documents-demo-diff"><TextDiff before={plain.before} after={typed} /></p>
        <textarea className="du-documents-demo-source" rows={2} value={typed} aria-label="改后的句子" onChange={(event) => setTyped(event.target.value)} />
      </Piece>
    </>
  );
}
