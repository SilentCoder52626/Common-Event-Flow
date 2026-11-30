import { useEffect, useState } from 'react';
import { serverClock } from '@/lib/serverClock';

export interface Countdown {
    /** Milliseconds left on the server's clock (0 once over). */
    msLeft: number;
    /** "14:05", or "1:02:09" when an hour or more is left. */
    label: string;
    expired: boolean;
}

const format = (ms: number): string => {
    const total = Math.ceil(ms / 1000);
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = total % 60;
    const pad = (n: number): string => String(n).padStart(2, '0');
    return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${m}:${pad(s)}`;
};

const left = (targetUtc: string | null): number =>
    targetUtc ? Math.max(0, Date.parse(targetUtc) - serverClock.now()) : 0;

/** Time left until `targetUtc` by the server's clock, updated every second. */
export function useCountdown(targetUtc: string | null): Countdown {
    const [msLeft, setMsLeft] = useState(() => left(targetUtc));

    useEffect(() => {
        const tick = (): void => setMsLeft(left(targetUtc));
        tick();
        if (!targetUtc) return undefined;
        const timer = window.setInterval(tick, 1000);
        return () => window.clearInterval(timer);
    }, [targetUtc]);

    return { msLeft, label: format(msLeft), expired: msLeft <= 0 };
}
