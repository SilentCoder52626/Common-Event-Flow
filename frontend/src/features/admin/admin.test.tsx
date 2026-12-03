import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { organizerEventsApi } from '~features/organizer/api/organizerEventsApi';
import { organizerProfileApi } from '~features/organizer/api/organizerProfileApi';
import { draftEvent, organizerProfile, technology } from '~features/organizer/testing/fixtures';
import { adminApi } from './api/adminApi';
import { isAdmin } from './helpers/roles';
import { adminUser, category, noExceptions } from './testing/fixtures';

afterEach(() => tokenStore.clear());

const openCategories = async () => {
    const rendered = await renderApp('/admin/categories', { signedIn: true, user: adminUser });
    await screen.findByRole('heading', { level: 1, name: 'Categories' });
    return rendered;
};

describe('the admin area', () => {
    it('knows administrators by their role', () => {
        expect(isAdmin(adminUser)).toBe(true);
        expect(isAdmin({ roles: [] })).toBe(false);
        expect(isAdmin({ roles: ['admin'] })).toBe(false);
        expect(isAdmin(null)).toBe(false);
    });

    it('is not found for anyone else, and not offered in their menu', async () => {
        const list = vi.spyOn(adminApi, 'listCategories');
        await renderApp('/admin/categories', { signedIn: true });

        expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
        expect(list).not.toHaveBeenCalled();
        await userEvent.click(screen.getByRole('button', { name: /account menu|Asha/i }));
        expect(screen.queryByRole('menuitem', { name: 'Administration' })).not.toBeInTheDocument();
    });

    it('is offered to administrators, opening on what needs attention', async () => {
        vi.spyOn(adminApi, 'paymentExceptions').mockResolvedValue(noExceptions);
        const { router } = await renderApp('/admin', { signedIn: true, user: adminUser });

        await screen.findByRole('heading', {
            level: 1,
            name: 'Payments and refunds that need attention',
        });
        expect(router.state.location.pathname).toBe('/admin/attention');
        await userEvent.click(screen.getByRole('button', { name: /account menu|Asha/i }));
        expect(screen.getByRole('menuitem', { name: 'Administration' })).toHaveAttribute(
            'href',
            '/admin',
        );
    });
});

describe('categories', () => {
    it('lists every category, hidden ones marked', async () => {
        vi.spyOn(adminApi, 'listCategories').mockResolvedValue([
            category(),
            category({
                id: 'cat-x',
                name: 'Expo',
                slug: 'expo',
                description: null,
                sortOrder: 20,
                isActive: false,
            }),
        ]);
        await openCategories();

        const rows = within(await screen.findByRole('table', { name: 'Categories' })).getAllByRole(
            'row',
        );
        expect(rows[1]).toHaveTextContent(
            'TechnologyMeetups, talks and hack nights.technology10Offered',
        );
        expect(rows[2]).toHaveTextContent('Expoexpo20Hidden');
        expect(screen.getByRole('status')).toHaveTextContent('2 categories, 1 hidden');
    });

    it('adds a category after the last one, leaving the web address to the server', async () => {
        vi.spyOn(adminApi, 'listCategories').mockResolvedValue([category()]);
        const create = vi
            .spyOn(adminApi, 'createCategory')
            .mockResolvedValue(category({ id: 'cat-food', name: 'Food and drink' }));
        await openCategories();

        await userEvent.click(await screen.findByRole('button', { name: 'Add category' }));
        const dialog = screen.getByRole('dialog', { name: 'Add a category' });
        expect(within(dialog).getByRole('spinbutton', { name: 'Position' })).toHaveValue(20);
        await userEvent.type(
            within(dialog).getByRole('textbox', { name: 'Name' }),
            ' Food and drink ',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add category' }));

        await waitFor(() =>
            expect(create).toHaveBeenCalledWith({
                name: 'Food and drink',
                slug: null,
                description: null,
                sortOrder: 20,
                isActive: true,
            }),
        );
        expect(await screen.findByText('Added Food and drink.')).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    });

    it('edits one, and can hide it', async () => {
        vi.spyOn(adminApi, 'listCategories').mockResolvedValue([category()]);
        const update = vi
            .spyOn(adminApi, 'updateCategory')
            .mockResolvedValue(category({ isActive: false }));
        await openCategories();

        await userEvent.click(await screen.findByRole('button', { name: 'Edit Technology' }));
        const dialog = screen.getByRole('dialog', { name: 'Edit Technology' });
        expect(within(dialog).getByRole('textbox', { name: 'Web address' })).toHaveValue(
            'technology',
        );
        await userEvent.click(
            within(dialog).getByRole('switch', { name: 'Offered to visitors and organizers' }),
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Save changes' }));

        await waitFor(() =>
            expect(update).toHaveBeenCalledWith('cat-tech', {
                name: 'Technology',
                slug: 'technology',
                description: 'Meetups, talks and hack nights.',
                sortOrder: 10,
                isActive: false,
            }),
        );
    });

    it('checks the form first, then shows what the server says about a field', async () => {
        vi.spyOn(adminApi, 'listCategories').mockResolvedValue([category()]);
        const create = vi.spyOn(adminApi, 'createCategory').mockRejectedValue(
            new ApiError({
                status: 409,
                code: 'CATEGORY_NAME_TAKEN',
                message: 'A category with this name already exists.',
                fieldErrors: { name: ['A category with this name already exists.'] },
            }),
        );
        await openCategories();
        await userEvent.click(await screen.findByRole('button', { name: 'Add category' }));
        const dialog = screen.getByRole('dialog');

        await userEvent.type(
            within(dialog).getByRole('textbox', { name: 'Web address' }),
            'Not A Slug',
        );
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add category' }));
        expect(await within(dialog).findByText('At least 2 characters')).toBeInTheDocument();
        expect(
            within(dialog).getByText(/Lowercase letters, numbers and single hyphens/),
        ).toBeInTheDocument();
        expect(create).not.toHaveBeenCalled();

        await userEvent.clear(within(dialog).getByRole('textbox', { name: 'Web address' }));
        await userEvent.type(within(dialog).getByRole('textbox', { name: 'Name' }), 'Technology');
        await userEvent.click(within(dialog).getByRole('button', { name: 'Add category' }));
        expect(
            await within(dialog).findByText('A category with this name already exists.'),
        ).toBeInTheDocument();
    });
});

describe('a moderated event, as its organizer sees it', () => {
    const workspace = async (moderation: 'Hidden' | 'Suspended') => {
        vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
        vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
        vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(
            draftEvent({
                status: 'Published',
                moderation,
                moderationReason: 'Reported as a scam.',
            }),
        );
        await renderApp('/organizer/events/event-new', { signedIn: true });
        await screen.findByRole('heading', { level: 1 });
    };

    it('explains a suspension and its reason', async () => {
        await workspace('Suspended');
        const notice = screen.getByText('Suspended by an administrator').closest('[role="status"]');
        expect(notice).toHaveTextContent(
            'cannot be published again until the suspension is lifted',
        );
        expect(notice).toHaveTextContent('Reason: Reported as a scam.');
    });

    it('explains a hide', async () => {
        await workspace('Hidden');
        expect(
            screen.getByText('Hidden from search by an administrator').closest('[role="status"]'),
        ).toHaveTextContent('People with its link can still see and book it.');
    });
});
