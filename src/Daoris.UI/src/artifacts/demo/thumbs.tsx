import type { ArtifactKind } from "../index.ts";

/* 本地画的缩略图，不取任何图片。 */
const inks = ["#b4583a", "#4f7a5b", "#5b7a8c", "#a07a2f", "#6f5b8c", "#8c5b6f"];

export function Thumb({ kind, seed = 0 }: { kind: ArtifactKind; seed?: number }) {
  const ink = inks[seed % inks.length] ?? "#b4583a";
  const soft = { fill: ink, fillOpacity: 0.16 };
  const line = (y: number, width: number, x = 30) => <rect key={`${x}-${y}`} x={x} y={y} width={width} height="5" rx="2.5" fill="#2b2a26" fillOpacity=".17" />;
  return (
    <svg aria-hidden="true" viewBox="0 0 240 150" preserveAspectRatio="xMidYMid slice" className="du-artifacts-demo-thumb">
      <rect width="240" height="150" fill="#fbfaf6" />
      {kind === "document" && <><rect x="30" y="24" width={92 + seed * 9} height="10" rx="3" fill="#2b2a26" fillOpacity=".7" />{[50, 63, 76, 98, 111, 124].map((y, at) => line(y, 180 - ((at * 37 + seed * 23) % 70)))}</>}
      {kind === "slides" && <><rect width="240" height="150" {...soft} /><rect x="24" y="50" width="120" height="13" rx="3" fill={ink} /><rect x="24" y="74" width="84" height="6" rx="3" fill="#2b2a26" fillOpacity=".3" /><circle cx="196" cy="108" r="54" {...soft} /></>}
      {kind === "sheet" && [0, 1, 2, 3, 4, 5].map((row) => [0, 1, 2, 3].map((column) => <rect key={`${row}-${column}`} x={22 + column * 50} y={20 + row * 19} width="46" height="15" rx="2" fill={row === 0 ? ink : "#2b2a26"} fillOpacity={row === 0 ? 0.7 : (row * column + seed) % 3 ? 0.06 : 0.14} />))}
      {kind === "diagram" && <><path d={`M20 118 60 ${70 + seed * 4} 98 88 142 44 182 ${66 - seed * 3} 220 32 V130 H20Z`} {...soft} /><path d={`M20 118 60 ${70 + seed * 4} 98 88 142 44 182 ${66 - seed * 3} 220 32`} fill="none" stroke={ink} strokeWidth="3" /></>}
      {kind === "code" && <><rect width="240" height="150" fill="#2b2a26" />{[24, 38, 52, 66, 80, 94, 108, 122].map((y, at) => <rect key={y} x={24 + (at % 3) * 14} y={y} width={40 + ((at * 41 + seed * 17) % 110)} height="5" rx="2.5" fill={at % 3 === 1 ? ink : "#fff"} fillOpacity={at % 3 === 1 ? 0.95 : 0.35} />)}</>}
      {(kind === "page" || kind === "app") && <><rect x="24" y="20" width="110" height="12" rx="3" fill="#2b2a26" fillOpacity=".7" />{line(40, 150, 24)}{[0, 1, 2].map((at) => <rect key={at} x={24 + at * 66} y="60" width="60" height="34" rx="7" {...soft} />)}<rect x="24" y="106" width="70" height="20" rx="7" fill={ink} /></>}
      {kind === "image" && <><rect width="240" height="150" {...soft} /><circle cx={170 - seed * 8} cy="46" r="18" fill={ink} fillOpacity=".75" /><path d="M0 150 74 76 128 122 168 88 240 150Z" fill={ink} fillOpacity=".5" /></>}
    </svg>
  );
}
