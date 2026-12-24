import { useEffect, useRef } from "react";

/// Ctrl+F looks in this conversation, or in the list of results where the person is in one, and Escape leaves the search before it closes anything behind it.
export function useFindKeys(open: boolean, show: (open: boolean) => void) {
  const latest = useRef({ open, show });
  latest.current = { open, show };
  useEffect(() => {
    // One listener for the whole visit, so it stands before the window's own Escape.
    function shortcut(event: KeyboardEvent) {
      if (event.isComposing || event.keyCode === 229 || event.defaultPrevented) return;
      const find = (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "f";
      if (!find && !(latest.current.open && event.key === "Escape")) return;
      if (find && event.target instanceof Element && event.target.closest("[data-finds]")) return;
      // A drawer or a panel over the conversation has the keys while it is up.
      if (document.querySelector("main[inert]")) return;
      event.preventDefault();
      if (!event.repeat) latest.current.show(find);
    }
    window.addEventListener("keydown", shortcut, true);
    return () => window.removeEventListener("keydown", shortcut, true);
  }, []);
}
