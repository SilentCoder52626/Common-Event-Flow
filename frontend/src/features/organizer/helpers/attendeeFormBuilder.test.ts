import {
    attendeeFormSchema,
    formValuesFrom,
    newQuestion,
    serverPath,
    toRequest,
    type AttendeeFormValues,
} from './attendeeFormBuilder';

const issues = (values: AttendeeFormValues): Record<string, string> => {
    const result = attendeeFormSchema.safeParse(values);
    return result.success
        ? {}
        : Object.fromEntries(result.error.issues.map((i) => [i.path.join('.'), i.message]));
};

describe('attendee form builder', () => {
    it('round-trips a saved form into the request, keeping only the fields each type uses', () => {
        const values = formValuesFrom({
            eventId: 'e',
            attendeeDetails: 'EveryAttendee',
            questions: [
                {
                    id: 'q1',
                    label: 'T-shirt size',
                    helpText: null,
                    type: 'SingleChoice',
                    isRequired: true,
                    options: ['S', 'M'],
                    minValue: null,
                    maxValue: null,
                },
                {
                    id: 'q2',
                    label: 'Age',
                    helpText: 'In years.',
                    type: 'Number',
                    isRequired: false,
                    options: [],
                    minValue: 18,
                    maxValue: null,
                },
            ],
            retiredQuestions: [],
            version: 'v1',
        });
        values.questions.push({
            ...newQuestion(),
            label: '  Company  ',
            options: [{ value: 'left over' }],
            minValue: '5',
        });

        expect(issues(values)).toEqual({});
        expect(toRequest(values, 'v1')).toEqual({
            version: 'v1',
            attendeeDetails: 'EveryAttendee',
            questions: [
                {
                    id: 'q1',
                    label: 'T-shirt size',
                    helpText: null,
                    type: 'SingleChoice',
                    isRequired: true,
                    options: ['S', 'M'],
                    minValue: null,
                    maxValue: null,
                },
                {
                    id: 'q2',
                    label: 'Age',
                    helpText: 'In years.',
                    type: 'Number',
                    isRequired: false,
                    options: [],
                    minValue: 18,
                    maxValue: null,
                },
                {
                    id: null,
                    label: 'Company',
                    helpText: null,
                    type: 'ShortText',
                    isRequired: false,
                    options: [],
                    minValue: null,
                    maxValue: null,
                },
            ],
        });
    });

    it('reports problems where the organizer can fix them', () => {
        const values: AttendeeFormValues = {
            attendeeDetails: 'BookerOnly',
            questions: [
                { ...newQuestion(), label: 'X' },
                {
                    ...newQuestion(),
                    label: 'Size',
                    type: 'SingleChoice',
                    options: [{ value: 'S' }],
                },
                {
                    ...newQuestion(),
                    label: 'Diet',
                    type: 'MultipleChoice',
                    options: [{ value: 'Vegan' }, { value: 'vegan' }, { value: '' }],
                },
                { ...newQuestion(), label: 'Age', type: 'Number', minValue: '30', maxValue: '18' },
                { ...newQuestion(), label: 'size' },
            ],
        };

        expect(issues(values)).toEqual({
            'questions.0.label': 'At least 2 characters',
            'questions.1.options': 'Give 2-20 choices',
            'questions.2.options.1.value': 'Already a choice',
            'questions.2.options.2.value': '1-80 characters',
            'questions.3.maxValue': 'Must be at least the minimum',
            'questions.4.label': 'Another question already asks this',
        });
    });

    it('allows at most ten questions', () => {
        const values: AttendeeFormValues = {
            attendeeDetails: 'BookerOnly',
            questions: Array.from({ length: 11 }, (_, i) => ({
                ...newQuestion(),
                label: `Question ${i}`,
            })),
        };
        expect(issues(values)).toEqual({ questions: 'Ask at most 10 questions' });
    });

    it('maps server field names to form paths', () => {
        expect(serverPath('questions[3].type')).toBe('questions.3.type');
    });
});
