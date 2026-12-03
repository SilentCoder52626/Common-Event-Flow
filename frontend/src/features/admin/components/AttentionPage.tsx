import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import { Alert, Button, Stack, Typography } from '@mui/material';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import React from 'react';
import { QueryErrorBoundary } from '~components/QueryErrorBoundary/QueryErrorBoundary';
import { SuspenseLoader } from '~components/SuspenseLoader/SuspenseLoader';
import { adminApi, adminKeys } from '../api/adminApi';
import { formatInstant } from '../helpers/format';
import { AdminPageHeader, Section } from './AdminParts';
import { PaymentTable, RefundTable } from './PaymentTables';

/** The most each list shows; the server says so too. */
const listLimit = 100;

const Queue: React.FC<{
    title: string;
    todo: string;
    count: number;
    children: React.ReactNode;
}> = ({ title, todo, count, children }) => (
    <Section title={`${title} (${count === listLimit ? `${listLimit}+` : count})`}>
        <Typography color='text.secondary' sx={{ mb: 1.5, maxWidth: 680 }}>
            {todo}
        </Typography>
        {children}
    </Section>
);

const Queues: React.FC = () => {
    const { data, isFetching } = useSuspenseQuery({
        queryKey: adminKeys.exceptions,
        queryFn: adminApi.paymentExceptions,
    });
    const queryClient = useQueryClient();
    const total =
        data.needsDecision.length +
        data.unsettled.length +
        data.failedRefunds.length +
        data.slowRefunds.length;

    return (
        <Stack spacing={4}>
            <Stack direction='row' spacing={2} alignItems='center' flexWrap='wrap' useFlexGap>
                <Typography role='status' color='text.secondary'>
                    {total === 0
                        ? 'Nothing needs attention.'
                        : `${total} ${total === 1 ? 'item needs' : 'items need'} attention.`}{' '}
                    Checked {formatInstant(data.checkedAtUtc)}.
                </Typography>
                <Button
                    size='small'
                    startIcon={<RefreshOutlined />}
                    disabled={isFetching}
                    onClick={() =>
                        void queryClient.invalidateQueries({ queryKey: adminKeys.exceptions })
                    }
                >
                    {isFetching ? 'Checking…' : 'Check again'}
                </Button>
            </Stack>
            {total === 0 ? (
                <Alert severity='success'>
                    Every payment is settled and every refund has gone through. Problems show up
                    here as soon as the automatic checks find them.
                </Alert>
            ) : null}
            {data.needsDecision.length > 0 ? (
                <Queue
                    title='Decide what to do'
                    count={data.needsDecision.length}
                    todo="The provider's record and ours disagree, for example money arrived after the booking expired. Open each one: refund the payer, or settle it with the provider."
                >
                    <PaymentTable
                        payments={data.needsDecision}
                        label='Decide what to do'
                        showBooking
                    />
                </Queue>
            ) : null}
            {data.failedRefunds.length > 0 ? (
                <Queue
                    title='Refunds that failed'
                    count={data.failedRefunds.length}
                    todo='The provider refused these refunds and nobody has refunded since. Open the payment and refund again, or pay the person back outside the platform.'
                >
                    <RefundTable
                        refunds={data.failedRefunds}
                        label='Refunds that failed'
                        linkPayment
                    />
                </Queue>
            ) : null}
            {data.unsettled.length > 0 ? (
                <Queue
                    title='Payments still open'
                    count={data.unsettled.length}
                    todo='Started over an hour ago and still not settled, or the provider could not confirm them. The automatic checks keep trying; look into any that stay here.'
                >
                    <PaymentTable
                        payments={data.unsettled}
                        label='Payments still open'
                        showBooking
                    />
                </Queue>
            ) : null}
            {data.slowRefunds.length > 0 ? (
                <Queue
                    title='Slow refunds'
                    count={data.slowRefunds.length}
                    todo='Sent to the provider over three days ago and not finished. Check them with the provider.'
                >
                    <RefundTable refunds={data.slowRefunds} label='Slow refunds' linkPayment />
                </Queue>
            ) : null}
        </Stack>
    );
};

/** The refund and reconciliation monitor (FR-ADM-05): what needs a person, oldest first. */
export const AttentionPage: React.FC = () => (
    <Stack spacing={3}>
        <AdminPageHeader
            title='Payments and refunds that need attention'
            description='Most payments settle on their own. These did not, so someone needs to decide or follow up.'
        />
        <QueryErrorBoundary fallbackTitle='Could not check payments and refunds.'>
            <SuspenseLoader minHeight={240} label='Checking payments and refunds'>
                <Queues />
            </SuspenseLoader>
        </QueryErrorBoundary>
    </Stack>
);

export default AttentionPage;
