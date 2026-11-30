import type {
    AnswerRequest,
    AttendeeQuestion,
    AttendeeRequest,
    PublicAttendeeForm,
    SelectedLine,
} from '../types';

export type AnswerValue = string | string[] | boolean;

export interface AttendeeValues {
    lineIndex: number;
    fullName: string;
    email: string;
    phone: string;
    answers: Record<string, AnswerValue>;
}

/**
 * Checkout form values. Booker only: one entry for the lead attendee (the booker unless
 * `someoneElse`). Every attendee: one entry per place, in line order.
 */
export interface CheckoutValues {
    someoneElse: boolean;
    attendees: AttendeeValues[];
}

export interface Booker {
    name: string;
    email: string;
}

const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const phonePattern = /^\+?[0-9(][0-9 ()-]{5,18}[0-9]$/;

/** Limits mirrored from the server (AttendeeQuestion, Attendee); the server checks everything again. */
export const answerLimits = { shortText: 200, longText: 2000, nameMin: 2, nameMax: 100 } as const;

const emptyAnswers = (questions: AttendeeQuestion[]): Record<string, AnswerValue> =>
    Object.fromEntries(
        questions.map((q) => [
            q.id,
            q.type === 'MultipleChoice' ? [] : q.type === 'Checkbox' ? false : '',
        ]),
    );

export function initialCheckout(
    form: PublicAttendeeForm,
    lines: SelectedLine[],
    booker: Booker,
): CheckoutValues {
    const entry = (lineIndex: number, isFirst: boolean): AttendeeValues => ({
        lineIndex,
        fullName: isFirst ? booker.name : '',
        email: isFirst ? booker.email : '',
        phone: '',
        answers: emptyAnswers(form.questions),
    });
    if (form.attendeeDetails === 'BookerOnly') {
        return { someoneElse: false, attendees: [entry(0, true)] };
    }
    const attendees = lines.flatMap((line, lineIndex) =>
        Array.from({ length: line.quantity }, () => entry(lineIndex, false)),
    );
    if (attendees[0]) {
        attendees[0] = { ...attendees[0], fullName: booker.name, email: booker.email };
    }
    return { someoneElse: false, attendees };
}

/** Problems with one answer, in the server's words where it has them. */
export function answerProblem(q: AttendeeQuestion, value: AnswerValue | undefined): string | null {
    const empty =
        value === undefined ||
        (typeof value === 'string' && value.trim() === '') ||
        (Array.isArray(value) && value.length === 0) ||
        value === false;
    if (empty) {
        if (!q.isRequired) return null;
        return q.type === 'Checkbox' ? 'This must be ticked.' : 'Please answer this question.';
    }
    if (typeof value === 'string') {
        const text = value.trim();
        if (q.type === 'ShortText' && text.length > answerLimits.shortText)
            return `At most ${answerLimits.shortText} characters.`;
        if (q.type === 'LongText' && text.length > answerLimits.longText)
            return `At most ${answerLimits.longText.toLocaleString()} characters.`;
        if (q.type === 'Number') {
            const n = Number(text);
            if (text === '' || Number.isNaN(n)) return 'Enter a number.';
            if (
                (q.minValue !== null && n < q.minValue) ||
                (q.maxValue !== null && n > q.maxValue)
            ) {
                if (q.minValue !== null && q.maxValue !== null)
                    return `Enter a number from ${q.minValue} to ${q.maxValue}.`;
                return q.minValue !== null
                    ? `Enter at least ${q.minValue}.`
                    : `Enter at most ${String(q.maxValue)}.`;
            }
        }
        if (q.type === 'SingleChoice' && !q.options.includes(text))
            return 'Choose one of the options.';
    }
    return null;
}

/** Every problem in the form, keyed by form field path (e.g. "attendees.1.email"). */
export function checkoutProblems(
    values: CheckoutValues,
    form: PublicAttendeeForm,
): Record<string, string> {
    const problems: Record<string, string> = {};
    const asksPerson = form.attendeeDetails === 'EveryAttendee' || values.someoneElse;
    values.attendees.forEach((a, i) => {
        if (asksPerson) {
            const name = a.fullName.trim();
            if (name.length < answerLimits.nameMin || name.length > answerLimits.nameMax)
                problems[`attendees.${i}.fullName`] = 'Enter the attendee’s full name.';
            if (!emailPattern.test(a.email.trim()))
                problems[`attendees.${i}.email`] = 'Enter a valid email address.';
        }
        if (a.phone.trim() !== '' && !phonePattern.test(a.phone.trim()))
            problems[`attendees.${i}.phone`] =
                'Enter digits, optionally starting with + and a country code.';
        for (const q of form.questions) {
            const problem = answerProblem(q, a.answers[q.id]);
            if (problem) problems[`attendees.${i}.answers.${q.id}`] = problem;
        }
    });
    return problems;
}

function answersFor(a: AttendeeValues, questions: AttendeeQuestion[]): AnswerRequest[] {
    return questions.flatMap((q): AnswerRequest[] => {
        const value = a.answers[q.id];
        if (q.type === 'MultipleChoice')
            return Array.isArray(value) && value.length > 0
                ? [{ questionId: q.id, values: value }]
                : [];
        if (q.type === 'Checkbox') return value === true ? [{ questionId: q.id, value: true }] : [];
        return typeof value === 'string' && value.trim() !== ''
            ? [{ questionId: q.id, value: value.trim() }]
            : [];
    });
}

/** The attendees part of the booking request. Booker only with nothing to add sends none at all. */
export function toAttendeeRequests(
    values: CheckoutValues,
    form: PublicAttendeeForm,
): AttendeeRequest[] {
    const clean = (text: string): string | undefined =>
        text.trim() === '' ? undefined : text.trim();
    if (form.attendeeDetails === 'BookerOnly') {
        const lead = values.attendees[0];
        if (
            !lead ||
            (!values.someoneElse && form.questions.length === 0 && lead.phone.trim() === '')
        )
            return [];
        return [
            {
                lineIndex: 0,
                fullName: values.someoneElse ? clean(lead.fullName) : undefined,
                email: values.someoneElse ? clean(lead.email) : undefined,
                phone: clean(lead.phone),
                answers: answersFor(lead, form.questions),
            },
        ];
    }
    return values.attendees.map((a) => ({
        lineIndex: a.lineIndex,
        fullName: clean(a.fullName),
        email: clean(a.email),
        phone: clean(a.phone),
        answers: answersFor(a, form.questions),
    }));
}

/** The server names fields "attendees[1].answers.<id>"; the form calls it "attendees.1.answers.<id>". */
export const toFormPath = (serverField: string): string => serverField.replace(/\[(\d+)\]/g, '.$1');
