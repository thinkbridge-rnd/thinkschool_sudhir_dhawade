import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from '../../environments/api.config';
import { PagedResult, QuoteListItem } from './quote.models';
import { QuotesService, formatLoadError, toLoadError } from './quotes.service';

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

describe('toLoadError', () => {
  it('flattens ValidationProblem errors with the status', () => {
    const err = new HttpErrorResponse({
      status: 400,
      error: {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { size: ['Size must be between 1 and 100.'] },
      },
    });
    expect(formatLoadError(toLoadError(err))).toBe('400: Size must be between 1 and 100.');
  });

  it('falls back to the title when errors is empty', () => {
    const err = new HttpErrorResponse({ status: 400, error: { title: 'Bad thing', errors: {} } });
    expect(toLoadError(err)).toEqual({ status: 400, messages: ['Bad thing'] });
  });

  it('handles a 404 with no body', () => {
    const err = new HttpErrorResponse({ status: 404, error: null });
    expect(formatLoadError(toLoadError(err))).toBe('404: Not found.');
  });

  it('reports a network failure as status 0', () => {
    const err = new HttpErrorResponse({ status: 0, error: new ProgressEvent('error') });
    expect(toLoadError(err).status).toBe(0);
  });

  it('keeps the status text for other failures', () => {
    const err = new HttpErrorResponse({
      status: 500,
      statusText: 'Internal Server Error',
      error: null,
    });
    expect(formatLoadError(toLoadError(err))).toBe('500: Internal Server Error');
  });
});
