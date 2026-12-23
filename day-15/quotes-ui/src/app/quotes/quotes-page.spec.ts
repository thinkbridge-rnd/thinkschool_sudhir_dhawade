import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { errorInterceptor } from '../http/error.interceptor';
import { PagedResult, QuoteDetail, QuoteListItem } from './quote.models';
import { QuotesPage } from './quotes-page';

function item(id: number): QuoteListItem {
  return {
    id,
    text: `text ${id}`,
    author: `author ${id}`,
    createdAt: '2026-12-18T05:54:36.5520496+00:00',
  };
}

function pageOf(
  page: number,
  size: number,
  totalCount: number,
  ids: number[],
): PagedResult<QuoteListItem> {
  return { page, size, totalCount, items: ids.map(item) };
}

function detailOf(id: number): QuoteDetail {
  return { ...item(id), isDeleted: false, ownerId: 'perf-seed' };
}

describe('QuotesPage', () => {
  let fixture: ComponentFixture<QuotesPage>;
  let page: QuotesPage;
  let http: HttpTestingController;

  /** Runs effects and re-renders (zoneless: nothing happens until we ask). */
  const settle = async () => {
    await fixture.whenStable();
  };
  const el = (testId: string) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-testid="${testId}"]`);
  const text = (testId: string) => el(testId)?.textContent?.trim() ?? null;
  const expectList = (page: number, size: number): TestRequest =>
    http.expectOne(`/api/quotes?page=${page}&size=${size}`);

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [QuotesPage],
      providers: [
        provideZonelessChangeDetection(),
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuotesPage);
    page = fixture.componentInstance;
    await settle();
  });

  afterEach(() => http.verify());

  it('shows loading, then the quotes', async () => {
    const req = expectList(1, 10);
    expect(page.listState()).toBe('loading');
    expect(el('list-loading')).not.toBeNull();

    req.flush(pageOf(1, 10, 2, [3, 4]));
    await settle();

    expect(page.listState()).toBe('ready');
    expect(el('list-loading')).toBeNull();
    expect(el('list')?.querySelectorAll('li').length).toBe(2);
    expect(text('list')).toContain('text 3');
  });

  it('shows a 400 with the API validation message, and clears it after a later success', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 1, [1]));
    await settle();

    page.setSize('500');
    await settle();
    expectList(1, 500).flush(
      {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { size: ['Size must be between 1 and 100.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();

    expect(page.listState()).toBe('error');
    expect(text('list-error')).toBe('Size must be between 1 and 100.');

    page.setSize('20');
    await settle();
    expectList(1, 20).flush(pageOf(1, 20, 1, [1]));
    await settle();

    expect(page.listError()).toBeNull();
    expect(el('list-error')).toBeNull();
    expect(page.listState()).toBe('ready');
  });

  it('shows a network error with status 0', async () => {
    expectList(1, 10).error(new ProgressEvent('error'));
    await settle();

    expect(page.listState()).toBe('error');
    expect(text('list-error')).toBe('Network error: could not reach the API.');
  });

  it('shows the empty state and never "Page 1 of 0"', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 0, []));
    await settle();

    expect(page.listState()).toBe('empty');
    expect(el('list-empty')).not.toBeNull();
    expect(page.totalPages()).toBe(1);
    expect(text('page-label')).toBe('Page 1 of 1');
    expect(text('page-label')).not.toContain('of 0');
  });

  it('shows the @empty block when a page past the end has no items', async () => {
    expectList(1, 10).flush(pageOf(4, 10, 25, []));
    await settle();

    expect(page.listState()).toBe('ready');
    expect(el('page-empty')).not.toBeNull();
  });

  it('updates totalPages when totalCount changes', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 25, [1]));
    await settle();
    expect(page.totalPages()).toBe(3);
    expect(text('page-label')).toBe('Page 1 of 3');

    page.next();
    await settle();
    expectList(2, 10).flush(pageOf(2, 10, 31, [11])); // someone added 6 quotes meanwhile
    await settle();

    expect(page.totalPages()).toBe(4);
    expect(text('page-label')).toBe('Page 2 of 4');
  });

  it('updates totalPages when size changes, and goes back to page 1', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 31, [1]));
    await settle();
    page.next();
    await settle();
    expectList(2, 10).flush(pageOf(2, 10, 31, [11]));
    await settle();
    expect(page.totalPages()).toBe(4);

    page.setSize('5');
    expect(page.totalPages()).toBe(7); // computed reacts at once, before the reload
    await settle();
    expectList(1, 5).flush(pageOf(1, 5, 31, [1]));
    await settle();

    expect(page.page()).toBe(1);
    expect(text('page-label')).toBe('Page 1 of 7');
  });

  /** Types into the page-size box and fires (change), like a user leaving the field. */
  const typeSize = async (value: string) => {
    const input = el('size') as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('change'));
    await settle();
  };
  const sizeProblem = {
    title: 'One or more validation errors occurred.',
    status: 400,
    errors: { size: ['Size must be between 1 and 100.'] },
  };
  const badRequest = { status: 400, statusText: 'Bad Request' };

  describe('page-size box (NaN bug)', () => {
    beforeEach(async () => {
      expectList(1, 10).flush(pageOf(1, 10, 25, [1]));
      await settle();
    });

    it('size 0: sends it, shows the 400, hides the pager, totalPages stays 1 (not NaN)', async () => {
      await typeSize('0');
      expectList(1, 0).flush(sizeProblem, badRequest);
      await settle();

      expect(page.size()).toBe(0);
      expect(page.totalPages()).toBe(1);
      expect(text('list-error')).toBe('Size must be between 1 and 100.');
      expect(el('pager')).toBeNull();
      expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('NaN');
    });

    it('size 0 with a non-zero totalCount never gives Infinity', () => {
      page.size.set(0);
      expect(page.totalCount()).toBe(25);
      expect(page.totalPages()).toBe(1);
    });

    it('negative size: sends -5 and shows the API 400', async () => {
      await typeSize('-5');
      expectList(1, -5).flush(sizeProblem, badRequest);
      await settle();

      expect(text('list-error')).toBe('Size must be between 1 and 100.');
    });

    it('empty box is ignored: no request, size unchanged, box shows the size again', async () => {
      await typeSize('');
      await typeSize('   ');

      http.expectNone((r) => r.url.startsWith('/api/quotes'));
      expect(page.size()).toBe(10);
      expect((el('size') as HTMLInputElement).value).toBe('10');
      expect(text('page-label')).toBe('Page 1 of 3');
    });

    it('size 500: 400 shown, Next disabled and hidden, next() does nothing', async () => {
      await typeSize('500');
      expectList(1, 500).flush(sizeProblem, badRequest);
      await settle();

      expect(text('list-error')).toBe('Size must be between 1 and 100.');
      expect(page.canGoNext()).toBe(false);
      expect(el('next')).toBeNull();

      page.next();
      await settle();
      expect(page.page()).toBe(1);
      http.expectNone((r) => r.url.startsWith('/api/quotes'));
    });

    it('Next is disabled on the last page and on a network error', async () => {
      page.next();
      await settle();
      expectList(2, 10).flush(pageOf(2, 10, 25, [11]));
      await settle();
      page.next();
      await settle();
      expectList(3, 10).flush(pageOf(3, 10, 25, [21]));
      await settle();

      expect((el('next') as HTMLButtonElement).disabled).toBe(true);
      page.next();
      await settle();
      expect(page.page()).toBe(3);

      page.prev();
      await settle();
      expectList(2, 10).error(new ProgressEvent('error'));
      await settle();
      expect(page.canGoNext()).toBe(false);
      expect(el('pager')).toBeNull();
    });

    it('Next never produces NaN, whatever happened to size', async () => {
      for (const raw of ['0', '', '-5', '500', 'abc', '2.5']) {
        await typeSize(raw);
        for (const req of http.match((r) => r.url.startsWith('/api/quotes'))) {
          req.flush(sizeProblem, badRequest);
        }
        await settle();
        page.next();
        await settle();
        expect(Number.isInteger(page.page())).toBe(true);
        expect(Number.isNaN(page.totalPages())).toBe(false);
        expect(Number.isFinite(page.totalPages())).toBe(true);
      }
      // No request ever went out with page=NaN.
      http.expectNone((r) => r.urlWithParams.includes('NaN'));
    });
  });

  it('shows the detail of the selected quote', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 1, [3]));
    await settle();

    el('list')!.querySelector('button')!.click();
    await settle();
    expect(el('detail-loading')).not.toBeNull();

    http.expectOne('/api/quotes/3').flush(detailOf(3));
    await settle();

    expect(text('detail-quote')).toContain('text 3');
    expect(text('detail-quote')).toContain('perf-seed');
  });

  it('shows 404 for a missing or soft-deleted quote, and clears it on the next good one', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 0, []));
    page.select(99);
    await settle();
    http.expectOne('/api/quotes/99').flush(null, { status: 404, statusText: 'Not Found' });
    await settle();

    expect(page.detail()).toBeNull();
    expect(text('detail-error')).toBe('Not found.');

    page.select(3);
    await settle();
    http.expectOne('/api/quotes/3').flush(detailOf(3));
    await settle();

    expect(el('detail-error')).toBeNull();
    expect(page.detail()?.id).toBe(3);
  });

  it('race: click 3 then 4 fast; 3 answering last must not win', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 2, [3, 4]));
    await settle();

    page.select(3);
    await settle();
    const req3 = http.expectOne('/api/quotes/3');
    page.select(4);
    await settle();
    const req4 = http.expectOne('/api/quotes/4');

    req4.flush(detailOf(4));
    // Quote 3 "arrives last". Its subscription was dropped when the id changed,
    // so HttpClient cancelled it and its answer can no longer reach the component.
    expect(req3.cancelled).toBe(true);
    await settle();

    expect(page.detail()?.id).toBe(4);
    expect(text('detail-quote')).toContain('text 4');
  });

  it('race: fast page changes; the older page answering last must not win', async () => {
    expectList(1, 10).flush(pageOf(1, 10, 50, [1]));
    await settle();

    page.next();
    await settle();
    const req2 = expectList(2, 10);
    page.next();
    await settle();
    const req3 = expectList(3, 10);

    req3.flush(pageOf(3, 10, 50, [31]));
    expect(req2.cancelled).toBe(true);
    await settle();

    expect(page.page()).toBe(3);
    expect(page.listData()?.page).toBe(3);
    expect(text('list')).toContain('text 31');
  });
});
