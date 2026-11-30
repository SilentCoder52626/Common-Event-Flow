/**
 * The server's idea of "now". Deadlines such as a payment hold are decided by the server (PRD §7.4),
 * so countdowns must not trust the device clock, which may be minutes off. Every API response's
 * `Date` header updates the offset between the two clocks.
 */
let offsetMs = 0;

export const serverClock = {
    /** Records the server time from a response's Date header (whole seconds; good enough for countdowns). */
    observe(dateHeader: string | null | undefined, receivedAtMs = Date.now()): void {
        const server = dateHeader ? Date.parse(dateHeader) : Number.NaN;
        if (!Number.isNaN(server)) {
            offsetMs = server - receivedAtMs;
        }
    },

    /** Milliseconds since the epoch on the server's clock. */
    now(): number {
        return Date.now() + offsetMs;
    },

    /** For tests. */
    reset(): void {
        offsetMs = 0;
    },
};
