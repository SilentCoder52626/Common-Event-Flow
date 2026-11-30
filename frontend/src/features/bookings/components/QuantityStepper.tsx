import AddRounded from '@mui/icons-material/AddRounded';
import RemoveRounded from '@mui/icons-material/RemoveRounded';
import { IconButton, Stack, Typography } from '@mui/material';
import React from 'react';

interface QuantityStepperProps {
    /** What is being counted, for screen readers: "General", "Workshop A". */
    name: string;
    value: number;
    canAdd: boolean;
    onAdd: () => void;
    onRemove: () => void;
    disabled?: boolean;
}

/** − n + with labelled buttons; the count is announced politely as it changes. */
export const QuantityStepper: React.FC<QuantityStepperProps> = ({
    name,
    value,
    canAdd,
    onAdd,
    onRemove,
    disabled = false,
}) => (
    <Stack
        direction='row'
        alignItems='center'
        spacing={0.5}
        role='group'
        aria-label={`${name}: number of places`}
    >
        <IconButton
            size='small'
            onClick={onRemove}
            disabled={disabled || value === 0}
            aria-label={`One fewer ${name}`}
            sx={{ border: 1, borderColor: 'divider' }}
        >
            <RemoveRounded fontSize='small' />
        </IconButton>
        <Typography
            component='output'
            aria-live='polite'
            sx={{
                minWidth: 28,
                textAlign: 'center',
                fontWeight: 600,
                fontVariantNumeric: 'tabular-nums',
            }}
        >
            {value}
        </Typography>
        <IconButton
            size='small'
            onClick={onAdd}
            disabled={disabled || !canAdd}
            aria-label={`One more ${name}`}
            sx={{ border: 1, borderColor: 'divider' }}
        >
            <AddRounded fontSize='small' />
        </IconButton>
    </Stack>
);

export default QuantityStepper;
