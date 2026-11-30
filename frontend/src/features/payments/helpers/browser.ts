/**
 * Leaving the app for a payment page. Kept in one place so tests can replace it: jsdom cannot
 * navigate away or submit forms.
 */
export const browser = {
    /** Full-page navigation (a provider's page, or back from the test gateway). */
    assign(url: string): void {
        window.location.assign(url);
    },

    /** Posts fields to a URL as a regular form, as providers like eSewa require. */
    postForm(url: string, fields: Record<string, string>): void {
        const form = document.createElement('form');
        form.method = 'POST';
        form.action = url;
        form.style.display = 'none';
        for (const [name, value] of Object.entries(fields)) {
            const input = document.createElement('input');
            input.type = 'hidden';
            input.name = name;
            input.value = value;
            form.appendChild(input);
        }
        document.body.appendChild(form);
        form.submit();
    },
};
