/** Mirrored from the backend (ImageRules); the server checks the actual file content too. */
export const ImageLimits = {
    maxBytes: 5 * 1024 * 1024,
    minWidth: 320,
    minHeight: 180,
    maxSide: 8000,
    maxGallery: 10,
    types: ['image/jpeg', 'image/png', 'image/webp'],
    accept: 'image/jpeg,image/png,image/webp',
} as const;

/** A quick check before uploading, so obvious mistakes do not cost an upload. */
export function imageProblem(file: File): string | null {
    if (!(ImageLimits.types as readonly string[]).includes(file.type)) {
        return 'Choose a JPEG, PNG or WebP image.';
    }
    if (file.size > ImageLimits.maxBytes) {
        return `This image is ${(file.size / 1024 / 1024).toFixed(1)} MB; the limit is 5 MB.`;
    }
    return null;
}
