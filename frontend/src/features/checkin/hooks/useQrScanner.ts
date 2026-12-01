import { useCallback, useEffect, useRef, useState } from 'react';
import { createDecoder, type DecodeFrame } from '../helpers/qrDecoder';

export type ScannerState = 'idle' | 'starting' | 'scanning' | 'denied' | 'unavailable' | 'error';

/** How often a frame is read. Fast enough to feel instant, light enough for an old phone. */
export const scanEveryMs = 200;

interface Scanner {
    videoRef: React.RefObject<HTMLVideoElement | null>;
    state: ScannerState;
    start: () => Promise<void>;
    stop: () => void;
}

/**
 * The device camera reading QR codes. It starts only when asked (the browser then asks for
 * permission), prefers the back camera, and always releases the camera on stop or unmount.
 * <paramref name="onCode"/> gets every code seen while <paramref name="paused"/> is false.
 */
export function useQrScanner(onCode: (text: string) => void, paused: boolean): Scanner {
    const videoRef = useRef<HTMLVideoElement | null>(null);
    const streamRef = useRef<MediaStream | null>(null);
    const timerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
    const onCodeRef = useRef(onCode);
    const pausedRef = useRef(paused);
    const [state, setState] = useState<ScannerState>('idle');

    useEffect(() => {
        onCodeRef.current = onCode;
        pausedRef.current = paused;
    }, [onCode, paused]);

    const stop = useCallback(() => {
        if (timerRef.current) clearTimeout(timerRef.current);
        timerRef.current = null;
        streamRef.current?.getTracks().forEach((t) => t.stop());
        streamRef.current = null;
        if (videoRef.current) videoRef.current.srcObject = null;
        setState((s) => (s === 'scanning' || s === 'starting' ? 'idle' : s));
    }, []);

    const start = useCallback(async () => {
        if (!navigator.mediaDevices?.getUserMedia) {
            setState('unavailable');
            return;
        }
        setState('starting');
        let decode: DecodeFrame;
        try {
            decode = await createDecoder();
            streamRef.current = await navigator.mediaDevices.getUserMedia({
                video: { facingMode: { ideal: 'environment' } },
                audio: false,
            });
        } catch (error) {
            const name = error instanceof DOMException ? error.name : '';
            setState(
                name === 'NotAllowedError' || name === 'SecurityError'
                    ? 'denied'
                    : name === 'NotFoundError'
                      ? 'unavailable'
                      : 'error',
            );
            return;
        }
        const video = videoRef.current;
        if (!video) {
            stop();
            return;
        }
        video.srcObject = streamRef.current;
        await video.play().catch(() => undefined);
        setState('scanning');

        const tick = async (): Promise<void> => {
            if (!streamRef.current) return;
            if (!pausedRef.current) {
                const text = await decode(video).catch(() => null);
                if (text) onCodeRef.current(text);
            }
            timerRef.current = setTimeout(() => void tick(), scanEveryMs);
        };
        void tick();
    }, [stop]);

    useEffect(() => stop, [stop]);

    return { videoRef, state, start, stop };
}
