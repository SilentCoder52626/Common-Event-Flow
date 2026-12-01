import QrCodeScannerOutlined from '@mui/icons-material/QrCodeScannerOutlined';
import { Alert, Box, Button, Stack, Typography } from '@mui/material';
import React from 'react';
import { useQrScanner } from '../hooks/useQrScanner';

const notes: Partial<Record<string, string>> = {
    denied: 'Camera access was blocked. Allow it in the browser’s site settings, or check people in by name or code below.',
    unavailable: 'No camera is available on this device. Check people in by name or code below.',
    error: 'The camera could not start. Try again, or check people in by name or code below.',
};

/** The device camera, scanning tickets until stopped. Paused while a scan is being checked. */
export const ScannerPanel: React.FC<{ onScan: (text: string) => void; paused: boolean }> = ({
    onScan,
    paused,
}) => {
    const { videoRef, state, start, stop } = useQrScanner(onScan, paused);
    const live = state === 'scanning' || state === 'starting';

    return (
        <Stack component='section' spacing={1.5} aria-labelledby='scan-heading'>
            <Typography id='scan-heading' variant='h5' component='h2'>
                Scan
            </Typography>
            <Box
                sx={{
                    position: 'relative',
                    width: '100%',
                    aspectRatio: '4 / 3',
                    bgcolor: 'grey.900',
                    borderRadius: 2,
                    overflow: 'hidden',
                    display: live ? 'block' : 'none',
                }}
            >
                <Box
                    component='video'
                    ref={videoRef}
                    muted
                    playsInline
                    aria-label='Camera view'
                    sx={{ width: '100%', height: '100%', objectFit: 'cover', display: 'block' }}
                />
                {/* Where to hold the code. */}
                <Box
                    aria-hidden
                    sx={{
                        position: 'absolute',
                        inset: '15% 25%',
                        border: 3,
                        borderColor: paused ? 'warning.light' : 'common.white',
                        borderRadius: 2,
                        boxShadow: '0 0 0 100vmax rgba(0, 0, 0, 0.35)',
                    }}
                />
            </Box>
            {notes[state] ? <Alert severity='warning'>{notes[state]}</Alert> : null}
            <Stack direction='row' spacing={1.5}>
                {live ? (
                    <Button variant='outlined' onClick={stop}>
                        Stop camera
                    </Button>
                ) : (
                    <Button
                        variant='contained'
                        size='large'
                        startIcon={<QrCodeScannerOutlined />}
                        onClick={() => void start()}
                    >
                        Start scanning
                    </Button>
                )}
            </Stack>
        </Stack>
    );
};

export default ScannerPanel;
