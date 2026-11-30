import { createFileRoute } from '@tanstack/react-router';
import { CheckoutPage } from '~features/bookings/components/CheckoutPage';
import { decodeLines } from '~features/bookings/helpers/selection';

interface CheckoutSearch {
    lines?: string;
}

export const Route = createFileRoute('/_authenticated/checkout/$slug')({
    validateSearch: (search: Record<string, unknown>): CheckoutSearch =>
        typeof search.lines === 'string' ? { lines: search.lines } : {},
    component: function CheckoutRoute() {
        const { slug } = Route.useParams();
        const { lines } = Route.useSearch();
        return (
            <CheckoutPage key={`${slug}:${lines ?? ''}`} slug={slug} lines={decodeLines(lines)} />
        );
    },
});
