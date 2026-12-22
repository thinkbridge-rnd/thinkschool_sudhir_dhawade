/** One row of GET /api/quotes. The API returns ONLY these four fields. */
export interface QuoteListItem {
  id: number;
  text: string;
  author: string;
  createdAt: string;
}

/** POST /api/quotes body. ONLY these two fields: the owner comes from the token. */
export interface CreateQuoteRequest {
  author: string;
  text: string;
}

/** GET /api/quotes/{id} (also the 201 body of POST /api/quotes). A different shape from the list item. */
export interface QuoteDetail {
  id: number;
  author: string;
  text: string;
  createdAt: string;
  isDeleted: boolean;
  ownerId: string;
}

/** Envelope of GET /api/quotes?page=&size=. */
export interface PagedResult<T> {
  page: number;
  size: number;
  totalCount: number;
  items: T[];
}

/** ASP.NET Core ValidationProblem body (400). Every field optional: never trust an error body. */
export interface ValidationProblem {
  title?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

/** What the UI shows for a failed request. status 0 = network failure (no response). */
export interface LoadError {
  status: number;
  messages: string[];
}

export type ListState = 'loading' | 'error' | 'empty' | 'ready';
