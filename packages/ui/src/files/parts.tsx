import "./base.css";

/* 本目录内部用的小件：勾选、并排选择、占位。按钮、图标、空态都用 foundation。 */

/** 还没取到时占住位置的几行。 */
export function Bones({ lines, label }: { lines: number; label: string }) {
  return (
    <div role="status" aria-label={label} className="du-files-bones">
      {Array.from({ length: lines }, (_, index) => (
        <div key={index}>
          <span className="du-files-bone" style={{ width: 18, height: 18, borderRadius: "50%" }} />
          <span>
            <span className="du-files-bone" style={{ width: `${46 + ((index * 19) % 38)}%`, height: 11 }} />
            <span className="du-files-bone" style={{ width: "30%", height: 9 }} />
          </span>
        </div>
      ))}
    </div>
  );
}
