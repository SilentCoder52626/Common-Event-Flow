import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import { IconButton, InputAdornment, TextField, type TextFieldProps } from '@mui/material';
import { forwardRef, useState } from 'react';

/** Password input with a show/hide toggle (helps people avoid typos without a confirm field). */
export const PasswordField = forwardRef<HTMLInputElement, TextFieldProps>(
    function PasswordField(props, ref) {
        const [visible, setVisible] = useState(false);
        const label = visible ? 'Hide password' : 'Show password';

        return (
            <TextField
                {...props}
                inputRef={ref}
                type={visible ? 'text' : 'password'}
                slotProps={{
                    ...props.slotProps,
                    input: {
                        endAdornment: (
                            <InputAdornment position='end'>
                                <IconButton
                                    aria-label={label}
                                    onClick={() => setVisible((v) => !v)}
                                    edge='end'
                                >
                                    {visible ? <VisibilityOff /> : <Visibility />}
                                </IconButton>
                            </InputAdornment>
                        ),
                    },
                }}
            />
        );
    },
);

export default PasswordField;
