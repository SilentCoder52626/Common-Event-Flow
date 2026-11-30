import { z } from 'zod';
import type { AttendeeQuestion, QuestionType } from '~features/bookings/types';
import type { AttendeeFormRequest, OrganizerAttendeeForm } from '../types';

/** Limits mirrored from the server (AttendeeForm, AttendeeQuestion); it checks everything again. */
export const FormLimits = {
    maxQuestions: 10,
    labelMin: 2,
    labelMax: 120,
    helpMax: 300,
    optionMax: 80,
    minOptions: 2,
    maxOptions: 20,
} as const;

export const questionTypeOptions: { value: QuestionType; label: string }[] = [
    { value: 'ShortText', label: 'Short answer' },
    { value: 'LongText', label: 'Paragraph' },
    { value: 'Number', label: 'Number' },
    { value: 'SingleChoice', label: 'One choice' },
    { value: 'MultipleChoice', label: 'Several choices' },
    { value: 'Checkbox', label: 'Tick box (e.g. agreement)' },
];

export const hasChoices = (type: QuestionType): boolean =>
    type === 'SingleChoice' || type === 'MultipleChoice';

const numberText = z
    .string()
    .trim()
    .refine((v) => v === '' || !Number.isNaN(Number(v)), 'Enter a number, or leave empty');

const questionSchema = z
    .object({
        id: z.string().nullable(),
        label: z
            .string()
            .trim()
            .min(FormLimits.labelMin, `At least ${FormLimits.labelMin} characters`)
            .max(FormLimits.labelMax, `At most ${FormLimits.labelMax} characters`),
        helpText: z
            .string()
            .trim()
            .max(FormLimits.helpMax, `At most ${FormLimits.helpMax} characters`),
        type: z.enum([
            'ShortText',
            'LongText',
            'Number',
            'SingleChoice',
            'MultipleChoice',
            'Checkbox',
        ]),
        isRequired: z.boolean(),
        options: z.array(z.object({ value: z.string() })),
        minValue: numberText,
        maxValue: numberText,
    })
    .superRefine((q, ctx) => {
        if (hasChoices(q.type)) {
            const values = q.options.map((o) => o.value.trim());
            if (values.length < FormLimits.minOptions || values.length > FormLimits.maxOptions) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['options'],
                    message: `Give ${FormLimits.minOptions}-${FormLimits.maxOptions} choices`,
                });
            }
            values.forEach((v, i) => {
                if (v.length === 0 || v.length > FormLimits.optionMax) {
                    ctx.addIssue({
                        code: 'custom',
                        path: ['options', i, 'value'],
                        message: `1-${FormLimits.optionMax} characters`,
                    });
                } else if (
                    values.findIndex((other) => other.toLowerCase() === v.toLowerCase()) < i
                ) {
                    ctx.addIssue({
                        code: 'custom',
                        path: ['options', i, 'value'],
                        message: 'Already a choice',
                    });
                }
            });
        }
        if (
            q.type === 'Number' &&
            q.minValue.trim() !== '' &&
            q.maxValue.trim() !== '' &&
            Number(q.minValue) > Number(q.maxValue)
        ) {
            ctx.addIssue({
                code: 'custom',
                path: ['maxValue'],
                message: 'Must be at least the minimum',
            });
        }
    });

export const attendeeFormSchema = z
    .object({
        attendeeDetails: z.enum(['BookerOnly', 'EveryAttendee']),
        questions: z
            .array(questionSchema)
            .max(FormLimits.maxQuestions, `Ask at most ${FormLimits.maxQuestions} questions`),
    })
    .superRefine((form, ctx) => {
        const seen = new Set<string>();
        form.questions.forEach((q, i) => {
            const label = q.label.trim().toLowerCase();
            if (label.length >= FormLimits.labelMin && seen.has(label)) {
                ctx.addIssue({
                    code: 'custom',
                    path: ['questions', i, 'label'],
                    message: 'Another question already asks this',
                });
            }
            seen.add(label);
        });
    });

export type AttendeeFormValues = z.infer<typeof attendeeFormSchema>;
export type QuestionValues = AttendeeFormValues['questions'][number];

export const newQuestion = (): QuestionValues => ({
    id: null,
    label: '',
    helpText: '',
    type: 'ShortText',
    isRequired: false,
    options: [],
    minValue: '',
    maxValue: '',
});

const fromQuestion = (q: AttendeeQuestion): QuestionValues => ({
    id: q.id,
    label: q.label,
    helpText: q.helpText ?? '',
    type: q.type,
    isRequired: q.isRequired,
    options: q.options.map((value) => ({ value })),
    minValue: q.minValue === null ? '' : String(q.minValue),
    maxValue: q.maxValue === null ? '' : String(q.maxValue),
});

export const formValuesFrom = (form: OrganizerAttendeeForm): AttendeeFormValues => ({
    attendeeDetails: form.attendeeDetails,
    questions: form.questions.map(fromQuestion),
});

const number = (text: string): number | null => (text.trim() === '' ? null : Number(text));

/** The PUT body: only the fields each question type uses. */
export const toRequest = (values: AttendeeFormValues, version: string): AttendeeFormRequest => ({
    version,
    attendeeDetails: values.attendeeDetails,
    questions: values.questions.map((q) => ({
        id: q.id,
        label: q.label.trim(),
        helpText: q.helpText.trim() === '' ? null : q.helpText.trim(),
        type: q.type,
        isRequired: q.isRequired,
        options: hasChoices(q.type) ? q.options.map((o) => o.value.trim()) : [],
        minValue: q.type === 'Number' ? number(q.minValue) : null,
        maxValue: q.type === 'Number' ? number(q.maxValue) : null,
    })),
});

/** "questions[2].options" → "questions.2.options": the server's field names in form paths. */
export const serverPath = (field: string): string => field.replace(/\[(\d+)\]/g, '.$1');
