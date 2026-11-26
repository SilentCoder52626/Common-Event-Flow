import type { SaleState } from '../types';

/** How a ticket's or slot's state reads to attendees. */
export const saleStateLabels: Record<SaleState, string> = {
    OnSale: 'On sale',
    NotYetOnSale: 'Not on sale yet',
    SalesEnded: 'Sales ended',
    SoldOut: 'Sold out',
    Paused: 'Paused',
    Closed: 'Closed',
    Cancelled: 'Cancelled',
    NotPublic: 'Not public',
};
