import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { renderWithProviders } from '@/test/renderWithProviders';
import { systemApi } from '~features/system';
import { HomePage } from './HomePage';

describe('HomePage', () => {
    it('shows the API as connected when ping succeeds', async () => {
        vi.spyOn(systemApi, 'ping').mockResolvedValue({
            status: 'ok',
            serverTimeUtc: '2026-11-05T10:00:00Z',
        });

        renderWithProviders(<HomePage />);

        expect(await screen.findByText('API connected')).toBeInTheDocument();
        expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/find events/i);
    });

    it('shows the error with its trace id and recovers on retry', async () => {
        const ping = vi
            .spyOn(systemApi, 'ping')
            .mockRejectedValueOnce(
                new ApiError({
                    message: 'Cannot reach the server.',
                    status: 0,
                    code: 'NETWORK_ERROR',
                    traceId: 'abc123',
                }),
            )
            .mockResolvedValue({ status: 'ok', serverTimeUtc: '2026-11-05T10:00:00Z' });
        vi.spyOn(console, 'error').mockImplementation(() => undefined); // React logs caught errors

        renderWithProviders(<HomePage />);

        expect(await screen.findByText(/cannot reach the server/i)).toHaveTextContent('abc123');
        await userEvent.click(screen.getByRole('button', { name: /try again/i }));
        expect(await screen.findByText('API connected')).toBeInTheDocument();
        expect(ping).toHaveBeenCalledTimes(2);
    });
});
