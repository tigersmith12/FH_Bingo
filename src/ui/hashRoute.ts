/**
 * Hash routing: the only kind that works from a GitHub Pages project subpath
 * (and from any folder) without server configuration. `#/` is the home view.
 * Plain <a href="#/…"> links navigate; this module only maps the hash to a
 * route name.
 */

export type Route = 'home' | 'card' | 'gallery';

export const ROUTES: readonly Route[] = ['home', 'card', 'gallery'];

export function routeHref(route: Route): string {
  return route === 'home' ? '#/' : `#/${route}`;
}

export function parseHash(hash: string): Route {
  const path = hash.replace(/^#/, '').split(/[?&]/)[0]?.replace(/^\/+|\/+$/g, '').toLowerCase() ?? '';
  if (path === 'card') return 'card';
  if (path === 'gallery') return 'gallery';
  return 'home';
}
