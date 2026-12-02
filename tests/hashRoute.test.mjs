import assert from 'node:assert/strict';
import test from 'node:test';

import { ROUTES, parseHash, routeHref } from '../src/ui/hashRoute.ts';

test('hash routes: home is the default, gallery is explicit, everything else falls back to home', () => {
  assert.deepEqual([...ROUTES], ['home', 'card', 'gallery']);
  assert.equal(parseHash('#/card'), 'card');
  assert.equal(parseHash('#card'), 'card');
  for (const hash of ['', '#', '#/', '#/home', '#home', '#/gallery?x=1', '#GALLERY', '#/Gallery/', '#gallery/', '#/gallery/']) {
    const expected = /gallery/i.test(hash) ? 'gallery' : 'home';
    assert.equal(parseHash(hash), expected, hash);
  }
  for (const hash of ['', '#', '#/', '#/nope', '#/', '#/gallery-ish']) {
    if (hash === '#/gallery-ish') assert.equal(parseHash(hash), 'home', 'only the exact segment counts');
  }
  assert.equal(parseHash('#/gallery&x'), 'gallery');
});

test('routeHref produces the hashes parseHash understands', () => {
  assert.equal(routeHref('home'), '#/');
  assert.equal(routeHref('gallery'), '#/gallery');
  for (const route of ROUTES) assert.equal(parseHash(routeHref(route)), route);
});
