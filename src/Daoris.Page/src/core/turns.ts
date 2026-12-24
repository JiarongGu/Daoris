/// Lets this many pieces of work run at once. They are asked for in groups, and a place that comes free goes to the group with the fewest left, so one file
/// picked while hundreds are being read does not wait for them.
export function turns(most: number) {
  const groups = new Set<(() => Promise<void>)[]>();
  let running = 0;
  function next() {
    while (running < most && groups.size) {
      const group = [...groups].reduce((few, other) => other.length < few.length ? other : few), work = group.shift()!;
      if (!group.length) groups.delete(group);
      running++;
      void work().finally(() => { running--; next(); });
    }
  }
  return <T>(works: readonly (() => Promise<T>)[]) => {
    const group: (() => Promise<void>)[] = [], all = works.map(work => new Promise<T>((done, fail) => { group.push(() => work().then(done, fail)); }));
    if (group.length) groups.add(group);
    next();
    return Promise.allSettled(all);
  };
}
