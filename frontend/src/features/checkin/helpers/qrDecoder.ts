/** Reads a QR code from the current video frame; null when there is none. */
export type DecodeFrame = (video: HTMLVideoElement) => Promise<string | null>;

interface DetectedBarcode {
    rawValue: string;
}

interface BarcodeDetectorLike {
    detect(source: HTMLVideoElement): Promise<DetectedBarcode[]>;
}

interface BarcodeDetectorConstructor {
    new (options: { formats: string[] }): BarcodeDetectorLike;
    getSupportedFormats(): Promise<string[]>;
}

/** Frames are scaled down to this width before decoding in JavaScript: plenty for a QR code, much faster. */
const maxDecodeWidth = 640;

/**
 * The browser's own detector where it has one (Chrome, Edge, Android), else jsQR, loaded only then
 * (Safari, Firefox). Both see what the camera sees; neither sends images anywhere.
 */
export async function createDecoder(): Promise<DecodeFrame> {
    const Native = (globalThis as { BarcodeDetector?: BarcodeDetectorConstructor }).BarcodeDetector;
    if (Native) {
        try {
            if ((await Native.getSupportedFormats()).includes('qr_code')) {
                const detector = new Native({ formats: ['qr_code'] });
                return async (video) => (await detector.detect(video))[0]?.rawValue ?? null;
            }
        } catch {
            // Fall through to jsQR.
        }
    }

    const { default: jsQR } = await import('jsqr');
    const canvas = document.createElement('canvas');
    const context = canvas.getContext('2d', { willReadFrequently: true });
    return (video) => {
        if (!context || video.videoWidth === 0) return Promise.resolve(null);
        const scale = Math.min(1, maxDecodeWidth / video.videoWidth);
        canvas.width = Math.round(video.videoWidth * scale);
        canvas.height = Math.round(video.videoHeight * scale);
        context.drawImage(video, 0, 0, canvas.width, canvas.height);
        const image = context.getImageData(0, 0, canvas.width, canvas.height);
        return Promise.resolve(
            jsQR(image.data, image.width, image.height, { inversionAttempts: 'dontInvert' })
                ?.data ?? null,
        );
    };
}

/** True when the scanned text looks like one of our tickets (the server decides the rest). */
export const looksLikeTicket = (text: string): boolean =>
    /^EFT1\.[A-Za-z0-9_-]{43}$/.test(text.trim());
