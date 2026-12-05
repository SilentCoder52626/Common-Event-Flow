import { useEffect } from 'react';

export const appName = 'CommonEventFlow';

/**
 * Titles every page after its main heading, e.g. "Kathmandu Design Sprint | CommonEventFlow"
 * (WCAG 2.4.2): the tab, the history and screen readers then say which page this is. It follows
 * the heading as it changes, so pages whose heading arrives with their data are titled too.
 */
export function useTitleFromHeading(containerId: string): void {
    useEffect(() => {
        const container = document.getElementById(containerId);
        if (!container) return undefined;
        const update = (): void => {
            const heading = container.querySelector('h1')?.textContent?.replace(/\s+/g, ' ').trim();
            const title = heading ? `${heading} | ${appName}` : appName;
            if (document.title !== title) document.title = title;
        };
        update();
        const observer = new MutationObserver(update);
        observer.observe(container, { childList: true, subtree: true, characterData: true });
        return () => observer.disconnect();
    }, [containerId]);
}
