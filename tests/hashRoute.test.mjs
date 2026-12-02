import assert from 'node:assert/strict';
import test from 'node:test';

import { ROUTES, parseHash, routeHref } from '../src/ui/hashRoute.ts';

test('hash routes: home is the default, card and gallery are explicit, everything else falls back to home', () => {
  assert.deepEqual([...ROUTES], ['home', 'card', 'gallery']);
  assert.equal(parseHash('#/card'), 'card');
  assert.equal(parseHash('#card'), 'card');
  assert.equal(parseHash('#/gallery'), 'gallery');
  for (const hash of ['', '#', '#/', '#/home', '#home', '#/card', '#/gallery']) {
    const expected = hash.replace(/^#/, '').replace(/^\/+|\/+$/g, '').toLowerCase();
    assert.equal(parseHash(hash), expected === 'card' ? 'card' : expected === 'gallery' ? 'gallery' : 'home', hash);
  }
  for (const hash of ['', '#', '#/', '#/nope', '#/', '#/card-ish']) {
    assert.equal(parseHash(hash), 'home', `hash ${hash} falls back to home`);
  }
});

test('routeHref produces the hashes parseHash understands', () => {
  assert.equal(routeHref('home'), '#/');
  assert.equal(routeHref('card'), '#/card');
  assert.equal(routeHref('gallery'), '#/gallery');
  for (const route of ROUTES) assert.equal(parseHash(routeHref(route)), route);
});
