import { describeDevice } from '~features/account/helpers/describeDevice';
import { newPasswordSchema, passwordRules } from './passwordPolicy';
import { safeRedirect } from './safeRedirect';

describe('safeRedirect', () => {
    it.each(['/account', '/events/abc?tab=tickets', '/'])('keeps same-site path %s', (path) => {
        expect(safeRedirect(path)).toBe(path);
    });

    it.each([
        'https://evil.example',
        '//evil.example/path',
        '/\\evil.example',
        'javascript:alert(1)',
        'account',
        undefined,
        42,
    ])('refuses %s (open redirect)', (target) => {
        expect(safeRedirect(target)).toBe('/');
    });

    it('never loops back into sign-in pages', () => {
        expect(safeRedirect('/login?redirect=/account')).toBe('/');
        expect(safeRedirect('/register')).toBe('/');
    });
});

describe('password policy (mirrors the server)', () => {
    it.each([
        ['Kathmandu2026', true],
        ['Short1A', false],
        ['alllowercase123', false],
        ['ALLUPPERCASE123', false],
        ['NoDigitsAtAllHere', false],
        ['Aa1Aa1Aa1Aa1', false],
    ])('%s -> %s', (password, valid) => {
        expect(newPasswordSchema.safeParse(password).success).toBe(valid);
    });

    it('lists the same rules the checklist shows', () => {
        expect(passwordRules.map((r) => r.id)).toEqual([
            'length',
            'upper',
            'lower',
            'digit',
            'unique',
        ]);
    });
});

describe('describeDevice', () => {
    it.each([
        [
            'Mozilla/5.0 (Macintosh; Intel Mac OS X 14_5) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0 Safari/537.36',
            'Chrome on macOS',
        ],
        [
            'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1',
            'Safari on iOS',
        ],
        [
            'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0 Safari/537.36 Edg/141.0',
            'Edge on Windows',
        ],
        [
            'Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0',
            'Firefox on Linux',
        ],
        ['curl/8.7.1', 'curl/8.7.1'],
        [null, 'Unknown device'],
    ])('%s -> %s', (ua, expected) => {
        expect(describeDevice(ua)).toBe(expected);
    });
});
