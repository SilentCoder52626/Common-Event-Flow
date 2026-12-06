import { Box, Typography } from '@mui/material';
import React from 'react';
import { fonts } from '@/theme/tokens';

interface StatTileProps {
    label: string;
    value: string;
    /** One quiet line of context under the value. */
    detail?: string;
}

/** A headline figure (label, value, context). Values use proportional figures at this size. */
export const StatTile: React.FC<StatTileProps> = ({ label, value, detail }) => (
    <Box
        sx={{
            border: 1,
            borderColor: 'divider',
            borderRadius: 3.5,
            p: { xs: 2, sm: 2.5 },
            bgcolor: 'background.paper',
            minWidth: 0,
        }}
    >
        <Typography
            variant='body2'
            color='text.secondary'
            component='h3'
            sx={{ fontWeight: 600, fontSize: '0.8125rem' }}
        >
            {label}
        </Typography>
        <Typography
            sx={{
                fontFamily: fonts.serif,
                fontSize: { xs: '1.875rem', sm: '2.375rem' },
                fontWeight: 400,
                lineHeight: 1.1,
                letterSpacing: '-0.01em',
                mt: 1,
                // Amounts wrap at the space ("NPR" / "1,250.00"), never inside the number;
                // only something that fits nowhere breaks anywhere.
                overflowWrap: 'break-word',
            }}
        >
            {value}
        </Typography>
        {detail ? (
            <Typography variant='body2' color='text.secondary' sx={{ mt: 0.5 }}>
                {detail}
            </Typography>
        ) : null}
    </Box>
);

export default StatTile;
