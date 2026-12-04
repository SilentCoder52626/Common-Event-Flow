import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp, testUser } from '@/test/renderApp';
import { adminApi } from './api/adminApi';
import { isAdmin, isSuperAdmin, roleOf } from './helpers/roles';
import {
    adminUser,
    kiran,
    noExceptions,
    page,
    superAdminUser,
    userDetail,
} from './testing/fixtures';

afterEach(() => tokenStore.clear());

const reason = 'Joining the support rota from Monday.';

describe('platform roles', () => {
    it('reads one role per account, the highest held', () => {
        expect(roleOf({ roles: ['User'] })).toBe('User');
        expect(roleOf({ roles: [] })).toBe('User');
        expect(roleOf({ roles: ['User', 'Admin'] })).toBe('Admin');
        expect(roleOf({ roles: ['SuperAdmin'] })).toBe('SuperAdmin');
        expect(isAdmin({ roles: ['SuperAdmin'] })).toBe(true);
        expect(isAdmin({ roles: ['User'] })).toBe(false);
        expect(isSuperAdmin({ roles: ['Admin'] })).toBe(false);
        expect(isSuperAdmin(null)).toBe(false);
    });

    it('opens the admin area to super administrators', async () => {
        vi.spyOn(adminApi, 'paymentExceptions').mockResolvedValue(noExceptions);
        await renderApp('/admin', { signedIn: true, user: superAdminUser });
        expect(
            await screen.findByRole('heading', {
                level: 1,
                name: 'Payments and refunds that need attention',
            }),
        ).toBeInTheDocument();
    });

    it('keeps it from regular users', async () => {
        await renderApp('/admin', { signedIn: true, user: { ...testUser, roles: ['User'] } });
        expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
    });
});

describe('changing roles', () => {
    it('lets a super administrator make someone an administrator, with a reason', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(userDetail());
        const setRole = vi.spyOn(adminApi, 'setUserRole').mockResolvedValue(
            userDetail({
                user: { ...kiran, role: 'Admin' },
                statusHistory: [
                    {
                        action: 'user.role_changed',
                        reason,
                        atUtc: '2026-12-04T08:00:00Z',
                        byUserId: superAdminUser.id,
                        byName: 'Asha Rai',
                        role: 'Admin',
                    },
                ],
            }),
        );
        await renderApp(`/admin/users/${kiran.id}`, { signedIn: true, user: superAdminUser });

        await userEvent.click(await screen.findByRole('button', { name: 'Change role' }));
        const dialog = screen.getByRole('dialog', { name: "Change Kiran Shrestha's role" });
        const save = within(dialog).getByRole('button', { name: 'Change role' });
        expect(within(dialog).getByRole('radio', { name: /Regular user \(now\)/ })).toBeChecked();
        expect(save).toBeDisabled();

        await userEvent.click(within(dialog).getByRole('radio', { name: /Administrator/ }));
        expect(dialog).toHaveTextContent('They get the admin area at their next sign-in');
        await userEvent.click(save);
        expect(await within(dialog).findByText(/At least 10 characters/)).toBeInTheDocument();
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Reason' }), reason);
        await userEvent.click(save);

        await waitFor(() => expect(setRole).toHaveBeenCalledWith(kiran.id, 'Admin', reason));
        expect(
            await screen.findByText('Kiran Shrestha is now an administrator.'),
        ).toBeInTheDocument();
        expect(screen.getByText('Role changed to administrator')).toBeInTheDocument();
    });

    it('is not offered to administrators, nor for super administrators or your own account', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(userDetail());
        await renderApp(`/admin/users/${kiran.id}`, { signedIn: true, user: adminUser });
        await screen.findByRole('heading', { level: 1, name: 'Kiran Shrestha' });
        expect(screen.queryByRole('button', { name: 'Change role' })).not.toBeInTheDocument();
    });

    it('is not offered for another super administrator', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(
            userDetail({ user: { ...kiran, role: 'SuperAdmin' } }),
        );
        await renderApp(`/admin/users/${kiran.id}`, { signedIn: true, user: superAdminUser });
        expect(await screen.findByText(/managed by the platform's operators/)).toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Change role' })).not.toBeInTheDocument();
        expect(screen.queryByRole('button', { name: 'Suspend account' })).not.toBeInTheDocument();
    });

    it('asks for a suspended account to be reinstated before it becomes an administrator', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(
            userDetail({ user: { ...kiran, status: 'Suspended' } }),
        );
        await renderApp(`/admin/users/${kiran.id}`, { signedIn: true, user: superAdminUser });

        await userEvent.click(await screen.findByRole('button', { name: 'Change role' }));
        const admin = within(screen.getByRole('dialog')).getByRole('radio', {
            name: /Administrator/,
        });
        expect(admin).toBeDisabled();
        expect(screen.getByText('Reinstate the account first.')).toBeInTheDocument();
    });

    it('lets a super administrator suspend an administrator', async () => {
        vi.spyOn(adminApi, 'getUser').mockResolvedValue(
            userDetail({ user: { ...kiran, role: 'Admin' } }),
        );
        await renderApp(`/admin/users/${kiran.id}`, { signedIn: true, user: superAdminUser });
        expect(await screen.findByRole('button', { name: 'Suspend account' })).toBeInTheDocument();
    });

    it('lists accounts by role', async () => {
        const list = vi
            .spyOn(adminApi, 'listUsers')
            .mockResolvedValue(page([{ ...kiran, role: 'Admin' }]));
        await renderApp('/admin/users?role=Admin', { signedIn: true, user: adminUser });

        const table = await screen.findByRole('table', { name: 'Accounts' });
        expect(list).toHaveBeenLastCalledWith({ role: 'Admin' }, 1);
        expect(within(table).getByText('Administrator')).toBeInTheDocument();
    });
});
