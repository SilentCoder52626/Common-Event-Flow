/**
 * Holds the short-lived access token in memory only (never localStorage), so a script injected
 * into the page cannot read a stored token later. The refresh token is managed by the backend
 * (decided in Phase 1.2), so a page reload restores the session through a refresh call.
 */
type Listener = (token: string | null) => void;

let accessToken: string | null = null;
const listeners = new Set<Listener>();

export const tokenStore = {
    get(): string | null {
        return accessToken;
    },

    set(token: string | null): void {
        accessToken = token;
        listeners.forEach((listener) => listener(token));
    },

    clear(): void {
        tokenStore.set(null);
    },

    /** Returns an unsubscribe function. */
    subscribe(listener: Listener): () => void {
        listeners.add(listener);
        return () => listeners.delete(listener);
    },
};
