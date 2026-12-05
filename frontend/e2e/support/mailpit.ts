/** Reads the emails the API sent, through Mailpit's HTTP API. */
const mailpit = process.env.E2E_MAILPIT_URL ?? 'http://localhost:8025';

interface Summary {
    ID: string;
    Subject: string;
}

const sleep = (ms: number): Promise<void> => new Promise((r) => setTimeout(r, ms));

/** The newest email to `to` whose subject matches, waiting for the outbox to send it. */
export async function emailTo(
    to: string,
    subject: RegExp,
): Promise<{ subject: string; text: string }> {
    for (let i = 0; i < 60; i++) {
        const search = await fetch(
            `${mailpit}/api/v1/search?query=${encodeURIComponent(`to:"${to}"`)}`,
        );
        const { messages } = (await search.json()) as { messages: Summary[] };
        const match = messages.find((m) => subject.test(m.Subject));
        if (match) {
            const message = (await (
                await fetch(`${mailpit}/api/v1/message/${match.ID}`)
            ).json()) as { Text: string };
            return { subject: match.Subject, text: message.Text };
        }
        await sleep(500);
    }
    throw new Error(`No email to ${to} matching ${subject} within 30 seconds.`);
}

/** The first link in an email that starts with `prefix`. */
export function linkIn(text: string, prefix: string): string {
    const escaped = prefix.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    const match = new RegExp(`${escaped}[^\\s)>\\]]+`).exec(text);
    if (!match) throw new Error(`No link starting with ${prefix} in the email.`);
    return match[0];
}
