import { Connection } from "./core/connection.ts";
import { current, onChange } from "./core/router.ts";
import { Store } from "./core/store.ts";
import { lang } from "./core/translate.ts";
import { home } from "./places/home.ts";
import { frame } from "./templates/frame.ts";

const store = new Store();
const connection = new Connection(store);
const press = (row: string, verb: string, version: number) => connection.press(row, verb, version);

function show(): void {
  const place = current();
  document.body.replaceChildren(frame(place, home(store, press)));
  connection.open(place);
}

document.documentElement.lang = lang;
onChange(show);
show();
