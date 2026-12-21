import { useEffect } from 'react';

/** Names the browser's tab after what is on screen, and gives the old name back afterwards. */
export function usePageTitle(name: string | null | undefined): void {
  useEffect(() => {
    if (!name) return;
    const before = document.title;
    document.title = `${name} · LANDAS`;
    return () => {
      document.title = before;
    };
  }, [name]);
}
