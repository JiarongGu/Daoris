import { createContext } from "react";

/// The words typed in the board's filter box (Home's first band carries it from four threads on): each thread's line reads them to know whether it stands. `set` is the box's own.
export const BoardFilter = createContext<{ query: string; set: (query: string) => void }>({ query: "", set: () => {} });
