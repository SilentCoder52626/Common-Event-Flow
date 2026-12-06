import TravelExploreOutlined from '@mui/icons-material/TravelExploreOutlined';
import { Button } from '@mui/material';
import { Link } from '@tanstack/react-router';
import React from 'react';
import { EmptyState } from '~components/EmptyState/EmptyState';

export const NotFoundPage: React.FC = () => (
    <EmptyState
        level={1}
        icon={<TravelExploreOutlined />}
        title='Page not found'
        description='The page you are looking for does not exist or has moved.'
        actions={
            <>
                <Button component={Link} to='/' variant='contained'>
                    Go to home
                </Button>
                <Button component={Link} to='/events' variant='outlined'>
                    Explore events
                </Button>
            </>
        }
    />
);

export default NotFoundPage;
