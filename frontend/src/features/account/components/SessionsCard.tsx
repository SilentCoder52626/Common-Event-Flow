import Close from '@mui/icons-material/Close';
import DevicesOutlined from '@mui/icons-material/DevicesOutlined';
import {
    Box,
    Button,
    Card,
    CardContent,
    Chip,
    Dialog,
    DialogActions,
    DialogContent,
    DialogTitle,
    IconButton,
    List,
    ListItem,
    ListItemText,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React, { useState } from 'react';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { accountApi, accountQueryKeys } from '../api/accountApi';
import { describeDevice } from '../helpers/describeDevice';
import type { Session } from '../types';

const formatTime = (iso: string): string =>
    new Date(iso).toLocaleString(undefined, {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        timeZoneName: 'short',
    });

/** Signed-in devices (FR-ACC-07), with the option to sign any other device out. */
export const SessionsCard: React.FC = () => {
    const queryClient = useQueryClient();
    const { showSuccess, showError } = useMuiSnackbar();
    const [pending, setPending] = useState<Session | null>(null);
    const { data: sessions } = useSuspenseQuery({
        queryKey: accountQueryKeys.sessions,
        queryFn: accountApi.listSessions,
    });

    const revoke = useMutation({
        mutationFn: (sessionId: string) => accountApi.revokeSession(sessionId),
        onSuccess: async () => {
            setPending(null);
            showSuccess('Device signed out.');
            await queryClient.invalidateQueries({ queryKey: accountQueryKeys.sessions });
        },
        onError: (error) => showError(toApiError(error).message),
    });

    return (
        <Card>
            <CardContent>
                <Stack spacing={1}>
                    <Typography variant='h3' component='h2'>
                        Signed-in devices
                    </Typography>
                    <Typography variant='body2' color='text.secondary'>
                        Sign out any device you do not recognise. It stays signed in for up to 15
                        minutes more.
                    </Typography>
                </Stack>
                <List aria-label='Signed-in devices'>
                    {sessions.map((session) => (
                        <ListItem
                            key={session.id}
                            divider
                            disableGutters
                            secondaryAction={
                                session.isCurrent ? null : (
                                    <Button
                                        size='small'
                                        color='error'
                                        onClick={() => setPending(session)}
                                    >
                                        Sign out
                                    </Button>
                                )
                            }
                        >
                            <DevicesOutlined color='action' sx={{ mr: 2 }} aria-hidden />
                            <ListItemText
                                primary={
                                    <Box
                                        component='span'
                                        sx={{
                                            display: 'inline-flex',
                                            gap: 1,
                                            alignItems: 'center',
                                        }}
                                    >
                                        {describeDevice(session.userAgent)}
                                        {session.isCurrent ? (
                                            <Chip
                                                size='small'
                                                color='primary'
                                                label='This device'
                                            />
                                        ) : null}
                                    </Box>
                                }
                                secondary={`Last active ${formatTime(session.lastUsedAtUtc)}${session.ipAddress ? ` · ${session.ipAddress}` : ''}`}
                            />
                        </ListItem>
                    ))}
                </List>
            </CardContent>

            <Dialog
                open={pending !== null}
                onClose={() => setPending(null)}
                maxWidth='xs'
                fullWidth
            >
                <DialogTitle sx={{ pr: 6 }}>
                    Sign out this device?
                    <IconButton
                        aria-label='Close'
                        onClick={() => setPending(null)}
                        sx={{ position: 'absolute', right: 8, top: 8 }}
                    >
                        <Close />
                    </IconButton>
                </DialogTitle>
                <DialogContent>
                    <Typography>
                        {pending ? describeDevice(pending.userAgent) : null} will need to sign in
                        again.
                    </Typography>
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setPending(null)}>Cancel</Button>
                    <Button
                        color='error'
                        variant='contained'
                        disabled={revoke.isPending}
                        onClick={() => pending && revoke.mutate(pending.id)}
                    >
                        {revoke.isPending ? 'Signing out…' : 'Sign out device'}
                    </Button>
                </DialogActions>
            </Dialog>
        </Card>
    );
};

export default SessionsCard;
