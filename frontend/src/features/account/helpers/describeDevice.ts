/**
 * A short, human label for a session's user agent, e.g. "Chrome on macOS". Only for display;
 * user agents are easy to fake and never used for security decisions.
 */
export function describeDevice(userAgent: string | null | undefined): string {
    if (!userAgent) {
        return 'Unknown device';
    }

    const browser = /Edg\//.test(userAgent)
        ? 'Edge'
        : /OPR\//.test(userAgent)
          ? 'Opera'
          : /Firefox\//.test(userAgent)
            ? 'Firefox'
            : /Chrome\//.test(userAgent)
              ? 'Chrome'
              : /Safari\//.test(userAgent)
                ? 'Safari'
                : null;

    const os = /iPhone|iPad|iPod/.test(userAgent)
        ? 'iOS'
        : /Android/.test(userAgent)
          ? 'Android'
          : /Windows/.test(userAgent)
            ? 'Windows'
            : /Mac OS X|Macintosh/.test(userAgent)
              ? 'macOS'
              : /Linux/.test(userAgent)
                ? 'Linux'
                : null;

    if (browser && os) {
        return `${browser} on ${os}`;
    }
    return browser ?? os ?? userAgent.slice(0, 40);
}
