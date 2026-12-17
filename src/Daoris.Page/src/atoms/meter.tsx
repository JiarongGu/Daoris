import "./meter.css";

export function Meter({ label, value, text }: { label: string; value: number; text: string }) {
  return <meter className="meter" aria-label={label} aria-valuetext={text} min={0} max={1} value={value} />;
}
