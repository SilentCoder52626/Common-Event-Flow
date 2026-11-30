import {
    Checkbox,
    FormControl,
    FormControlLabel,
    FormGroup,
    FormHelperText,
    FormLabel,
    MenuItem,
    Radio,
    RadioGroup,
    Stack,
    TextField,
} from '@mui/material';
import React from 'react';
import { Controller, type Control, type FieldErrors, type UseFormRegister } from 'react-hook-form';
import { answerLimits, type CheckoutValues } from '../helpers/checkout';
import type { AttendeeQuestion } from '../types';

interface AttendeeFieldsProps {
    index: number;
    questions: AttendeeQuestion[];
    /** Ask for name, email and phone (every attendee, or booking for someone else). */
    askPerson: boolean;
    control: Control<CheckoutValues>;
    register: UseFormRegister<CheckoutValues>;
    errors: FieldErrors<CheckoutValues>;
}

/** One attendee's details and their answers to the event's questions. */
export const AttendeeFields: React.FC<AttendeeFieldsProps> = ({
    index,
    questions,
    askPerson,
    control,
    register,
    errors,
}) => {
    const own = errors.attendees?.[index];
    const answerError = (id: string): string | undefined => {
        const answers = own?.answers as
            Record<string, { message?: string } | undefined> | undefined;
        return answers?.[id]?.message;
    };

    return (
        <Stack spacing={2}>
            {askPerson ? (
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
                    <TextField
                        label='Full name'
                        autoComplete={index === 0 ? 'name' : 'off'}
                        fullWidth
                        {...register(`attendees.${index}.fullName`)}
                        error={Boolean(own?.fullName)}
                        helperText={own?.fullName?.message}
                    />
                    <TextField
                        label='Email'
                        type='email'
                        autoComplete={index === 0 ? 'email' : 'off'}
                        fullWidth
                        {...register(`attendees.${index}.email`)}
                        error={Boolean(own?.email)}
                        helperText={own?.email?.message ?? 'Their ticket is sent here.'}
                    />
                </Stack>
            ) : null}
            {askPerson ? (
                <TextField
                    label='Phone (optional)'
                    type='tel'
                    autoComplete={index === 0 ? 'tel' : 'off'}
                    sx={{ maxWidth: { sm: 280 } }}
                    {...register(`attendees.${index}.phone`)}
                    error={Boolean(own?.phone)}
                    helperText={own?.phone?.message}
                />
            ) : null}

            {questions.map((q) => {
                const name = `attendees.${index}.answers.${q.id}` as const;
                const error = answerError(q.id);
                const label = q.isRequired ? q.label : `${q.label} (optional)`;
                const help = error ?? q.helpText ?? undefined;
                switch (q.type) {
                    case 'ShortText':
                    case 'LongText':
                    case 'Number':
                        return (
                            <TextField
                                key={q.id}
                                label={label}
                                multiline={q.type === 'LongText'}
                                minRows={q.type === 'LongText' ? 3 : undefined}
                                slotProps={{
                                    htmlInput: {
                                        maxLength:
                                            q.type === 'LongText'
                                                ? answerLimits.longText
                                                : q.type === 'ShortText'
                                                  ? answerLimits.shortText
                                                  : 20,
                                        inputMode: q.type === 'Number' ? 'decimal' : undefined,
                                    },
                                }}
                                {...register(name)}
                                error={Boolean(error)}
                                helperText={help}
                            />
                        );
                    case 'SingleChoice':
                        return q.options.length > 5 ? (
                            <Controller
                                key={q.id}
                                name={name}
                                control={control}
                                render={({ field }) => (
                                    <TextField
                                        select
                                        label={label}
                                        {...field}
                                        value={field.value ?? ''}
                                        error={Boolean(error)}
                                        helperText={help}
                                    >
                                        {q.options.map((o) => (
                                            <MenuItem key={o} value={o}>
                                                {o}
                                            </MenuItem>
                                        ))}
                                    </TextField>
                                )}
                            />
                        ) : (
                            <FormControl key={q.id} error={Boolean(error)}>
                                <FormLabel id={`${name}-label`}>{label}</FormLabel>
                                <Controller
                                    name={name}
                                    control={control}
                                    render={({ field }) => (
                                        <RadioGroup
                                            row
                                            aria-labelledby={`${name}-label`}
                                            {...field}
                                            value={field.value ?? ''}
                                        >
                                            {q.options.map((o) => (
                                                <FormControlLabel
                                                    key={o}
                                                    value={o}
                                                    control={<Radio size='small' />}
                                                    label={o}
                                                />
                                            ))}
                                        </RadioGroup>
                                    )}
                                />
                                {help ? <FormHelperText>{help}</FormHelperText> : null}
                            </FormControl>
                        );
                    case 'MultipleChoice':
                        return (
                            <FormControl key={q.id} component='fieldset' error={Boolean(error)}>
                                <FormLabel component='legend'>{label}</FormLabel>
                                <Controller
                                    name={name}
                                    control={control}
                                    render={({ field }) => {
                                        const chosen = Array.isArray(field.value)
                                            ? field.value
                                            : [];
                                        return (
                                            <FormGroup row>
                                                {q.options.map((o) => (
                                                    <FormControlLabel
                                                        key={o}
                                                        label={o}
                                                        control={
                                                            <Checkbox
                                                                size='small'
                                                                checked={chosen.includes(o)}
                                                                onChange={(_, on) =>
                                                                    field.onChange(
                                                                        on
                                                                            ? [...chosen, o]
                                                                            : chosen.filter(
                                                                                  (c) => c !== o,
                                                                              ),
                                                                    )
                                                                }
                                                            />
                                                        }
                                                    />
                                                ))}
                                            </FormGroup>
                                        );
                                    }}
                                />
                                {help ? <FormHelperText>{help}</FormHelperText> : null}
                            </FormControl>
                        );
                    case 'Checkbox':
                        return (
                            <FormControl key={q.id} error={Boolean(error)}>
                                <Controller
                                    name={name}
                                    control={control}
                                    render={({ field }) => (
                                        <FormControlLabel
                                            label={label}
                                            control={
                                                <Checkbox
                                                    checked={field.value === true}
                                                    onChange={(_, on) => field.onChange(on)}
                                                />
                                            }
                                        />
                                    )}
                                />
                                {help ? <FormHelperText>{help}</FormHelperText> : null}
                            </FormControl>
                        );
                    default:
                        return null;
                }
            })}
        </Stack>
    );
};

export default AttendeeFields;
