import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { errorInterceptor } from '../http/error.interceptor';
import { QuoteDetailPage } from './quote-detail-page';
import { QuoteDetail } from './quote.models';

function detailOf(id: number): QuoteDetail {
  return {
    id,
    text: `text ${id}`,
    author: `author ${id}`,
    createdAt: '2026-12-18T05:54:36.5520496+00:00',
    isDeleted: false,
    ownerId: 'perf-seed',
  };
}

describe('QuoteDetailPage', () => {
  let fixture: ComponentFixture<QuoteDetailPage>;
  let page: QuoteDetailPage;
  let http: HttpTestingController;

  const el = (testId: string) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-testid="${testId}"]`);
  const text = (testId: string) => el(testId)?.textContent?.trim() ?? null;
  /** Sets the route param, like the router does. */
  const open = async (id: string) => {
    fixture.componentRef.setInput('id', id);
    await fixture.whenStable();
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [QuoteDetailPage],
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuoteDetailPage);
    page = fixture.componentInstance;
  });

  afterEach(() => http.verify());

  it('shows the detail of the selected quote', async () => {
    await open('3');
    expect(el('detail-loading')).not.toBeNull();

    http.expectOne('/api/quotes/3').flush(detailOf(3));
    await fixture.whenStable();

    expect(text('detail-quote')).toContain('text 3');
    expect(text('detail-quote')).toContain('perf-seed');
  });

  it('shows 404 for a missing or soft-deleted quote, and clears it on the next good one', async () => {
    await open('99');
    http.expectOne('/api/quotes/99').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(page.detail()).toBeNull();
    expect(text('detail-error')).toBe('Not found.');

    await open('3');
    http.expectOne('/api/quotes/3').flush(detailOf(3));
    await fixture.whenStable();

    expect(el('detail-error')).toBeNull();
    expect(page.detail()?.id).toBe(3);
  });

  it('race: open 3 then 4 fast; 3 answering last must not win', async () => {
    await open('3');
    const req3 = http.expectOne('/api/quotes/3');
    await open('4');
    const req4 = http.expectOne('/api/quotes/4');

    req4.flush(detailOf(4));
    // Quote 3 "arrives last". Its subscription was dropped when the id changed,
    // so HttpClient cancelled it and its answer can no longer reach the component.
    expect(req3.cancelled).toBe(true);
    await fixture.whenStable();

    expect(page.detail()?.id).toBe(4);
    expect(text('detail-quote')).toContain('text 4');
  });
});
