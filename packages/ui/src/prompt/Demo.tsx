import { useState } from "react";
import { Segments } from "./parts/controls.tsx";
import { Bench } from "./demo/Bench.tsx";
import { Beginning, Carrying, Choosing, Lining, Speaking, Suggesting } from "./demo/Boards.tsx";
import "./styles/demo.css";

const pages = [
  { id: "bench", label: "整条输入栏", Page: Bench }, { id: "begin", label: "开始与任务", Page: Beginning }, { id: "choose", label: "模型与权限", Page: Choosing }, { id: "carry", label: "附件与上下文", Page: Carrying },
  { id: "line", label: "排队与送达", Page: Lining }, { id: "speak", label: "语音", Page: Speaking }, { id: "suggest", label: "建议与历史", Page: Suggesting },
];

/** 本地示例：所有回应都由定时器给出，不连接模型、账号、麦克风或网络。 */
export default function Demo() {
  const [page, setPage] = useState("bench");
  const { Page } = pages.find(item => item.id === page)!;
  return (
    <div className="du-prompt-demo">
      <header><Segments label="示例" options={pages} value={page} onChange={setPage} /><span>本地示例，不连接任何服务</span></header>
      <Page key={page} />
    </div>
  );
}
