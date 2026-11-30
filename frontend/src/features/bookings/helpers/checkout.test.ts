import type { AttendeeQuestion, PublicAttendeeForm } from '../types';
import {
    type AttendeeValues,
    type CheckoutValues,
    checkoutProblems,
    initialCheckout,
    toAttendeeRequests,
    toFormPath,
} from './checkout';

const q = (overrides: Partial<AttendeeQuestion>): AttendeeQuestion => ({
    id: 'q',
    label: 'Question',
    helpText: null,
    type: 'ShortText',
    isRequired: false,
    options: [],
    minValue: null,
    maxValue: null,
    ...overrides,
});
const size = q({
    id: 'size',
    label: 'T-shirt size',
    type: 'SingleChoice',
    isRequired: true,
    options: ['S', 'M', 'L'],
});
const age = q({ id: 'age', label: 'Age', type: 'Number', minValue: 18, maxValue: 99 });
const diet = q({
    id: 'diet',
    label: 'Diet',
    type: 'MultipleChoice',
    options: ['Vegan', 'Vegetarian'],
});
const conduct = q({ id: 'conduct', label: 'Code of conduct', type: 'Checkbox', isRequired: true });
const booker = { name: 'Asha Rai', email: 'asha@example.com' };

/** The attendee at `i`, which the test set up. */
const at = (values: CheckoutValues, i: number): AttendeeValues => {
    const attendee = values.attendees[i];
    if (!attendee) throw new Error(`No attendee ${i}`);
    return attendee;
};
const lines = [
    { ticketTypeId: 't1', eventSlotId: null, quantity: 2 },
    { ticketTypeId: 't2', eventSlotId: null, quantity: 1 },
];

describe('booker only', () => {
    const form: PublicAttendeeForm = { attendeeDetails: 'BookerOnly', questions: [] };

    it('sends no attendees when there is nothing to add', () => {
        const values = initialCheckout(form, lines, booker);
        expect(values.attendees).toHaveLength(1);
        expect(checkoutProblems(values, form)).toEqual({});
        expect(toAttendeeRequests(values, form)).toEqual([]);
    });

    it('sends the lead attendee when booking for someone else, and their answers', () => {
        const withQuestions = { ...form, questions: [size] };
        const values = initialCheckout(withQuestions, lines, booker);
        values.someoneElse = true;
        values.attendees[0] = {
            ...at(values, 0),
            fullName: '',
            email: 'nope',
            answers: { size: '' },
        };
        expect(checkoutProblems(values, withQuestions)).toEqual({
            'attendees.0.fullName': 'Enter the attendee’s full name.',
            'attendees.0.email': 'Enter a valid email address.',
            'attendees.0.answers.size': 'Please answer this question.',
        });

        values.attendees[0] = {
            ...at(values, 0),
            fullName: ' Bikash Thapa ',
            email: 'bikash@example.com',
            answers: { size: 'M' },
        };
        expect(toAttendeeRequests(values, withQuestions)).toEqual([
            {
                lineIndex: 0,
                fullName: 'Bikash Thapa',
                email: 'bikash@example.com',
                phone: undefined,
                answers: [{ questionId: 'size', value: 'M' }],
            },
        ]);
    });
});

describe('every attendee', () => {
    const form: PublicAttendeeForm = {
        attendeeDetails: 'EveryAttendee',
        questions: [size, age, diet, conduct],
    };

    it('has one entry per place, the first filled with the booker', () => {
        const values = initialCheckout(form, lines, booker);
        expect(values.attendees.map((a) => [a.lineIndex, a.fullName])).toEqual([
            [0, 'Asha Rai'],
            [0, ''],
            [1, ''],
        ]);
        expect(at(values, 0).answers).toEqual({
            size: '',
            age: '',
            diet: [],
            conduct: false,
        });
    });

    it('checks every answer the way the server does', () => {
        const values = initialCheckout(form, lines.slice(0, 1), booker);
        at(values, 0).answers = { size: 'XL', age: '17', diet: [], conduct: false };
        values.attendees[1] = {
            ...at(values, 1),
            fullName: 'Bikash Thapa',
            email: 'bikash@example.com',
            phone: 'call me',
            answers: { size: 'S', age: 'old', diet: [], conduct: true },
        };

        expect(checkoutProblems(values, form)).toEqual({
            'attendees.0.answers.size': 'Choose one of the options.',
            'attendees.0.answers.age': 'Enter a number from 18 to 99.',
            'attendees.0.answers.conduct': 'This must be ticked.',
            'attendees.1.phone': 'Enter digits, optionally starting with + and a country code.',
            'attendees.1.answers.age': 'Enter a number.',
        });
    });

    it('builds the request with only the answers given', () => {
        const values = initialCheckout(
            form,
            [{ ticketTypeId: 't1', eventSlotId: null, quantity: 1 }],
            booker,
        );
        at(values, 0).answers = { size: 'L', age: ' 30 ', diet: ['Vegan'], conduct: true };

        expect(toAttendeeRequests(values, form)).toEqual([
            {
                lineIndex: 0,
                fullName: 'Asha Rai',
                email: 'asha@example.com',
                phone: undefined,
                answers: [
                    { questionId: 'size', value: 'L' },
                    { questionId: 'age', value: '30' },
                    { questionId: 'diet', values: ['Vegan'] },
                    { questionId: 'conduct', value: true },
                ],
            },
        ]);
    });
});

it('maps server field names to form paths', () => {
    expect(toFormPath('attendees[1].answers.abc')).toBe('attendees.1.answers.abc');
    expect(toFormPath('lines[0].quantity')).toBe('lines.0.quantity');
});
