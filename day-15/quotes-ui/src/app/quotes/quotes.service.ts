import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../../environments/api.config';
import {
  CreateQuoteRequest,
  LoadError,
  PagedResult,
  QuoteDetail,
  QuoteListItem,
  ValidationProblem,
} from './quote.models';

@Injectable({ providedIn: 'root' })
export class QuotesService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/quotes`;

  list(page: number, size: number): Observable<PagedResult<QuoteListItem>> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<PagedResult<QuoteListItem>>(this.baseUrl, { params });
  }

  get(id: number): Observable<QuoteDetail> {
    return this.http.get<QuoteDetail>(`${this.baseUrl}/${id}`);
  }

  /** POST /api/quotes. The body is built field by field, so nothing else (e.g. ownerId) can leak in. */
  create(request: CreateQuoteRequest): Observable<QuoteDetail> {
    const body: CreateQuoteRequest = { author: request.author, text: request.text };
    return this.http.post<QuoteDetail>(this.baseUrl, body);
  }
}

/** Turns any HttpClient failure into status + readable messages. Never throws, never drops the status. */
export function toLoadError(err: unknown): LoadError {
  if (!(err instanceof HttpErrorResponse)) {
    return { status: 0, messages: [String(err)] };
  }
  if (err.status === 0) {
    return { status: 0, messages: ['Network error: could not reach the API.'] };
  }

  const body: unknown = err.error;
  if (isValidationProblem(body)) {
    const fieldMessages = Object.values(body.errors ?? {}).flat();
    if (fieldMessages.length > 0) return { status: err.status, messages: fieldMessages };
    if (body.title) return { status: err.status, messages: [body.title] };
  }
  if (typeof body === 'string' && body.trim() !== '') {
    return { status: err.status, messages: [body] };
  }

  const fallback = err.status === 404 ? 'Not found.' : err.statusText || 'Request failed.';
  return { status: err.status, messages: [fallback] };
}

export function formatLoadError(e: LoadError): string {
  return `${e.status}: ${e.messages.join(' ')}`;
}

function isValidationProblem(body: unknown): body is ValidationProblem {
  return typeof body === 'object' && body !== null && ('errors' in body || 'title' in body);
}
