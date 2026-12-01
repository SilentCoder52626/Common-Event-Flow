import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { bookingsApi } from '~features/bookings/api/bookingsApi';
import { bookingDetail } from '~features/bookings/testing/fixtures';
import { ticketsApi } from './api/ticketsApi';
import { qrDataUrl, ticket, ticketDetail } from './testing/fixtures';

afterEach(() => {
    tokenStore.clear();
});

describe('tickets on the booking page', () => {
    it('lists one ticket per attendee with a way to show each', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(bookingDetail());
        vi.spyOn(ticketsApi, 'listForBooking').mockResolvedValue([
            ticket(),
            ticket({
                id: 'ticket-2',
                code: 'TK-22ABC-DEF34',
                attendeeId: 'a-2',
                attendeeName: 'Bikash Thapa',
            }),
        ]);
        await renderApp('/bookings/booking-1', { signedIn: true });

        const list = await screen.findByRole('list', { name: 'Tickets' });
        const items = within(list).getAllByRole('listitem');
        expect(items).toHaveLength(2);
        expect(items[0]).toHaveTextContent('Asha Rai');
        expect(items[0]).toHaveTextContent('General, ticket TK-7K3M9-QX2AB');
        expect(
            within(list).getByRole('link', { name: 'Show ticket TK-22ABC-DEF34 for Bikash Thapa' }),
        ).toHaveAttribute('href', '/tickets/TK-22ABC-DEF34');
    });

    it('does not ask for tickets before the booking is confirmed', async () => {
        vi.spyOn(bookingsApi, 'get').mockResolvedValue(
            bookingDetail({ status: 'Cancelled' }, { cancelledAtUtc: '2027-03-02T04:00:00Z' }),
        );
        const list = vi.spyOn(ticketsApi, 'listForBooking');
        await renderApp('/bookings/booking-1', { signedIn: true });

        expect(await screen.findByText(/This booking was cancelled/)).toBeInTheDocument();
        expect(screen.queryByRole('heading', { name: 'Tickets' })).not.toBeInTheDocument();
        expect(list).not.toHaveBeenCalled();
    });
});

describe('the ticket page', () => {
    it('shows the event, who it admits and the QR code, ready to download or print', async () => {
        vi.spyOn(ticketsApi, 'get').mockResolvedValue(ticketDetail());
        const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
        await renderApp('/tickets/TK-7K3M9-QX2AB', { signedIn: true });

        const card = await screen.findByRole('article', { name: 'Ticket TK-7K3M9-QX2AB' });
        expect(within(card).getByRole('heading', { level: 1 })).toHaveTextContent(
            'Kathmandu Design Sprint',
        );
        expect(card).toHaveTextContent('Hotel Annapurna, Durbar Marg, Kathmandu');
        expect(card).toHaveTextContent('AttendeeAsha Rai');
        expect(card).toHaveTextContent('AdmitsGeneral');
        expect(
            within(card).getByRole('img', { name: 'QR code for ticket TK-7K3M9-QX2AB' }),
        ).toHaveAttribute('src', qrDataUrl);

        const download = screen.getByRole('link', { name: 'Download QR code' });
        expect(download).toHaveAttribute('href', qrDataUrl);
        expect(download).toHaveAttribute('download', 'ticket-TK-7K3M9-QX2AB.png');
        await userEvent.click(screen.getByRole('button', { name: 'Print ticket' }));
        expect(print).toHaveBeenCalledOnce();
        expect(screen.getByRole('link', { name: 'Booking EF-7K3M-9QX2' })).toHaveAttribute(
            'href',
            '/bookings/booking-1',
        );
    });

    it('shows a cancelled ticket without a QR code', async () => {
        vi.spyOn(ticketsApi, 'get').mockResolvedValue(
            ticketDetail({ status: 'Void', voidedAtUtc: '2027-03-02T04:00:00Z' }),
        );
        await renderApp('/tickets/TK-7K3M9-QX2AB', { signedIn: true });

        expect(await screen.findByText(/This ticket was cancelled on/)).toHaveTextContent(
            'no longer admits anyone',
        );
        expect(screen.queryByRole('img')).not.toBeInTheDocument();
        expect(screen.queryByRole('link', { name: 'Download QR code' })).not.toBeInTheDocument();
        expect(screen.getByText('TK-7K3M9-QX2AB')).toBeInTheDocument();
    });

    it('says so when the ticket cannot be found', async () => {
        vi.spyOn(ticketsApi, 'get').mockRejectedValue(
            new ApiError({ status: 404, code: 'NOT_FOUND', message: 'Ticket not found.' }),
        );
        await renderApp('/tickets/TK-22222-22222', { signedIn: true });

        await waitFor(() =>
            expect(screen.getByText('Could not load this ticket.')).toBeInTheDocument(),
        );
    });
});
