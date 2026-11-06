/**
 * Where to go after signing in. Only same-site paths are allowed, so a crafted link such as
 * /login?redirect=https://evil.example cannot send users to another site (open redirect).
 */
export function safeRedirect(target: unknown, fallback = '/'): string {
    if (
        typeof target !== 'string' ||
        !target.startsWith('/') ||
        target.startsWith('//') ||
        target.startsWith('/\\')
    ) {
        return fallback;
    }
    // Never bounce back into the auth pages themselves.
    if (/^\/(login|register)(\/|\?|$)/.test(target)) {
        return fallback;
    }
    return target;
}
