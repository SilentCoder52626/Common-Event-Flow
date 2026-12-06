import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import {
    Alert,
    Box,
    Button,
    Checkbox,
    Divider,
    FormControlLabel,
    Paper,
    Skeleton,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import React, { useState } from 'react';
import { type FieldErrors, type Resolver, useForm, useWatch } from 'react-hook-form';
import { ButtonLink } from '~components/ButtonLink/ButtonLink';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { EmptyState } from '~components/EmptyState/EmptyState';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useAuth } from '@/hooks/useAuth';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { eventsApi, eventsQueryKeys } from '~features/events/api/eventsApi';
import { formatEventTimeRange } from '~features/organizer/helpers/eventTime';
import { modeLabels } from '~features/organizer/helpers/eventLabels';
import { bookingKeys, bookingsApi } from '../api/bookingsApi';
import { placesLabel } from '../helpers/bookingLabels';
import {
    checkoutProblems,
    initialCheckout,
    toAttendeeRequests,
    toFormPath,
    type CheckoutValues,
} from '../helpers/checkout';
import { placesIn } from '../helpers/selection';
import type { PublicAttendeeForm, SelectedLine } from '../types';
import { AttendeeFields } from './AttendeeFields';
import { BookingSteps } from './BookingSteps';
import { OrderSummary } from './OrderSummary';

/** Nests flat "attendees.1.email" problems the way react-hook-form expects them. */
function toFieldErrors(problems: Record<string, string>): FieldErrors<CheckoutValues> {
    const root: Record<string, unknown> = {};
    for (const [path, message] of Object.entries(problems)) {
        const parts = path.split('.');
        let node = root;
        parts.forEach((part, i) => {
            if (i === parts.length - 1) {
                node[part] = { type: 'validate', message };
            } else {
                node[part] ??= {};
                node = node[part] as Record<string, unknown>;
            }
        });
    }
    return root as FieldErrors<CheckoutValues>;
}

const resolverFor =
    (form: PublicAttendeeForm): Resolver<CheckoutValues> =>
    (values) => {
        const problems = checkoutProblems(values, form);
        return Object.keys(problems).length === 0
            ? { values, errors: {} }
            : { values: {}, errors: toFieldErrors(problems) };
    };

/** What a line is called in attendee headings: the description from the quote. */
const placeTitle = (
    form: PublicAttendeeForm,
    lineNames: string[],
    lineIndex: number,
    n: number,
): string =>
    form.attendeeDetails === 'EveryAttendee'
        ? `Attendee ${n}, ${lineNames[lineIndex] ?? 'place'}`
        : 'Lead attendee';

const Checkout: React.FC<{ slug: string; lines: SelectedLine[] }> = ({ slug, lines }) => {
    const { user } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data: event } = useSuspenseQuery({
        queryKey: eventsQueryKeys.page(slug),
        queryFn: () => eventsApi.getBySlug(slug),
    });
    const { data: form } = useSuspenseQuery({
        queryKey: bookingKeys.attendeeForm(event.id),
        queryFn: () => bookingsApi.getAttendeeForm(event.id),
    });
    const quote = useQuery({
        queryKey: bookingKeys.quote(event.id, lines),
        queryFn: () => bookingsApi.quote(event.id, lines),
    });
    // One key per checkout: a retry after a lost response returns the booking already made.
    const [idempotencyKey] = useState(() => crypto.randomUUID());
    const booker = { name: user?.name ?? '', email: user?.email ?? '' };

    const { register, control, handleSubmit, setError, formState } = useForm<CheckoutValues>({
        defaultValues: initialCheckout(form, lines, booker),
        resolver: resolverFor(form),
    });
    const someoneElse = useWatch({ control, name: 'someoneElse' });

    const book = useMutation({
        mutationFn: (values: CheckoutValues) =>
            bookingsApi.create(
                { eventId: event.id, lines, attendees: toAttendeeRequests(values, form) },
                idempotencyKey,
            ),
        onSuccess: async (booking) => {
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: bookingKeys.all }),
                queryClient.invalidateQueries({ queryKey: eventsQueryKeys.availability(event.id) }),
            ]);
            showSuccess(booking.status === 'Confirmed' ? 'Booked.' : 'Places reserved.');
            await navigate({
                to: '/bookings/$bookingId',
                params: { bookingId: booking.id },
                replace: true,
            });
        },
        onError: (error) => {
            for (const [field, messages] of Object.entries(toApiError(error).fieldErrors)) {
                if (field.startsWith('attendees')) {
                    setError(toFormPath(field) as `attendees.${number}.email`, {
                        type: 'server',
                        message: messages.join(' '),
                    });
                }
            }
        },
    });
    const serverProblems = book.error
        ? Object.entries(toApiError(book.error).fieldErrors)
              .filter(([field]) => !field.startsWith('attendees'))
              .flatMap(([, m]) => m)
        : [];

    const lineNames = (quote.data?.lines ?? []).map((l) => l.description);
    const placeNumbers =
        form.attendeeDetails === 'EveryAttendee'
            ? lines.flatMap((l, i) => Array.from({ length: l.quantity }, () => i))
            : [0];
    const paid = quote.data?.paymentRequired ?? false;
    const places = placesIn(lines);
    const changeSelection = (
        <ButtonLink to='/events/$slug' params={{ slug }} size='small'>
            Change selection
        </ButtonLink>
    );

    return (
        <Box
            component='form'
            noValidate
            onSubmit={handleSubmit((values) => book.mutate(values))}
            sx={{
                display: 'grid',
                gap: { xs: 3, md: 6 },
                gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'minmax(0, 1fr) 380px' },
                alignItems: 'start',
            }}
        >
            <Stack spacing={4} sx={{ minWidth: 0 }}>
                <BookingSteps current='details' paid={paid} />
                <Stack spacing={1}>
                    <Typography variant='h1' sx={{ overflowWrap: 'anywhere' }}>
                        Book {event.title}
                    </Typography>
                    <Typography color='text.secondary'>
                        {formatEventTimeRange(
                            event.startsAt.utc,
                            event.endsAt.utc,
                            event.timeZoneId,
                        )}
                    </Typography>
                    <Typography color='text.secondary'>
                        {event.mode === 'Online'
                            ? 'Online'
                            : event.venue
                              ? `${event.venue.venueName}, ${event.venue.city}`
                              : modeLabels[event.mode]}
                    </Typography>
                </Stack>

                {book.error ? (
                    <Stack spacing={1}>
                        <ApiErrorAlert
                            error={book.error}
                            action={serverProblems.length > 0 ? changeSelection : undefined}
                        />
                        {serverProblems.length > 0 ? (
                            <Box component='ul' sx={{ m: 0, pl: 3 }}>
                                {serverProblems.map((p) => (
                                    <Typography component='li' key={p} variant='body2'>
                                        {p}
                                    </Typography>
                                ))}
                            </Box>
                        ) : null}
                    </Stack>
                ) : null}

                {form.attendeeDetails === 'BookerOnly' ? (
                    <Paper
                        component='section'
                        variant='outlined'
                        aria-labelledby='who-heading'
                        sx={{
                            p: { xs: 2.5, sm: 3.5 },
                            display: 'flex',
                            flexDirection: 'column',
                            gap: 2,
                        }}
                    >
                        <Typography id='who-heading' variant='h4' component='h2'>
                            Who is attending
                        </Typography>
                        {someoneElse ? null : (
                            <Typography>
                                {places === 1 ? 'The place is' : `All ${places} places are`} booked
                                in your name, {booker.name} ({booker.email}).
                            </Typography>
                        )}
                        <FormControlLabel
                            control={<Checkbox {...register('someoneElse')} />}
                            label='I am booking for someone else'
                        />
                        <AttendeeFields
                            index={0}
                            questions={form.questions}
                            askPerson={someoneElse}
                            control={control}
                            register={register}
                            errors={formState.errors}
                        />
                    </Paper>
                ) : (
                    <Paper
                        component='section'
                        variant='outlined'
                        aria-labelledby='who-heading'
                        sx={{
                            p: { xs: 2.5, sm: 3.5 },
                            display: 'flex',
                            flexDirection: 'column',
                            gap: 3,
                        }}
                    >
                        <Stack spacing={0.5}>
                            <Typography id='who-heading' variant='h4' component='h2'>
                                Who is attending
                            </Typography>
                            <Typography color='text.secondary'>
                                The organizer needs the details of each person. Each gets their own
                                ticket by email.
                            </Typography>
                        </Stack>
                        {placeNumbers.map((lineIndex, i) => (
                            <Stack
                                key={i}
                                component='fieldset'
                                spacing={2}
                                sx={{ border: 0, p: 0, m: 0 }}
                            >
                                <Typography
                                    component='legend'
                                    variant='subtitle1'
                                    sx={{ fontWeight: 600, mb: 1.5 }}
                                >
                                    {placeTitle(form, lineNames, lineIndex, i + 1)}
                                </Typography>
                                <AttendeeFields
                                    index={i}
                                    questions={form.questions}
                                    askPerson
                                    control={control}
                                    register={register}
                                    errors={formState.errors}
                                />
                                {i < placeNumbers.length - 1 ? (
                                    <Divider sx={{ pt: 1, borderStyle: 'dashed' }} />
                                ) : null}
                            </Stack>
                        ))}
                    </Paper>
                )}
            </Stack>

            <Paper
                component='aside'
                aria-label='Order summary'
                variant='outlined'
                sx={{
                    p: { xs: 2.5, sm: 3 },
                    position: { md: 'sticky' },
                    top: { md: 92 },
                    boxShadow: 2,
                }}
            >
                <Stack spacing={2.5}>
                    <Stack direction='row' justifyContent='space-between' alignItems='baseline'>
                        <Typography variant='h4' component='h2'>
                            Order summary
                        </Typography>
                        {changeSelection}
                    </Stack>
                    {quote.isPending ? (
                        <Stack spacing={1} aria-label='Working out the total'>
                            <Skeleton />
                            <Skeleton />
                            <Skeleton width='50%' />
                        </Stack>
                    ) : quote.error ? (
                        <Alert severity='warning' role='status'>
                            {toApiError(quote.error).message} Change your selection to continue.
                        </Alert>
                    ) : (
                        <OrderSummary quote={quote.data} />
                    )}
                    {event.policy || paid ? (
                        <Stack
                            spacing={1}
                            sx={{ p: 1.75, borderRadius: 1.5, bgcolor: 'action.hover' }}
                        >
                            {event.policy ? (
                                <Typography variant='body2' color='text.secondary'>
                                    {event.policy.summary}
                                </Typography>
                            ) : null}
                            {paid ? (
                                <Typography variant='body2' color='text.secondary'>
                                    Your places are held for a short time while you pay.
                                </Typography>
                            ) : null}
                        </Stack>
                    ) : null}
                    <Button
                        type='submit'
                        variant='contained'
                        size='large'
                        disabled={book.isPending || !quote.data}
                    >
                        {book.isPending
                            ? 'Booking…'
                            : `${paid ? 'Reserve' : 'Book'} ${placesLabel(places)}`}
                    </Button>
                </Stack>
            </Paper>
        </Box>
    );
};

/** Checkout (FR-BKG-02/03): who is attending, answers to the organizer's questions, and the server's total. */
export const CheckoutPage: React.FC<{ slug: string; lines: SelectedLine[] }> = ({ slug, lines }) =>
    lines.length === 0 ? (
        <EmptyState
            level={1}
            icon={<ConfirmationNumberOutlined />}
            title='Nothing selected'
            description='Choose tickets or a time on the event page first.'
            actions={
                <ButtonLink to='/events/$slug' params={{ slug }} variant='contained'>
                    Back to the event
                </ButtonLink>
            }
        />
    ) : (
        <QueryErrorBoundary fallbackTitle='Could not open checkout.'>
            <SuspenseLoader minHeight={320} label='Opening checkout'>
                <Checkout slug={slug} lines={lines} />
            </SuspenseLoader>
        </QueryErrorBoundary>
    );

export default CheckoutPage;
