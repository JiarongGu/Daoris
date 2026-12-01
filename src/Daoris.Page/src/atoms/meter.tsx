import "./meter.css";

/// A share in percent as its unit stated it, drawn as a bar beside a figure or as a ring (the composer's); its words are the unit's own sentence, for a reader
/// that cannot see the fill. A share at or past the whole draws full, in the colour of what stops.
export function Meter({ share, label, ring = false }: { share: number; label: string; ring?: boolean }) {
  const value = Math.max(0, Math.min(100, share));
  const full = value >= 100 ? "full" : undefined;
  if (ring) {
    return (
      <svg className="meter-ring" viewBox="0 0 36 36" role="img" aria-label={label} data-full={full}>
        <circle className="meter-track" cx="18" cy="18" r="15" pathLength={100} />
        <circle className="meter-fill" cx="18" cy="18" r="15" pathLength={100} strokeDasharray={`${value} 100`} />
      </svg>
    );
  }
  return (
    <span className="meter" role="meter" aria-valuenow={value} aria-valuemin={0} aria-valuemax={100} aria-label={label} data-full={full}>
      <span className="meter-fill" style={{ inlineSize: `${value}%` }} />
    </span>
  );
}
