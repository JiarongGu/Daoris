import "../styles/base.css";

export function LiveRegion({ message }: { message: string }) {
  return <div className="du-foundation-hidden" role="status" aria-live="polite" aria-atomic="true">{message}</div>;
}

