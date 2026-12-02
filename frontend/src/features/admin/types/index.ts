/** GET /admin/categories: every category, hidden ones included. */
export interface AdminCategory {
    id: string;
    name: string;
    slug: string;
    description: string | null;
    sortOrder: number;
    isActive: boolean;
    createdAtUtc: string;
    updatedAtUtc: string | null;
}

/** POST /admin/categories and PUT /admin/categories/{id}. An empty slug is made from the name. */
export interface CategoryInput {
    name: string;
    slug: string | null;
    description: string | null;
    sortOrder: number;
    isActive: boolean;
}
