/** Hands a downloaded file to the browser's save. Kept apart so tests can replace it. */
export const fileSaver = {
    save(blob: Blob, fileName: string): void {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        // Give the download a moment to start before the URL is released.
        setTimeout(() => URL.revokeObjectURL(url), 30_000);
    },
};
