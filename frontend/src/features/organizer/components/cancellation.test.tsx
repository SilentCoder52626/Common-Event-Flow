import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import {
    cancellationApi,
    organizerEventsApi,
    type CancellationProgress,
} from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { draftEvent, organizerProfile, technology } from '../testing/fixtures';

const progress = (overrides: Partial<CancellationProgress> = {}): CancellationProgress => ({
    eventCancelled: true,
    bookingsRemaining: 0,
    bookingsCancelled: 0,
    refundsInProgress: 0,
    refundsSucceeded: 0,
    refundsFailed: 0,
    refunded: [],
    needsAttention: 0,
    ...overrides,
});

const open = async (status: 'Published' | 'Cancelled', p?: CancellationProgress) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
    vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(
        draftEvent({
            status,
            cancellationReason: status === 'Cancelled' ? 'The venue flooded overnight.' : null,
        }),
    );
    const call = vi
        .spyOn(cancellationApi, 'progress')
        .mockResolvedValue(p ?? progress({ eventCancelled: false }));
    await renderApp('/organizer/events/event-new', { signedIn: true });
    return call;
};

afterEach(() => tokenStore.clear());

describe('cancelling an event', () => {
    it('says plainly what happens to bookings and payments before confirming', async () => {
        await open('Published');

        await userEvent.click(await screen.findByRole('button', { name: 'Cancel event' }));
        const dialog = await screen.findByRole('dialog', { name: 'Cancel this event?' });

        expect(dialog).toHaveTextContent('every booking is cancelled and its tickets stop working');
        expect(dialog).toHaveTextContent('anything paid is refunded in full, whatever the event');
        expect(dialog).toHaveTextContent('second email when their refund is done');
    });

    it('shows the bookings still being cancelled', async () => {
        await open(
            'Cancelled',
            progress({
                bookingsRemaining: 30,
                bookingsCancelled: 90,
                refundsInProgress: 4,
                refundsSucceeded: 10,
                refunded: [{ currencyCode: 'NPR', amount: 5000 }],
            }),
        );

        const panel = await screen.findByRole('region', { name: 'Bookings and refunds' });
        expect(within(panel).getByRole('status')).toHaveTextContent(
            'Cancelling bookings: 90 of 120 done.',
        );
        expect(
            within(panel).getByRole('progressbar', { name: 'Bookings cancelled' }),
        ).toHaveAttribute('aria-valuenow', '75');
        expect(panel).toHaveTextContent(/Refunds: 10 done \(NPR\s5,000\.00\), 4 in progress\./);
    });

    it('sums up when everything is done, and flags what needs a person', async () => {
        await open(
            'Cancelled',
            progress({
                bookingsCancelled: 12,
                refundsSucceeded: 5,
                refundsFailed: 1,
                refunded: [{ currencyCode: 'NPR', amount: 2500 }],
                needsAttention: 2,
            }),
        );

        const panel = await screen.findByRole('region', { name: 'Bookings and refunds' });
        expect(within(panel).getByRole('status')).toHaveTextContent(
            /All 12 bookings are cancelled and NPR\s2,500\.00 has been refunded\./,
        );
        expect(panel).toHaveTextContent('1 failed');
        expect(within(panel).getByRole('alert')).toHaveTextContent(
            '2 payments need a person to settle',
        );
    });

    it('is quiet when there was nothing to cancel, and absent for a live event', async () => {
        await open('Cancelled', progress());
        expect(await screen.findByText('There were no bookings to cancel.')).toBeInTheDocument();
    });

    it('is not shown for a live event', async () => {
        const call = await open('Published');

        await screen.findByRole('button', { name: 'Cancel event' });
        expect(
            screen.queryByRole('region', { name: 'Bookings and refunds' }),
        ).not.toBeInTheDocument();
        expect(call).not.toHaveBeenCalled();
    });
});
