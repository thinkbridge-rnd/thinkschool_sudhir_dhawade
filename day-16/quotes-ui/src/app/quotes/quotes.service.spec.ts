import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from '../../environments/api.config';
import { AppError, errorInterceptor } from '../http/error.interceptor';
import { PagedResult, QuoteListItem } from './quote.models';
import { QuotesService } from './quotes.service';

describe('QuotesService', () => {
  let service: QuotesService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    service = TestBed.inject(QuotesService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('uses /api as the default base URL', () => {
    expect(TestBed.inject(API_BASE_URL)).toBe('/api');
  });

  it('list() sends page and size as query params', () => {
    const body: PagedResult<QuoteListItem> = { page: 2, size: 5, totalCount: 0, items: [] };
    let result: PagedResult<QuoteListItem> | undefined;
    service.list(2, 5).subscribe((r) => (result = r));

    const req = http.expectOne('/api/quotes?page=2&size=5');
    expect(req.request.method).toBe('GET');
    req.flush(body);
    expect(result).toEqual(body);
  });

  it('get() calls /api/quotes/{id}', () => {
    service.get(3).subscribe();
    http.expectOne('/api/quotes/3').flush({});
  });

  it('create() POSTs exactly { author, text } to /api/quotes', () => {
    // An extra property sneaked in at runtime must not reach the API.
    const sneaky = { author: 'Ada', text: 'Hi', ownerId: 'someone-else' };
    service.create(sneaky).subscribe();

    const req = http.expectOne('/api/quotes');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ author: 'Ada', text: 'Hi' });
    req.flush({});
  });
});

describe('errorInterceptor', () => {
  /** Sends one GET, answers it with this failure, and returns the error the caller gets. */
  function failWith(body: object | null, status: number, statusText: string): AppError | undefined {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    let error: AppError | undefined;
    TestBed.inject(QuotesService)
      .get(1)
      .subscribe({ error: (e: AppError) => (error = e) });

    const req = TestBed.inject(HttpTestingController).expectOne('/api/quotes/1');
    if (status === 0) req.error(new ProgressEvent('error'));
    else req.flush(body, { status, statusText });
    return error;
  }

  it('flattens ValidationProblem errors with the status', () => {
    const body = {
      title: 'One or more validation errors occurred.',
      status: 400,
      errors: { size: ['Size must be between 1 and 100.'] },
    };
    expect(failWith(body, 400, 'Bad Request')).toEqual({
      status: 400,
      message: 'Size must be between 1 and 100.',
    });
  });

  it('falls back to the title when errors is empty', () => {
    expect(failWith({ title: 'Bad thing', errors: {} }, 400, 'Bad Request')).toEqual({
      status: 400,
      message: 'Bad thing',
    });
  });

  it('handles a 404 with no body', () => {
    expect(failWith(null, 404, 'Not Found')).toEqual({ status: 404, message: 'Not found.' });
  });

  it('reports a network failure as status 0', () => {
    expect(failWith(null, 0, '')?.status).toBe(0);
  });

  it('shows a friendly message for a server failure', () => {
    expect(failWith(null, 500, 'Internal Server Error')).toEqual({
      status: 500,
      message: 'The server had a problem. Please try again later.',
    });
  });
});
