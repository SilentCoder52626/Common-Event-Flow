/** GET /categories item (backend CategoryResponse). */
export interface Category {
    id: string;
    name: string;
    slug: string;
    description: string | null;
}
