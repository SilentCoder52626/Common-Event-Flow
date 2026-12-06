import AddRounded from '@mui/icons-material/AddRounded';
import RemoveRounded from '@mui/icons-material/RemoveRounded';
import { IconButton, Stack, Typography } from '@mui/material';
import type { SxProps, Theme } from '@mui/material';
import React from 'react';

/** 40px round targets with a visible edge, so the control reads as a control at a glance. */
const buttonSx: SxProps<Theme> = {
    width: 40,
    height: 40,
    border: 1,
    borderColor: 'text.secondary',
    color: 'text.primary',
    '&:hover': { bgcolor: 'action.hover', borderColor: 'text.primary' },
    '&.Mui-disabled': { borderColor: 'divider' },
};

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
            onClick={onRemove}
            disabled={disabled || value === 0}
            aria-label={`One fewer ${name}`}
            sx={buttonSx}
        >
            <RemoveRounded fontSize='small' />
        </IconButton>
        <Typography
            component='output'
            aria-live='polite'
            sx={{
                minWidth: 32,
                fontSize: '1.0625rem',
                textAlign: 'center',
                fontWeight: 600,
                fontVariantNumeric: 'tabular-nums',
            }}
        >
            {value}
        </Typography>
        <IconButton
            onClick={onAdd}
            disabled={disabled || !canAdd}
            aria-label={`One more ${name}`}
            sx={buttonSx}
        >
            <AddRounded fontSize='small' />
        </IconButton>
    </Stack>
);

export default QuantityStepper;
