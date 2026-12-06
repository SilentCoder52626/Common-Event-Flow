import CheckRounded from '@mui/icons-material/CheckRounded';
import { Box, Stack, Typography } from '@mui/material';
import React from 'react';
import { visuallyHidden } from '@/lib/a11y';

export type BookingStep = 'choose' | 'details' | 'pay' | 'done';

const labels: Record<BookingStep, string> = {
    choose: 'Choose places',
    details: 'Your details',
    pay: 'Pay',
    done: 'Confirmation',
};

interface BookingStepsProps {
    current: BookingStep;
    /** Free bookings skip the payment step. */
    paid: boolean;
}

/**
 * Where the attendee is in booking: a real sequence, so the steps are numbered. Finished steps
 * show a tick, the current one is marked for assistive tech with aria-current.
 */
export const BookingSteps: React.FC<BookingStepsProps> = ({ current, paid }) => {
    const steps: BookingStep[] = paid
        ? ['choose', 'details', 'pay', 'done']
        : ['choose', 'details', 'done'];
    const at = steps.indexOf(current);
    return (
        <Box component='nav' aria-label='Booking progress'>
            <Stack
                component='ol'
                direction='row'
                spacing={{ xs: 1, sm: 1.5 }}
                alignItems='center'
                sx={{ m: 0, p: 0, listStyle: 'none', flexWrap: 'wrap', rowGap: 1 }}
            >
                {steps.map((step, i) => {
                    const done = i < at || (step === 'done' && current === 'done');
                    const now = i === at && !done;
                    return (
                        <Stack
                            key={step}
                            component='li'
                            direction='row'
                            spacing={1}
                            alignItems='center'
                            aria-current={now ? 'step' : undefined}
                        >
                            <Box
                                aria-hidden
                                sx={{
                                    width: 24,
                                    height: 24,
                                    borderRadius: '50%',
                                    display: 'grid',
                                    placeItems: 'center',
                                    fontSize: '0.75rem',
                                    fontWeight: 700,
                                    border: 1,
                                    borderColor: done || now ? 'text.primary' : 'divider',
                                    bgcolor: done || now ? 'text.primary' : 'transparent',
                                    color: done || now ? 'background.paper' : 'text.secondary',
                                }}
                            >
                                {done ? <CheckRounded sx={{ fontSize: 16 }} /> : i + 1}
                            </Box>
                            <Typography
                                variant='body2'
                                sx={{
                                    fontWeight: now ? 600 : 500,
                                    color: done || now ? 'text.primary' : 'text.secondary',
                                    // Phones show only the current step's name; the others stay
                                    // readable to screen readers.
                                    ...(now
                                        ? {}
                                        : { '@media (max-width: 599.95px)': visuallyHidden }),
                                }}
                            >
                                {labels[step]}
                                {done ? (
                                    <Box component='span' sx={visuallyHidden}>
                                        , done
                                    </Box>
                                ) : null}
                            </Typography>
                            {i < steps.length - 1 ? (
                                <Box
                                    aria-hidden
                                    sx={{
                                        width: { xs: 12, sm: 28 },
                                        borderTop: '1px dashed',
                                        borderColor: 'divider',
                                    }}
                                />
                            ) : null}
                        </Stack>
                    );
                })}
            </Stack>
        </Box>
    );
};

export default BookingSteps;
