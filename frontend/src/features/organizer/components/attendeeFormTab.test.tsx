import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/lib/apiError';
import { tokenStore } from '@/lib/tokenStore';
import { renderApp } from '@/test/renderApp';
import type { AttendeeQuestion } from '~features/bookings/types';
import { catalogApi } from '~features/catalog/api/catalogApi';
import { attendeeFormApi } from '../api/attendeeFormApi';
import { organizerEventsApi } from '../api/organizerEventsApi';
import { organizerProfileApi } from '../api/organizerProfileApi';
import { draftEvent, organizerProfile, technology } from '../testing/fixtures';
import type { OrganizerAttendeeForm, OrganizerEvent } from '../types';

const saved = (overrides: Partial<OrganizerAttendeeForm> = {}): OrganizerAttendeeForm => ({
    eventId: 'event-new',
    attendeeDetails: 'BookerOnly',
    questions: [],
    retiredQuestions: [],
    version: '0',
    ...overrides,
});

const company: AttendeeQuestion = {
    id: 'q1',
    label: 'Company',
    helpText: null,
    type: 'ShortText',
    isRequired: false,
    options: [],
    minValue: null,
    maxValue: null,
};
const size: AttendeeQuestion = {
    id: 'q2',
    label: 'T-shirt size',
    helpText: null,
    type: 'SingleChoice',
    isRequired: true,
    options: ['S', 'M'],
    minValue: null,
    maxValue: null,
};

const open = async (form: OrganizerAttendeeForm, event: OrganizerEvent = draftEvent()) => {
    vi.spyOn(catalogApi, 'listCategories').mockResolvedValue([technology]);
    vi.spyOn(organizerProfileApi, 'getMine').mockResolvedValue(organizerProfile);
    vi.spyOn(organizerEventsApi, 'get').mockResolvedValue(event);
    vi.spyOn(attendeeFormApi, 'get').mockResolvedValue(form);
    await renderApp('/organizer/events/event-new?tab=attendees', { signedIn: true });
    return screen.findByRole('form', { name: 'Attendee form' });
};

afterEach(() => tokenStore.clear());

describe('attendee form builder', () => {
    it('starts by asking only the booker, with nothing to save yet', async () => {
        const form = await open(saved());

        expect(within(form).getByRole('radio', { name: /Only the person booking/ })).toBeChecked();
        expect(
            within(form).getByText('No questions. Bookers give only their name and email.'),
        ).toBeInTheDocument();
        expect(within(form).getByRole('button', { name: 'Save attendee form' })).toBeDisabled();
        expect(screen.getByRole('tab', { name: 'Attendee details' })).toHaveAttribute(
            'aria-selected',
            'true',
        );
    });

    it('adds a choice question and saves the whole form with its version', async () => {
        const replace = vi.spyOn(attendeeFormApi, 'replace').mockImplementation((_, body) =>
            Promise.resolve(
                saved({
                    attendeeDetails: body.attendeeDetails,
                    questions: [{ ...size, id: 'new-1' }],
                    version: 'v2',
                }),
            ),
        );
        const form = await open(saved());

        await userEvent.click(within(form).getByRole('radio', { name: /Every attendee/ }));
        await userEvent.click(within(form).getByRole('button', { name: 'Add question' }));
        await userEvent.type(
            within(form).getByRole('textbox', { name: 'Question' }),
            'T-shirt size',
        );
        await userEvent.click(within(form).getByRole('combobox', { name: 'Answer type' }));
        await userEvent.click(await screen.findByRole('option', { name: 'One choice' }));
        await userEvent.click(within(form).getByRole('switch', { name: 'Required' }));
        await userEvent.click(within(form).getByRole('button', { name: 'Add choice' }));
        await userEvent.type(within(form).getByRole('textbox', { name: 'Choice 1' }), 'S');
        await userEvent.click(within(form).getByRole('button', { name: 'Add choice' }));
        await userEvent.type(within(form).getByRole('textbox', { name: 'Choice 2' }), 'M');
        await userEvent.click(within(form).getByRole('button', { name: 'Save attendee form' }));

        await waitFor(() => expect(replace).toHaveBeenCalled());
        expect(replace).toHaveBeenCalledWith('event-new', {
            version: '0',
            attendeeDetails: 'EveryAttendee',
            questions: [
                {
                    id: null,
                    label: 'T-shirt size',
                    helpText: null,
                    type: 'SingleChoice',
                    isRequired: true,
                    options: ['S', 'M'],
                    minValue: null,
                    maxValue: null,
                },
            ],
        });
        expect(
            await screen.findByText('Attendee form saved. New bookings use it.'),
        ).toBeInTheDocument();
    });

    it('stops a choice question with fewer than two choices before saving', async () => {
        const replace = vi.spyOn(attendeeFormApi, 'replace');
        const form = await open(saved());

        await userEvent.click(within(form).getByRole('button', { name: 'Add question' }));
        await userEvent.type(within(form).getByRole('textbox', { name: 'Question' }), 'Diet');
        await userEvent.click(within(form).getByRole('combobox', { name: 'Answer type' }));
        await userEvent.click(await screen.findByRole('option', { name: 'Several choices' }));
        await userEvent.click(within(form).getByRole('button', { name: 'Add choice' }));
        await userEvent.type(within(form).getByRole('textbox', { name: 'Choice 1' }), 'Vegan');
        await userEvent.click(within(form).getByRole('button', { name: 'Save attendee form' }));

        expect(await within(form).findByText('Give 2-20 choices')).toBeInTheDocument();
        expect(replace).not.toHaveBeenCalled();
    });

    it('reorders and removes questions, keeping the ids of those kept', async () => {
        const replace = vi
            .spyOn(attendeeFormApi, 'replace')
            .mockResolvedValue(saved({ questions: [size], version: 'v3' }));
        const form = await open(saved({ questions: [company, size], version: 'v2' }));

        await userEvent.click(within(form).getByRole('button', { name: 'Move question 2 up' }));
        await userEvent.click(within(form).getByRole('button', { name: 'Remove question 2' }));
        await userEvent.click(within(form).getByRole('button', { name: 'Save attendee form' }));

        await waitFor(() => expect(replace).toHaveBeenCalled());
        expect(replace.mock.calls[0]?.[1]).toMatchObject({
            version: 'v2',
            questions: [{ id: 'q2', label: 'T-shirt size' }],
        });
    });

    it('puts the server’s reasons on the question, and offers the latest version when it changed elsewhere', async () => {
        const replace = vi.spyOn(attendeeFormApi, 'replace').mockRejectedValueOnce(
            new ApiError({
                status: 400,
                code: 'VALIDATION_FAILED',
                message: 'The attendee form has invalid fields.',
                fieldErrors: {
                    'questions[0].type': [
                        'People have already answered this question, so its type cannot change.',
                    ],
                },
            }),
        );
        const form = await open(saved({ questions: [company], version: 'v2' }));
        await userEvent.click(within(form).getByRole('combobox', { name: 'Answer type' }));
        await userEvent.click(await screen.findByRole('option', { name: 'Paragraph' }));
        await userEvent.click(within(form).getByRole('button', { name: 'Save attendee form' }));

        expect(await within(form).findByText(/its type cannot change/)).toBeInTheDocument();

        replace.mockRejectedValueOnce(
            new ApiError({
                status: 409,
                code: 'STALE_VERSION',
                message: 'The attendee form was changed by someone else.',
            }),
        );
        await userEvent.click(within(form).getByRole('button', { name: 'Save attendee form' }));
        expect(
            await within(form).findByRole('button', { name: 'Load latest' }),
        ).toBeInTheDocument();
    });

    it('lists retired questions and is read-only for a cancelled event', async () => {
        const form = await open(
            saved({
                questions: [company],
                retiredQuestions: [{ ...size, id: 'old' }],
                version: 'v4',
            }),
            draftEvent({ status: 'Cancelled', nextStatuses: [] }),
        );

        expect(within(form).getByText('Removed after people answered')).toBeInTheDocument();
        expect(within(form).getByText('T-shirt size')).toBeInTheDocument();
        expect(
            within(form).queryByRole('button', { name: 'Add question' }),
        ).not.toBeInTheDocument();
        expect(
            within(form).queryByRole('button', { name: 'Save attendee form' }),
        ).not.toBeInTheDocument();
        expect(within(form).getByRole('textbox', { name: 'Question' })).toBeDisabled();
    });
});
