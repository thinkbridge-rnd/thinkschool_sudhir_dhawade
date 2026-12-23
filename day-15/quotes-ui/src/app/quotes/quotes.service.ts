import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../../environments/api.config';
import { CreateQuoteRequest, PagedResult, QuoteDetail, QuoteListItem } from './quote.models';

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
