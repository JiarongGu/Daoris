import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Scrim } from "../atoms/scrim.tsx";
import "./dialog.css";

/// A box that floats over the window on a scrim and takes the focus the way a dialog does: the palette and the shortcuts sheet are each one. `className` names the
/// organism that fills it, which sets its width (never past the window's); a press on the scrim is `onClose`.
export function Dialog({ className, label, onClose, children }: { className: string; label: string; onClose: () => void; children: ReactNode }) {
  return (
    <Scrim onClose={onClose}>
      <Box className={`dialog ${className}`} role="dialog" aria-modal="true" label={label}>{children}</Box>
    </Scrim>
  );
}
