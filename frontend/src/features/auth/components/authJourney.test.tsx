import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp, session, testUser } from '@/test/renderApp';
import { accountApi } from '~features/account/api/accountApi';
import { authApi } from '../api/authApi';

const profile = {
    id: testUser.id,
    email: testUser.email,
    emailConfirmed: true,
    name: testUser.name,
    phoneNumber: null,
    roles: [],
    createdAtUtc: '2026-11-01T10:00:00Z',
};

const sessions = [
    {
        id: 'session-1',
        createdAtUtc: '2026-11-06T09:00:00Z',
        lastUsedAtUtc: '2026-11-06T10:00:00Z',
        expiresAtUtc: '2026-12-06T09:00:00Z',
        userAgent: 'Mozilla/5.0 (Macintosh) Chrome/141.0 Safari/537.36',
        ipAddress: '203.0.113.7',
        isCurrent: true,
    },
    {
        id: 'session-2',
        createdAtUtc: '2026-11-05T09:00:00Z',
        lastUsedAtUtc: '2026-11-05T21:00:00Z',
        expiresAtUtc: '2026-12-05T09:00:00Z',
        userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Safari/604.1',
        ipAddress: '198.51.100.2',
        isCurrent: false,
    },
];

const mockAccount = (): void => {
    vi.spyOn(accountApi, 'getProfile').mockResolvedValue(profile);
    vi.spyOn(accountApi, 'listSessions').mockResolvedValue(sessions);
};

afterEach(() => tokenStore.clear());

describe('route guard', () => {
    it('sends visitors to sign in and remembers where they were going', async () => {
        const { router } = await renderApp('/account');

        expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
        expect(router.state.location.pathname).toBe('/login');
        expect(router.state.location.search).toEqual({ redirect: '/account' });
    });

    it('lets a returning user straight in through the silent sign-in', async () => {
        mockAccount();

        await renderApp('/account', { signedIn: true });

        expect(await screen.findByRole('heading', { name: 'Your account' })).toBeInTheDocument();
        expect(tokenStore.get()).toBe('access-token-1');
    });
});

describe('sign in', () => {
    it('signs in, stores the access token in memory and continues to the original page', async () => {
        mockAccount();
        const login = vi.spyOn(authApi, 'login').mockResolvedValue(session());
        const { router } = await renderApp('/login?redirect=%2Faccount');

        await userEvent.type(await screen.findByLabelText(/email/i), 'asha@example.com');
        await userEvent.type(screen.getByLabelText(/^password/i), 'Kathmandu2026');
        await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

        expect(await screen.findByRole('heading', { name: 'Your account' })).toBeInTheDocument();
        expect(login).toHaveBeenCalledWith({
            email: 'asha@example.com',
            password: 'Kathmandu2026',
        });
        expect(router.state.location.pathname).toBe('/account');
        expect(tokenStore.get()).toBe('access-token-1');
        expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain(
            'access-token-1',
        );
    });

    it('shows the server message for wrong credentials', async () => {
        vi.spyOn(authApi, 'login').mockRejectedValue(
            new ApiError({
                status: 401,
                code: 'INVALID_CREDENTIALS',
                message: 'Email or password is incorrect.',
                traceId: 't-1',
            }),
        );
        await renderApp('/login');

        await userEvent.type(await screen.findByLabelText(/email/i), 'asha@example.com');
        await userEvent.type(screen.getByLabelText(/^password/i), 'wrong');
        await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

        const alert = await screen.findByRole('alert');
        expect(alert).toHaveTextContent('Email or password is incorrect.');
        expect(alert).toHaveTextContent('t-1');
    });

    it('offers a new confirmation link when the email is not confirmed', async () => {
        vi.spyOn(authApi, 'login').mockRejectedValue(
            new ApiError({
                status: 403,
                code: 'EMAIL_NOT_CONFIRMED',
                message: 'Confirm your email address before signing in.',
            }),
        );
        const resend = vi
            .spyOn(authApi, 'resendVerification')
            .mockResolvedValue({ message: 'Check your inbox.' });
        await renderApp('/login');

        await userEvent.type(await screen.findByLabelText(/email/i), 'asha@example.com');
        await userEvent.type(screen.getByLabelText(/^password/i), 'Kathmandu2026');
        await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
        await userEvent.click(await screen.findByRole('button', { name: 'Send a new link' }));

        expect(resend).toHaveBeenCalledWith('asha@example.com');
    });

    it('validates the form before calling the server', async () => {
        const login = vi.spyOn(authApi, 'login');
        await renderApp('/login');

        await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }));

        expect(await screen.findByText('Enter a valid email address')).toBeInTheDocument();
        expect(login).not.toHaveBeenCalled();
    });

    it('sends signed-in users away from the sign-in page', async () => {
        const { router } = await renderApp('/login', { signedIn: true });

        await waitFor(() => expect(router.state.location.pathname).toBe('/'));
    });
});

describe('register', () => {
    const fill = async (password = 'Kathmandu2026'): Promise<void> => {
        await userEvent.type(await screen.findByLabelText(/full name/i), 'Asha Rai');
        await userEvent.type(screen.getByLabelText(/email/i), 'asha@example.com');
        await userEvent.type(screen.getByLabelText(/^password/i, { selector: 'input' }), password);
    };

    it('shows the password rules live and blocks weak passwords', async () => {
        const register = vi.spyOn(authApi, 'register');
        await renderApp('/register');

        await fill('short');
        const rules = screen.getByRole('list', { name: 'Password requirements' });
        expect(within(rules).getByText(/At least 10 characters/)).toHaveTextContent('(not met)');
        await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

        expect(await screen.findByText(/meets every rule/)).toBeInTheDocument();
        expect(register).not.toHaveBeenCalled();
    });

    it('asks the user to check their inbox after registering', async () => {
        vi.spyOn(authApi, 'register').mockResolvedValue({ ...testUser, emailConfirmed: false });
        await renderApp('/register');

        await fill();
        await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

        expect(
            await screen.findByRole('heading', { name: 'Check your inbox' }),
        ).toBeInTheDocument();
        expect(screen.getByText('asha@example.com')).toBeInTheDocument();
    });

    it('tells people with an existing account to log in instead', async () => {
        vi.spyOn(authApi, 'register').mockRejectedValue(
            new ApiError({
                status: 409,
                code: 'EMAIL_ALREADY_REGISTERED',
                message: 'An account with this email already exists. Please log in instead.',
            }),
        );
        await renderApp('/register');

        await fill();
        await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

        expect(
            await screen.findByText(
                'An account with this email already exists. Please log in instead.',
            ),
        ).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Log in' })).toHaveAttribute('href', '/login');
    });

    it('puts server field errors on the matching field', async () => {
        vi.spyOn(authApi, 'register').mockRejectedValue(
            new ApiError({
                status: 400,
                code: 'VALIDATION_FAILED',
                message: 'x',
                fieldErrors: { email: ['Email is not allowed.'] },
            }),
        );
        await renderApp('/register');

        await fill();
        await userEvent.click(screen.getByRole('button', { name: 'Create account' }));

        expect(await screen.findByText('Email is not allowed.')).toBeInTheDocument();
        expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });
});

describe('email verification link', () => {
    it('confirms the email from the link parameters', async () => {
        const verify = vi.spyOn(authApi, 'verifyEmail').mockResolvedValue();

        await renderApp('/verify-email?userId=u-1&token=t-1');

        expect(await screen.findByRole('heading', { name: 'Email confirmed' })).toBeInTheDocument();
        expect(verify).toHaveBeenCalledTimes(1);
        expect(verify).toHaveBeenCalledWith({ userId: 'u-1', token: 't-1' });
    });

    it('offers a new link when the token is expired', async () => {
        vi.spyOn(authApi, 'verifyEmail').mockRejectedValue(
            new ApiError({
                status: 400,
                code: 'INVALID_OR_EXPIRED_TOKEN',
                message: 'This link is invalid or has expired.',
            }),
        );

        await renderApp('/verify-email?userId=u-1&token=old');

        expect(await screen.findByRole('heading', { name: 'Link not valid' })).toBeInTheDocument();
        expect(screen.getByRole('button', { name: 'Send a new link' })).toBeInTheDocument();
    });
});

describe('password reset', () => {
    it('requires matching passwords, then confirms success', async () => {
        const reset = vi.spyOn(authApi, 'resetPassword').mockResolvedValue();
        await renderApp('/reset-password?userId=u-1&token=t-1');

        await userEvent.type(await screen.findByLabelText(/^new password/i), 'Pokhara-Lake-2027');
        await userEvent.type(screen.getByLabelText(/confirm new password/i), 'Pokhara-Lake-2028');
        await userEvent.click(screen.getByRole('button', { name: 'Change password' }));
        expect(await screen.findByText('Passwords do not match')).toBeInTheDocument();
        expect(reset).not.toHaveBeenCalled();

        await userEvent.clear(screen.getByLabelText(/confirm new password/i));
        await userEvent.type(screen.getByLabelText(/confirm new password/i), 'Pokhara-Lake-2027');
        await userEvent.click(screen.getByRole('button', { name: 'Change password' }));

        expect(
            await screen.findByRole('heading', { name: 'Password changed' }),
        ).toBeInTheDocument();
        expect(reset).toHaveBeenCalledWith({
            userId: 'u-1',
            token: 't-1',
            newPassword: 'Pokhara-Lake-2027',
        });
    });

    it('explains a used or expired link', async () => {
        vi.spyOn(authApi, 'resetPassword').mockRejectedValue(
            new ApiError({ status: 400, code: 'INVALID_OR_EXPIRED_TOKEN', message: 'invalid' }),
        );
        await renderApp('/reset-password?userId=u-1&token=used');

        await userEvent.type(await screen.findByLabelText(/^new password/i), 'Pokhara-Lake-2027');
        await userEvent.type(screen.getByLabelText(/confirm new password/i), 'Pokhara-Lake-2027');
        await userEvent.click(screen.getByRole('button', { name: 'Change password' }));

        expect(await screen.findByText(/expired or was already used/)).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'New link' })).toHaveAttribute(
            'href',
            '/forgot-password',
        );
    });
});

describe('account page', () => {
    it('saves the profile and updates the name in the header', async () => {
        mockAccount();
        const update = vi
            .spyOn(accountApi, 'updateProfile')
            .mockResolvedValue({ ...profile, name: 'Asha K. Rai', phoneNumber: '+9779801234567' });
        await renderApp('/account', { signedIn: true });

        const name = await screen.findByLabelText(/full name/i);
        await userEvent.clear(name);
        await userEvent.type(name, 'Asha K. Rai');
        await userEvent.type(screen.getByLabelText(/phone number/i), '+9779801234567');
        await userEvent.click(screen.getByRole('button', { name: 'Save changes' }));

        await waitFor(() =>
            expect(update).toHaveBeenCalledWith({
                name: 'Asha K. Rai',
                phoneNumber: '+9779801234567',
            }),
        );
        expect(
            await screen.findByRole('button', { name: 'Account menu for Asha K. Rai, AK' }),
        ).toBeInTheDocument();
    });

    it('lists devices and signs another one out after confirmation', async () => {
        mockAccount();
        const revoke = vi.spyOn(accountApi, 'revokeSession').mockResolvedValue();
        await renderApp('/account', { signedIn: true });

        const devices = await screen.findByRole('list', { name: 'Signed-in devices' });
        expect(within(devices).getByText('This device')).toBeInTheDocument();
        expect(within(devices).getAllByRole('button', { name: 'Sign out' })).toHaveLength(1); // not for this device

        await userEvent.click(within(devices).getByRole('button', { name: 'Sign out' }));
        expect(revoke).not.toHaveBeenCalled(); // confirmation first
        await userEvent.click(await screen.findByRole('button', { name: 'Sign out device' }));

        await waitFor(() => expect(revoke).toHaveBeenCalledWith('session-2'));
    });

    it('signs out: calls the server, forgets the token and returns home', async () => {
        mockAccount();
        const logout = vi.spyOn(authApi, 'logout').mockResolvedValue();
        const { router } = await renderApp('/account', { signedIn: true });

        await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }));

        await waitFor(() => expect(router.state.location.pathname).toBe('/'));
        expect(logout).toHaveBeenCalledTimes(1);
        expect(tokenStore.get()).toBeNull();
        expect(await screen.findByRole('link', { name: 'Sign in' })).toBeInTheDocument();
    });
});
