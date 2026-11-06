import { tokenStore } from './tokenStore';

describe('tokenStore', () => {
    afterEach(() => tokenStore.clear());

    it('stores, notifies and unsubscribes', () => {
        const listener = vi.fn();
        const unsubscribe = tokenStore.subscribe(listener);

        tokenStore.set('a');
        unsubscribe();
        tokenStore.set('b');

        expect(tokenStore.get()).toBe('b');
        expect(listener).toHaveBeenCalledTimes(1);
        expect(listener).toHaveBeenCalledWith('a');
    });

    it('never persists the token to web storage', () => {
        tokenStore.set('secret-token');
        expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain(
            'secret-token',
        );
    });
});
