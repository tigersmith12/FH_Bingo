import assert from 'node:assert/strict';
import test from 'node:test';

import { ROUTES, parseHash, routeHref } from '../src/ui/hashRoute.ts';

test('hash routes: home is the default, card is explicit, everything else falls back to home', () => {
  assert.deepEqual([...ROUTES], ['home', 'card']);
  assert.equal(parseHash('#/card'), 'card');
  assert.equal(parseHash('#card'), 'card');
  for (const hash of ['', '#', '#/', '#/home', '#home', '#/card']) {
    const expected = hash.replace(/^#/, '').replace(/^\/+|\/+$/g, '').toLowerCase() === 'card' ? 'card' : 'home';
    assert.equal(parseHash(hash), expected, hash);
  }
  for (const hash of ['', '#', '#/', '#/nope', '#/', '#/card-ish', '#/gallery']) {
    assert.equal(parseHash(hash), 'home', `hash ${hash} falls back to home`);
  }
});

test('routeHref produces the hashes parseHash understands', () => {
  assert.equal(routeHref('home'), '#/');
  assert.equal(routeHref('card'), '#/card');
  for (const route of ROUTES) assert.equal(parseHash(routeHref(route)), route);
});
