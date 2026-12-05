import { Box, Typography } from '@mui/material';
import React from 'react';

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
            borderRadius: 2,
            p: 2.5,
            bgcolor: 'background.paper',
            minWidth: 0,
        }}
    >
        <Typography variant='body2' color='text.secondary' component='h3'>
            {label}
        </Typography>
        <Typography
            sx={{
                fontSize: { xs: '1.5rem', sm: '1.9rem' },
                fontWeight: 600,
                lineHeight: 1.2,
                mt: 0.5,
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
