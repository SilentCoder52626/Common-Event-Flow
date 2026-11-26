/** GET /categories item (backend CategoryResponse). */
export interface Category {
    id: string;
    name: string;
    slug: string;
    description: string | null;
}

/** GET /currencies item: an enabled currency and its decimal places (NPR 2, JPY 0). */
export interface Currency {
    code: string;
    decimals: number;
}
