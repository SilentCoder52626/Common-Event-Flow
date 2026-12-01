import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import jsQR from 'jsqr';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { organizerEventsApi } from '~features/organizer/api/organizerEventsApi';
import { draftEvent } from '~features/organizer/testing/fixtures';
import { checkInApi } from './api/checkInApi';
import * as decoder from './helpers/qrDecoder';
import { ticketQrMatrix, ticketQrPayload } from './testing/ticketQrMatrix';
import type { CheckIn, CheckInResult } from './types';

const eventId = '0b6c1f0a-1d1e-4c51-9a01-0000000000e1';
const url = `/organizer/events/${eventId}/check-in`;

const checkIn = (overrides: Partial<CheckIn> = {}): CheckIn => ({
    id: 'ci-1',
    ticketId: 'ticket-1',
    ticketCode: 'TK-7K3M9-QX2AB',
    attendeeName: 'Asha Rai',
    admission: 'General',
    checkedInAtUtc: '2027-03-20T12:20:00Z',
    checkedInBy: 'Kiran Shrestha',
    method: 'QrScan',
    status: 'Active',
    reversedAtUtc: null,
    correctionReason: null,
    ...overrides,
});

const ticketInfo = {
    id: 'ticket-1',
    code: 'TK-7K3M9-QX2AB',
    attendeeName: 'Asha Rai',
    admission: 'General',
    bookingNumber: 'EF-7K3M-9QX2',
};

const result = (overrides: Partial<CheckInResult> = {}): CheckInResult => ({
    outcome: 'Admit',
    admitted: true,
    message: 'Checked in.',
    ticket: ticketInfo,
    checkIn: checkIn(),
    ...overrides,
});

const openDesk = async () => {
    vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(
        draftEvent({
            id: eventId,
            title: 'Kathmandu Design Sprint',
            status: 'Published',
            timeZoneId: 'Asia/Kathmandu',
        }),
    );
    vi.spyOn(checkInApi, 'summary').mockResolvedValue({ validTickets: 10, checkedIn: 3 });
    vi.spyOn(checkInApi, 'list').mockResolvedValue({
        items: [checkIn()],
        page: 1,
        pageSize: 10,
        totalCount: 1,
        totalPages: 1,
        hasNextPage: false,
    });
    const rendered = await renderApp(url, { signedIn: true });
    await screen.findByRole('heading', { level: 1, name: 'Check-in: Kathmandu Design Sprint' });
    return rendered;
};

afterEach(() => {
    tokenStore.clear();
    vi.useRealTimers();
});

describe('reading QR codes', () => {
    it('decodes a real ticket code from camera pixels with jsQR', () => {
        const scale = 6;
        const quiet = 4;
        const modules = ticketQrMatrix.length;
        const size = (modules + quiet * 2) * scale;
        const pixels = new Uint8ClampedArray(size * size * 4).fill(255);
        ticketQrMatrix.forEach((row, y) =>
            [...row].forEach((bit, x) => {
                if (bit !== '1') return;
                for (let dy = 0; dy < scale; dy++) {
                    for (let dx = 0; dx < scale; dx++) {
                        const i =
                            (((y + quiet) * scale + dy) * size + (x + quiet) * scale + dx) * 4;
                        pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
                    }
                }
            }),
        );

        const found = jsQR(pixels, size, size, { inversionAttempts: 'dontInvert' });

        expect(found?.data).toBe(ticketQrPayload);
        expect(decoder.looksLikeTicket(ticketQrPayload)).toBe(true);
        expect(decoder.looksLikeTicket('https://example.com')).toBe(false);
    });

    it('uses the browser’s own detector when it has one', async () => {
        const detect = vi.fn().mockResolvedValue([{ rawValue: ticketQrPayload }]);
        class FakeDetector {
            static getSupportedFormats = (): Promise<string[]> =>
                Promise.resolve(['qr_code', 'ean_13']);

            detect = detect;
        }
        vi.stubGlobal('BarcodeDetector', FakeDetector);

        const decode = await decoder.createDecoder();

        await expect(decode(document.createElement('video'))).resolves.toBe(ticketQrPayload);
        vi.unstubAllGlobals();
    });
});

describe('the check-in desk', () => {
    it('shows the event and the head count, ready to scan', async () => {
        await openDesk();

        expect(await screen.findByText('3 of 10 checked in')).toBeInTheDocument();
        expect(screen.getByText('Ready')).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Start scanning' })).toBeInTheDocument();
        const recent = await screen.findByRole('list', { name: 'Recent check-ins' });
        expect(recent).toHaveTextContent('Asha Rai');
    });

    it('finds a person by name and checks them in by hand', async () => {
        await openDesk();
        const search = vi.spyOn(checkInApi, 'search').mockResolvedValue([
            {
                ticketId: 'ticket-1',
                code: 'TK-7K3M9-QX2AB',
                attendeeName: 'Asha Rai',
                attendeeEmail: 'asha@example.com',
                admission: 'General',
                bookingNumber: 'EF-7K3M-9QX2',
                status: 'Valid',
                checkedInAtUtc: null,
            },
            {
                ticketId: 'ticket-2',
                code: 'TK-22ABC-DEF34',
                attendeeName: 'Asha Gurung',
                attendeeEmail: 'gurung@example.com',
                admission: 'VIP',
                bookingNumber: 'EF-2222-3333',
                status: 'Void',
                checkedInAtUtc: null,
            },
        ]);
        const post = vi
            .spyOn(checkInApi, 'checkIn')
            .mockResolvedValue(result({ checkIn: checkIn({ method: 'Manual' }) }));

        await userEvent.type(
            screen.getByRole('textbox', { name: 'Name, email, ticket code or booking number' }),
            'Asha',
        );
        await userEvent.click(screen.getByRole('button', { name: 'Find' }));
        const matches = await screen.findByRole('list', { name: 'Matching tickets' });
        expect(search).toHaveBeenCalledWith(eventId, 'Asha');
        expect(within(matches).getByText('Cancelled')).toBeInTheDocument();
        await userEvent.click(
            within(matches).getByRole('button', {
                name: 'Check in Asha Rai, ticket TK-7K3M9-QX2AB',
            }),
        );

        expect(post).toHaveBeenCalledWith(eventId, { code: 'TK-7K3M9-QX2AB' });
        expect(await screen.findByText('Checked in')).toBeInTheDocument();
        expect(screen.getByText('Asha Rai, General')).toBeInTheDocument();
    });

    it('makes a refusal unmistakable and says when an earlier check-in happened', async () => {
        await openDesk();
        vi.spyOn(checkInApi, 'search').mockResolvedValue([
            {
                ticketId: 'ticket-1',
                code: 'TK-7K3M9-QX2AB',
                attendeeName: 'Asha Rai',
                attendeeEmail: 'asha@example.com',
                admission: 'General',
                bookingNumber: 'EF-7K3M-9QX2',
                status: 'Valid',
                checkedInAtUtc: null,
            },
        ]);
        const post = vi
            .spyOn(checkInApi, 'checkIn')
            .mockResolvedValueOnce(
                result({
                    outcome: 'AlreadyCheckedIn',
                    admitted: false,
                    message: 'Already checked in.',
                }),
            )
            .mockResolvedValueOnce(
                result({
                    outcome: 'TicketVoid',
                    admitted: false,
                    message: 'This ticket was cancelled.',
                    checkIn: null,
                }),
            );
        const vibrate = vi.fn();
        Object.defineProperty(navigator, 'vibrate', { value: vibrate, configurable: true });

        await userEvent.type(screen.getByRole('textbox', { name: /Name, email/ }), 'Asha');
        await userEvent.click(screen.getByRole('button', { name: 'Find' }));
        await userEvent.click(await screen.findByRole('button', { name: /Check in Asha Rai/ }));

        const already = await screen.findByRole('alert');
        expect(already).toHaveTextContent('Already checked in');
        expect(already).toHaveTextContent(/Checked in at \d{1,2}:\d{2}.* by Kiran Shrestha\./);

        await userEvent.click(screen.getByRole('button', { name: /Check in Asha Rai/ }));
        await waitFor(() =>
            expect(screen.getByRole('alert')).toHaveTextContent('Ticket cancelled'),
        );
        expect(screen.getByRole('alert')).toHaveTextContent('This ticket was cancelled.');
        expect(post).toHaveBeenCalledTimes(2);
        expect(vibrate).toHaveBeenCalledTimes(2);
    });

    it('acts once on a code held in front of the camera', async () => {
        const play = vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue(undefined);
        const stopTrack = vi.fn();
        Object.defineProperty(navigator, 'mediaDevices', {
            configurable: true,
            value: {
                getUserMedia: vi.fn().mockResolvedValue({ getTracks: () => [{ stop: stopTrack }] }),
            },
        });
        // Every frame shows the same ticket.
        vi.spyOn(decoder, 'createDecoder').mockResolvedValue(() =>
            Promise.resolve(ticketQrPayload),
        );
        await openDesk();
        const post = vi.spyOn(checkInApi, 'checkIn').mockResolvedValue(result());

        await userEvent.click(screen.getByRole('button', { name: 'Start scanning' }));
        expect(await screen.findByText('Checked in')).toBeInTheDocument();
        await act(() => new Promise((resolve) => setTimeout(resolve, 1_000))); // five more frames

        expect(post).toHaveBeenCalledTimes(1);
        expect(post).toHaveBeenCalledWith(eventId, { qr: ticketQrPayload });
        await userEvent.click(screen.getByRole('button', { name: 'Stop camera' }));
        expect(stopTrack).toHaveBeenCalled();
        expect(play).toHaveBeenCalled();
    });

    it('explains a blocked camera and keeps checking in by hand available', async () => {
        Object.defineProperty(navigator, 'mediaDevices', {
            configurable: true,
            value: {
                getUserMedia: vi.fn().mockRejectedValue(new DOMException('No', 'NotAllowedError')),
            },
        });
        await openDesk();

        await userEvent.click(screen.getByRole('button', { name: 'Start scanning' }));

        expect(await screen.findByText(/Camera access was blocked/)).toBeInTheDocument();
        expect(screen.getByRole('textbox', { name: /Name, email/ })).toBeEnabled();
    });

    it('undoes a mistaken check-in with a reason', async () => {
        await openDesk();
        const reverse = vi
            .spyOn(checkInApi, 'reverse')
            .mockResolvedValue(checkIn({ status: 'Reversed', correctionReason: 'Wrong phone.' }));

        await userEvent.click(
            await screen.findByRole('button', { name: 'Undo check-in of Asha Rai' }),
        );
        const dialog = await screen.findByRole('dialog', { name: 'Undo check-in?' });
        const confirm = within(dialog).getByRole('button', { name: 'Undo check-in' });
        expect(confirm).toBeDisabled();
        await userEvent.type(
            within(dialog).getByRole('textbox', { name: /Reason/ }),
            'Wrong phone.',
        );
        await userEvent.click(confirm);

        expect(reverse).toHaveBeenCalledWith(eventId, 'ci-1', 'Wrong phone.');
        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    });
});
