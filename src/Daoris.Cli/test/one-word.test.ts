import { test } from 'node:test';
import assert from 'node:assert/strict';

// One word for the scope, the CLI's own: *circle* and *workspace* must not both name it in the interface
// or in the sentences the CLI, the driver and the service print. The web's catalogues are held by
// its own i18n test; this holds the other doors. *Circle* stays prose in the design documents.

/**
 * Every string literal on a line that is not a comment, with its interpolations removed: `{circle}`
 * names a variable, and nobody reads that. What is left is what the program prints.
 */
export function circlesSaid(file: string, text: string): string[] {
  const hits: string[] = [];
  text.split('\n').forEach((line, index) => {
    if (/^\s*(\/\/|\*|\/\*|--)/.test(line)) return;
    for (const match of line.matchAll(/(["'`])((?:\\.|(?!\1).)*)\1/g)) {
      const said = match[2]!.replace(/\$?\{[^}]*\}/g, '');
      if (/\bcircles?\b/i.test(said)) hits.push(`${file}:${index + 1}: ${match[0]}`);
    }
  });
  return hits;
}

test('the check catches a printed circle and passes a variable or a comment', () => {
  assert.equal(circlesSaid('x.ts', "write('an ask is made in a circle');").length, 1);
  assert.equal(circlesSaid('x.cs', 'throw new X($"a {circle} scope needs its name.");').length, 0);
  assert.equal(circlesSaid('x.cs', '    // the circle this machine left').length, 0);
});

