import DarkModeOutlined from '@mui/icons-material/DarkModeOutlined';
import LightModeOutlined from '@mui/icons-material/LightModeOutlined';
import { IconButton, Tooltip } from '@mui/material';
import { useColorScheme } from '@mui/material/styles';
import React, { useCallback } from 'react';

export const ColorModeToggle: React.FC = () => {
    const { mode, systemMode, setMode } = useColorScheme();
    const effective = mode === 'system' ? systemMode : mode;
    const next = effective === 'dark' ? 'light' : 'dark';

    const handleClick = useCallback(() => setMode(next), [next, setMode]);

    if (!effective) {
        return null; // mode is unknown until mounted; avoids a wrong icon flash
    }

    const label = `Switch to ${next} mode`;
    return (
        <Tooltip title={label}>
            <IconButton color='inherit' onClick={handleClick} aria-label={label}>
                {effective === 'dark' ? <LightModeOutlined /> : <DarkModeOutlined />}
            </IconButton>
        </Tooltip>
    );
};

export default ColorModeToggle;
