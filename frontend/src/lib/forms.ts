import type { FieldValues, Path, UseFormSetError } from 'react-hook-form';
import type { ApiError } from './apiError';

/**
 * Shows the server's per-field validation messages on the matching form fields. Returns true if
 * any were applied, so callers can skip a generic error banner.
 */
export function applyServerFieldErrors<T extends FieldValues>(
    error: ApiError,
    setError: UseFormSetError<T>,
    fields: readonly Path<T>[],
): boolean {
    let applied = false;
    for (const field of fields) {
        const messages = error.fieldErrors[field];
        if (messages && messages.length > 0) {
            setError(field, { type: 'server', message: messages.join(' ') });
            applied = true;
        }
    }
    return applied;
}

/**
 * Like {@link applyServerFieldErrors}, for servers that name fields differently from the form
 * (e.g. dotted "venue.city" → "city"). `fieldMap` maps server names to form fields.
 */
export function applyMappedServerErrors<T extends FieldValues>(
    error: ApiError,
    setError: UseFormSetError<T>,
    fieldMap: Readonly<Record<string, Path<T>>>,
): boolean {
    let applied = false;
    for (const [serverField, messages] of Object.entries(error.fieldErrors)) {
        const field = fieldMap[serverField];
        if (field && messages.length > 0) {
            setError(field, { type: 'server', message: messages.join(' ') });
            applied = true;
        }
    }
    return applied;
}
