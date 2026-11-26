import AddPhotoAlternateOutlined from '@mui/icons-material/AddPhotoAlternateOutlined';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import {
    Alert,
    Box,
    Button,
    IconButton,
    ImageList,
    ImageListItem,
    ImageListItemBar,
    Stack,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, { useRef, useState } from 'react';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { organizerEventKeys } from '../api/organizerEventsApi';
import { eventMediaApi } from '../api/eventMediaApi';
import { imageProblem, ImageLimits } from '../helpers/mediaRules';
import type { OrganizerEvent } from '../types';
import { FormSection } from './EventDetailsForm';

/** A button that opens the file picker for one image. */
const PickImage: React.FC<{
    label: string;
    disabled: boolean;
    onPick: (file: File) => void;
    variant?: 'contained' | 'outlined';
}> = ({ label, disabled, onPick, variant = 'outlined' }) => {
    const input = useRef<HTMLInputElement>(null);
    return (
        <>
            <Button
                variant={variant}
                startIcon={<AddPhotoAlternateOutlined />}
                disabled={disabled}
                onClick={() => input.current?.click()}
            >
                {label}
            </Button>
            <input
                ref={input}
                type='file'
                accept={ImageLimits.accept}
                hidden
                aria-label={label}
                onChange={(e) => {
                    const file = e.target.files?.[0];
                    e.target.value = ''; // picking the same file again still triggers a change
                    if (file) onPick(file);
                }}
            />
        </>
    );
};

/** The cover image and the gallery shown on the public event page. */
export const MediaTab: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const [localProblem, setLocalProblem] = useState<string | null>(null);

    const refresh = (): Promise<void> =>
        queryClient.invalidateQueries({
            queryKey: organizerEventKeys.detail(event.id),
            exact: true,
        });
    const change = useMutation({
        mutationFn: async (
            action:
                | { kind: 'cover'; file: File }
                | { kind: 'gallery'; file: File }
                | { kind: 'removeCover' }
                | { kind: 'removeImage'; id: string },
        ) => {
            switch (action.kind) {
                case 'cover':
                    return eventMediaApi.setCover(event.id, action.file);
                case 'gallery':
                    return eventMediaApi.addToGallery(event.id, action.file);
                case 'removeCover':
                    return eventMediaApi.removeCover(event.id);
                case 'removeImage':
                    return eventMediaApi.removeFromGallery(event.id, action.id);
            }
        },
        onSuccess: async (_, action) => {
            await refresh();
            showSuccess(
                action.kind === 'cover'
                    ? 'Cover image saved.'
                    : action.kind === 'gallery'
                      ? 'Image added to the gallery.'
                      : 'Image removed.',
            );
        },
    });
    const upload = (kind: 'cover' | 'gallery', file: File): void => {
        const problem = imageProblem(file);
        setLocalProblem(problem);
        change.reset();
        if (!problem) change.mutate({ kind, file });
    };
    const busy = readOnly || change.isPending;
    const galleryFull = event.gallery.length >= ImageLimits.maxGallery;

    return (
        <Stack spacing={4}>
            <Typography variant='body2' color='text.secondary'>
                JPEG, PNG or WebP, up to 5 MB, at least {ImageLimits.minWidth}×
                {ImageLimits.minHeight} pixels.
            </Typography>
            {localProblem ? (
                <Alert severity='error' role='alert'>
                    {localProblem}
                </Alert>
            ) : null}
            <ApiErrorAlert error={change.error} title='The image could not be saved.' />
            {change.isPending ? (
                <Typography role='status' variant='body2'>
                    Uploading…
                </Typography>
            ) : null}

            <FormSection
                title='Cover image'
                hint='The large picture at the top of the event page and in listings.'
            >
                {event.coverImage ? (
                    <Box
                        component='img'
                        src={event.coverImage.url}
                        alt={`Cover image of ${event.title}`}
                        sx={{
                            width: '100%',
                            maxWidth: 640,
                            aspectRatio: '16 / 9',
                            objectFit: 'cover',
                            borderRadius: 1,
                        }}
                    />
                ) : (
                    <Typography color='text.secondary'>No cover image yet.</Typography>
                )}
                {readOnly ? null : (
                    <Stack direction='row' spacing={1.5}>
                        <PickImage
                            label={event.coverImage ? 'Replace cover' : 'Upload cover'}
                            variant='contained'
                            disabled={busy}
                            onPick={(file) => upload('cover', file)}
                        />
                        {event.coverImage ? (
                            <Button
                                color='error'
                                disabled={busy}
                                onClick={() => change.mutate({ kind: 'removeCover' })}
                            >
                                Remove cover
                            </Button>
                        ) : null}
                    </Stack>
                )}
            </FormSection>

            <FormSection
                title={`Gallery (${event.gallery.length} of ${ImageLimits.maxGallery})`}
                hint='More photos of the venue, speakers or past editions.'
            >
                {event.gallery.length > 0 ? (
                    <ImageList cols={3} gap={8} sx={{ m: 0 }} aria-label='Gallery images'>
                        {event.gallery.map((image, index) => (
                            <ImageListItem key={image.id}>
                                <img
                                    src={image.url}
                                    alt={`Gallery image ${index + 1} of ${event.title}`}
                                    loading='lazy'
                                    style={{
                                        aspectRatio: '4 / 3',
                                        objectFit: 'cover',
                                        borderRadius: 4,
                                    }}
                                />
                                {readOnly ? null : (
                                    <ImageListItemBar
                                        position='top'
                                        sx={{ background: 'transparent' }}
                                        actionIcon={
                                            <IconButton
                                                aria-label={`Remove gallery image ${index + 1}`}
                                                disabled={busy}
                                                onClick={() =>
                                                    change.mutate({
                                                        kind: 'removeImage',
                                                        id: image.id,
                                                    })
                                                }
                                                sx={{
                                                    bgcolor: 'background.paper',
                                                    m: 0.5,
                                                    '&:hover': { bgcolor: 'background.paper' },
                                                }}
                                                size='small'
                                            >
                                                <DeleteOutline fontSize='small' />
                                            </IconButton>
                                        }
                                    />
                                )}
                            </ImageListItem>
                        ))}
                    </ImageList>
                ) : (
                    <Typography color='text.secondary'>No gallery images yet.</Typography>
                )}
                {readOnly ? null : galleryFull ? (
                    <Typography variant='body2' color='text.secondary'>
                        The gallery is full. Remove an image to add another.
                    </Typography>
                ) : (
                    <Box>
                        <PickImage
                            label='Add to gallery'
                            disabled={busy}
                            onPick={(file) => upload('gallery', file)}
                        />
                    </Box>
                )}
            </FormSection>
        </Stack>
    );
};

export default MediaTab;
