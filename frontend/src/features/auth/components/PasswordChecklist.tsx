import CheckCircle from '@mui/icons-material/CheckCircle';
import RadioButtonUnchecked from '@mui/icons-material/RadioButtonUnchecked';
import { Box, List, ListItem, ListItemIcon, ListItemText } from '@mui/material';
import React from 'react';
import { passwordRules } from '../helpers/passwordPolicy';

/**
 * Live password requirements. Each rule shows an icon *and* text ("met"/"not met" for screen
 * readers), never colour alone (PRD §10.5).
 */
export const PasswordChecklist: React.FC<{ password: string; id?: string }> = ({
    password,
    id,
}) => (
    <List dense disablePadding id={id} aria-label='Password requirements'>
        {passwordRules.map((rule) => {
            const met = rule.test(password);
            return (
                <ListItem key={rule.id} disableGutters sx={{ py: 0 }}>
                    <ListItemIcon sx={{ minWidth: 28 }}>
                        {met ? (
                            <CheckCircle fontSize='small' color='success' aria-hidden />
                        ) : (
                            <RadioButtonUnchecked fontSize='small' color='disabled' aria-hidden />
                        )}
                    </ListItemIcon>
                    <ListItemText
                        primary={
                            <>
                                {rule.label}
                                <Box component='span' sx={visuallyHidden}>
                                    {met ? ' (met)' : ' (not met)'}
                                </Box>
                            </>
                        }
                        slotProps={{
                            primary: {
                                variant: 'body2',
                                color: met ? 'text.primary' : 'text.secondary',
                            },
                        }}
                    />
                </ListItem>
            );
        })}
    </List>
);

const visuallyHidden = {
    position: 'absolute',
    width: 1,
    height: 1,
    overflow: 'hidden',
    clip: 'rect(0 0 0 0)',
    whiteSpace: 'nowrap',
} as const;

export default PasswordChecklist;
