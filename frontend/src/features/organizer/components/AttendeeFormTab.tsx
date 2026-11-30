import { zodResolver } from '@hookform/resolvers/zod';
import AddOutlined from '@mui/icons-material/AddOutlined';
import ArrowDownwardRounded from '@mui/icons-material/ArrowDownwardRounded';
import ArrowUpwardRounded from '@mui/icons-material/ArrowUpwardRounded';
import CloseRounded from '@mui/icons-material/CloseRounded';
import DeleteOutlineRounded from '@mui/icons-material/DeleteOutlineRounded';
import {
    Box,
    Button,
    FormControl,
    FormControlLabel,
    FormHelperText,
    IconButton,
    MenuItem,
    Radio,
    RadioGroup,
    Stack,
    Switch,
    TextField,
    Tooltip,
    Typography,
} from '@mui/material';
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React from 'react';
import {
    Controller,
    type Control,
    type FieldErrors,
    type UseFormRegister,
    useFieldArray,
    useForm,
    useWatch,
} from 'react-hook-form';
import { ApiErrorAlert } from '~components/ApiErrorAlert/ApiErrorAlert';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { useMuiSnackbar } from '@/hooks/useMuiSnackbar';
import { toApiError } from '@/lib/apiError';
import { bookingKeys } from '~features/bookings/api/bookingsApi';
import { attendeeFormApi, attendeeFormKeys } from '../api/attendeeFormApi';
import {
    type AttendeeFormValues,
    attendeeFormSchema,
    FormLimits,
    formValuesFrom,
    hasChoices,
    newQuestion,
    questionTypeOptions,
    serverPath,
    toRequest,
} from '../helpers/attendeeFormBuilder';
import type { OrganizerEvent } from '../types';
import { FormSection } from './EventDetailsForm';
import { StaleVersionAlert } from './StaleVersionAlert';

interface EditorProps {
    index: number;
    control: Control<AttendeeFormValues>;
    register: UseFormRegister<AttendeeFormValues>;
    errors: FieldErrors<AttendeeFormValues>;
    readOnly: boolean;
}

/** A choice question's choices: one field each, added and removed in place. */
const ChoicesEditor: React.FC<EditorProps> = ({ index, control, register, errors, readOnly }) => {
    const { fields, append, remove } = useFieldArray({
        control,
        name: `questions.${index}.options`,
    });
    const own = errors.questions?.[index]?.options;
    const listMessage = own?.message ?? own?.root?.message;
    return (
        <Stack spacing={1}>
            <Typography variant='body2' sx={{ fontWeight: 600 }}>
                Choices
            </Typography>
            {fields.map((field, i) => (
                <Stack key={field.id} direction='row' spacing={1} alignItems='flex-start'>
                    <TextField
                        size='small'
                        fullWidth
                        label={`Choice ${i + 1}`}
                        {...register(`questions.${index}.options.${i}.value`)}
                        error={Boolean(own?.[i]?.value)}
                        helperText={own?.[i]?.value?.message}
                        slotProps={{ htmlInput: { maxLength: FormLimits.optionMax } }}
                    />
                    {readOnly ? null : (
                        <IconButton
                            aria-label={`Remove choice ${i + 1}`}
                            onClick={() => remove(i)}
                            sx={{ mt: 0.5 }}
                        >
                            <CloseRounded fontSize='small' />
                        </IconButton>
                    )}
                </Stack>
            ))}
            {listMessage ? <FormHelperText error>{listMessage}</FormHelperText> : null}
            {readOnly ? null : (
                <Button
                    size='small'
                    startIcon={<AddOutlined />}
                    onClick={() => append({ value: '' })}
                    disabled={fields.length >= FormLimits.maxOptions}
                    sx={{ alignSelf: 'flex-start' }}
                >
                    Add choice
                </Button>
            )}
        </Stack>
    );
};

const QuestionEditor: React.FC<
    EditorProps & { count: number; onMove: (to: number) => void; onRemove: () => void }
> = ({ index, count, control, register, errors, readOnly, onMove, onRemove }) => {
    const type = useWatch({ control, name: `questions.${index}.type` });
    const own = errors.questions?.[index];
    const n = index + 1;
    return (
        <Stack
            component='li'
            spacing={2}
            sx={{
                listStyle: 'none',
                p: { xs: 2, sm: 2.5 },
                border: 1,
                borderColor: 'divider',
                borderRadius: 1,
            }}
        >
            <Stack direction='row' alignItems='center' spacing={1}>
                <Typography variant='subtitle1' component='h3' sx={{ fontWeight: 600, flex: 1 }}>
                    Question {n}
                </Typography>
                {readOnly ? null : (
                    <>
                        <Tooltip title='Move up'>
                            <span>
                                <IconButton
                                    aria-label={`Move question ${n} up`}
                                    disabled={index === 0}
                                    onClick={() => onMove(index - 1)}
                                >
                                    <ArrowUpwardRounded fontSize='small' />
                                </IconButton>
                            </span>
                        </Tooltip>
                        <Tooltip title='Move down'>
                            <span>
                                <IconButton
                                    aria-label={`Move question ${n} down`}
                                    disabled={index === count - 1}
                                    onClick={() => onMove(index + 1)}
                                >
                                    <ArrowDownwardRounded fontSize='small' />
                                </IconButton>
                            </span>
                        </Tooltip>
                        <Tooltip title='Remove'>
                            <IconButton aria-label={`Remove question ${n}`} onClick={onRemove}>
                                <DeleteOutlineRounded fontSize='small' />
                            </IconButton>
                        </Tooltip>
                    </>
                )}
            </Stack>

            <TextField
                label='Question'
                placeholder='For example: T-shirt size'
                {...register(`questions.${index}.label`)}
                error={Boolean(own?.label)}
                helperText={own?.label?.message}
                slotProps={{ htmlInput: { maxLength: FormLimits.labelMax } }}
            />
            <Stack
                direction={{ xs: 'column', sm: 'row' }}
                spacing={2}
                alignItems={{ sm: 'center' }}
            >
                <Controller
                    control={control}
                    name={`questions.${index}.type`}
                    render={({ field }) => (
                        <TextField
                            select
                            label='Answer type'
                            {...field}
                            error={Boolean(own?.type)}
                            helperText={own?.type?.message}
                            sx={{ minWidth: 240 }}
                        >
                            {questionTypeOptions.map((o) => (
                                <MenuItem key={o.value} value={o.value}>
                                    {o.label}
                                </MenuItem>
                            ))}
                        </TextField>
                    )}
                />
                <Controller
                    control={control}
                    name={`questions.${index}.isRequired`}
                    render={({ field }) => (
                        <FormControlLabel
                            control={
                                <Switch
                                    checked={field.value}
                                    onChange={(_, on) => field.onChange(on)}
                                    disabled={readOnly}
                                />
                            }
                            label={type === 'Checkbox' ? 'Must be ticked' : 'Required'}
                        />
                    )}
                />
            </Stack>
            <TextField
                label='Help text (optional)'
                {...register(`questions.${index}.helpText`)}
                error={Boolean(own?.helpText)}
                helperText={own?.helpText?.message ?? 'Shown under the question.'}
                slotProps={{ htmlInput: { maxLength: FormLimits.helpMax } }}
            />
            {hasChoices(type) ? (
                <ChoicesEditor
                    index={index}
                    control={control}
                    register={register}
                    errors={errors}
                    readOnly={readOnly}
                />
            ) : null}
            {type === 'Number' ? (
                <Stack direction='row' spacing={2}>
                    <TextField
                        label='Lowest (optional)'
                        inputMode='decimal'
                        {...register(`questions.${index}.minValue`)}
                        error={Boolean(own?.minValue)}
                        helperText={own?.minValue?.message}
                        sx={{ maxWidth: 200 }}
                    />
                    <TextField
                        label='Highest (optional)'
                        inputMode='decimal'
                        {...register(`questions.${index}.maxValue`)}
                        error={Boolean(own?.maxValue)}
                        helperText={own?.maxValue?.message}
                        sx={{ maxWidth: 200 }}
                    />
                </Stack>
            ) : null}
        </Stack>
    );
};

const Builder: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({ event, readOnly }) => {
    const queryClient = useQueryClient();
    const { showSuccess } = useMuiSnackbar();
    const { data: saved } = useSuspenseQuery({
        queryKey: attendeeFormKeys.detail(event.id),
        queryFn: () => attendeeFormApi.get(event.id),
    });
    const {
        control,
        register,
        handleSubmit,
        setError,
        formState: { errors, isDirty },
    } = useForm<AttendeeFormValues>({
        resolver: zodResolver(attendeeFormSchema),
        values: formValuesFrom(saved),
        disabled: readOnly,
    });
    const { fields, append, remove, move } = useFieldArray({
        control,
        name: 'questions',
        keyName: 'key',
    });

    const save = useMutation({
        mutationFn: (values: AttendeeFormValues) =>
            attendeeFormApi.replace(event.id, toRequest(values, saved.version)),
        onSuccess: async (form) => {
            queryClient.setQueryData(attendeeFormKeys.detail(event.id), form);
            await queryClient.invalidateQueries({ queryKey: bookingKeys.attendeeForm(event.id) });
            showSuccess('Attendee form saved. New bookings use it.');
        },
        onError: (error) => {
            for (const [field, messages] of Object.entries(toApiError(error).fieldErrors)) {
                if (field.startsWith('questions[')) {
                    setError(serverPath(field) as `questions.${number}.label`, {
                        type: 'server',
                        message: messages.join(' '),
                    });
                }
            }
        },
    });
    const apiError = save.error ? toApiError(save.error) : null;
    const stale = apiError?.code === 'STALE_VERSION';
    const generalError =
        apiError &&
        !stale &&
        !Object.keys(apiError.fieldErrors).some((f) => f.startsWith('questions['))
            ? save.error
            : null;

    return (
        <Stack
            spacing={4}
            component='form'
            noValidate
            aria-label='Attendee form'
            onSubmit={handleSubmit((v) => save.mutate(v))}
        >
            {stale ? (
                <StaleVersionAlert
                    what='attendee form'
                    onLoadLatest={() => {
                        save.reset();
                        void queryClient.invalidateQueries({
                            queryKey: attendeeFormKeys.detail(event.id),
                        });
                    }}
                />
            ) : null}
            <ApiErrorAlert error={generalError} title='The attendee form could not be saved.' />

            <FormSection title='Whose details you collect'>
                <Controller
                    control={control}
                    name='attendeeDetails'
                    render={({ field }) => (
                        <FormControl>
                            <RadioGroup {...field} aria-label='Whose details you collect'>
                                <FormControlLabel
                                    value='BookerOnly'
                                    control={<Radio />}
                                    label={
                                        <Box sx={{ py: 0.75 }}>
                                            <Typography>Only the person booking</Typography>
                                            <Typography variant='body2' color='text.secondary'>
                                                Their name and email stand for every place. Your
                                                questions are asked once.
                                            </Typography>
                                        </Box>
                                    }
                                />
                                <FormControlLabel
                                    value='EveryAttendee'
                                    control={<Radio />}
                                    label={
                                        <Box sx={{ py: 0.75 }}>
                                            <Typography>Every attendee</Typography>
                                            <Typography variant='body2' color='text.secondary'>
                                                A name and email for each place, for named badges or
                                                certificates. Each person answers your questions.
                                            </Typography>
                                        </Box>
                                    }
                                />
                            </RadioGroup>
                        </FormControl>
                    )}
                />
            </FormSection>

            <FormSection
                title={`Questions (${fields.length} of ${FormLimits.maxQuestions})`}
                hint='Asked in this order. Ask only what you need: attendees see why from the help text.'
            >
                {fields.length === 0 ? (
                    <Typography color='text.secondary'>
                        No questions. Bookers give only their name and email.
                    </Typography>
                ) : (
                    <Stack component='ol' spacing={2} sx={{ p: 0, m: 0 }} aria-label='Questions'>
                        {fields.map((field, index) => (
                            <QuestionEditor
                                key={field.key}
                                index={index}
                                count={fields.length}
                                control={control}
                                register={register}
                                errors={errors}
                                readOnly={readOnly}
                                onMove={(to) => move(index, to)}
                                onRemove={() => remove(index)}
                            />
                        ))}
                    </Stack>
                )}
                {(errors.questions?.root?.message ?? errors.questions?.message) ? (
                    <FormHelperText error>
                        {errors.questions.root?.message ?? errors.questions.message}
                    </FormHelperText>
                ) : null}
                {readOnly ? null : (
                    <Button
                        startIcon={<AddOutlined />}
                        onClick={() => append(newQuestion())}
                        disabled={fields.length >= FormLimits.maxQuestions}
                        sx={{ alignSelf: 'flex-start' }}
                    >
                        Add question
                    </Button>
                )}
            </FormSection>

            {saved.retiredQuestions.length > 0 ? (
                <FormSection
                    title='Removed after people answered'
                    hint='No longer asked. Kept so the answers already given still make sense.'
                >
                    <Box component='ul' sx={{ m: 0, pl: 2.5 }}>
                        {saved.retiredQuestions.map((q) => (
                            <Typography component='li' key={q.id} color='text.secondary'>
                                {q.label}
                            </Typography>
                        ))}
                    </Box>
                </FormSection>
            ) : null}

            {readOnly ? null : (
                <Stack direction='row'>
                    <Button type='submit' variant='contained' disabled={!isDirty || save.isPending}>
                        {save.isPending ? 'Saving…' : 'Save attendee form'}
                    </Button>
                </Stack>
            )}
        </Stack>
    );
};

/** What bookings ask attendees (FR-ATT-01..06): whose details, and the organizer's own questions. */
export const AttendeeFormTab: React.FC<{ event: OrganizerEvent; readOnly: boolean }> = ({
    event,
    readOnly,
}) => (
    <QueryErrorBoundary fallbackTitle='Could not load the attendee form.'>
        <SuspenseLoader minHeight={200} label='Loading the attendee form'>
            <Builder event={event} readOnly={readOnly} />
        </SuspenseLoader>
    </QueryErrorBoundary>
);

export default AttendeeFormTab;
