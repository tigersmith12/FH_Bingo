import { useCallback, useEffect, useState } from 'react';
import { parseHash, type Route } from './hashRoute.ts';

/** Current route from the URL hash, re-read on every hashchange. */
export function useHashRoute(): Route {
  const read = useCallback((): Route => parseHash(typeof location === 'undefined' ? '' : location.hash), []);
  const [route, setRoute] = useState<Route>(read);

  useEffect(() => {
    const onChange = (): void => setRoute(read());
    window.addEventListener('hashchange', onChange);
    return () => window.removeEventListener('hashchange', onChange);
  }, [read]);

  return route;
}
