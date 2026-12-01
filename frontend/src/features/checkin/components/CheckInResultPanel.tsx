import CancelOutlined from '@mui/icons-material/CancelOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import ErrorOutline from '@mui/icons-material/ErrorOutline';
import { Box, Stack, Typography } from '@mui/material';
import React from 'react';
import { outcomeHeadlines, outcomeTone, timeAt } from '../helpers/checkInText';
import type { CheckInResult } from '../types';

const icons = { success: CheckCircleOutlined, warning: ErrorOutline, error: CancelOutlined };

/**
 * The answer for the person at the door, readable at arm's length: colour, an icon and a one-word
 * headline say it before anyone reads the details (never colour alone).
 */
export const CheckInResultPanel: React.FC<{ result: CheckInResult | null; timeZoneId: string }> = ({
    result,
    timeZoneId,
}) => {
    if (!result) {
        return (
            <Box
                role='status'
                sx={{
                    border: 2,
                    borderStyle: 'dashed',
                    borderColor: 'divider',
                    borderRadius: 2,
                    p: 3,
                    minHeight: 148,
                }}
            >
                <Typography variant='h5' component='p'>
                    Ready
                </Typography>
                <Typography color='text.secondary'>
                    Scan a ticket's QR code, or find the person below.
                </Typography>
            </Box>
        );
    }

    const tone = outcomeTone(result.outcome);
    const Icon = icons[tone];
    const { ticket, checkIn } = result;
    return (
        <Box
            role={tone === 'success' ? 'status' : 'alert'}
            aria-live='assertive'
            sx={{
                borderRadius: 2,
                p: 3,
                minHeight: 148,
                bgcolor: `${tone}.main`,
                color: `${tone}.contrastText`,
            }}
        >
            <Stack direction='row' spacing={2} alignItems='flex-start'>
                <Icon sx={{ fontSize: 48, flexShrink: 0 }} aria-hidden />
                <Stack spacing={0.5} sx={{ minWidth: 0 }}>
                    <Typography
                        variant='h4'
                        component='p'
                        sx={{ fontWeight: 700, lineHeight: 1.1 }}
                    >
                        {outcomeHeadlines[result.outcome]}
                    </Typography>
                    {ticket ? (
                        <Typography sx={{ fontSize: '1.15rem', fontWeight: 600 }}>
                            {ticket.attendeeName}, {ticket.admission}
                        </Typography>
                    ) : null}
                    <Typography>
                        {result.outcome === 'AlreadyCheckedIn' && checkIn
                            ? `Checked in at ${timeAt(checkIn.checkedInAtUtc, timeZoneId)} by ${checkIn.checkedInBy}.`
                            : result.message}
                    </Typography>
                    {ticket ? (
                        <Typography variant='body2' sx={{ opacity: 0.9 }}>
                            Ticket {ticket.code}, booking {ticket.bookingNumber}
                        </Typography>
                    ) : null}
                </Stack>
            </Stack>
        </Box>
    );
};

export default CheckInResultPanel;
