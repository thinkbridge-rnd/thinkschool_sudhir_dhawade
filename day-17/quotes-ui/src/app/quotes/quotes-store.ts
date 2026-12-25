import { Injectable, computed, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AppError } from '../http/error.interceptor';
import { ListState, PagedResult, QuoteListItem } from './quote.models';
import { QuotesService } from './quotes.service';

const DEFAULT_PAGE = 1;
const DEFAULT_SIZE = 10;

/**
 * State of the quotes list. Lives in root, so page and size survive leaving the list page.
 * Read-only from outside: it changes only through load(), next(), prev() and setSize().
 */
@Injectable({ providedIn: 'root' })
export class QuotesStore {
  private readonly quotes = inject(QuotesService);

  // ---- state ----
  private readonly _page = signal(DEFAULT_PAGE);
  private readonly _size = signal(DEFAULT_SIZE);
  private readonly _loading = signal(false);
  private readonly _error = signal<AppError | null>(null);
  private readonly _data = signal<PagedResult<QuoteListItem> | null>(null);

  readonly page = this._page.asReadonly();
  readonly size = this._size.asReadonly();
  readonly loading = this._loading.asReadonly();
  readonly error = this._error.asReadonly();
  readonly data = this._data.asReadonly();

  // ---- derived ----
  readonly totalCount = computed(() => this.data()?.totalCount ?? 0);
  /**
   * ceil(totalCount / size), never below 1, so the UI can never say "Page 1 of 0".
   * A size below 1 (e.g. 0 while the API rejects it) gives 1, never NaN (0/0) or Infinity (n/0).
   */
  readonly totalPages = computed(() => {
    const size = this.size();
    if (size < 1) return 1;
    return Math.max(1, Math.ceil(this.totalCount() / size));
  });
  readonly listState = computed<ListState>(() => {
    if (this.loading()) return 'loading';
    if (this.error()) return 'error';
    const data = this.data();
    if (!data || data.totalCount === 0) return 'empty';
    return 'ready';
  });
  /** Next is only possible when the list loaded fine and there is a later page. */
  readonly canGoNext = computed(
    () => this.listState() !== 'error' && this.page() < this.totalPages(),
  );
  readonly listErrorText = computed(() => this.error()?.message ?? '');

  private request?: Subscription;

  /**
   * Called when the list page opens. Loads the remembered page and size, except after a 400:
   * the API rejected those values, so it starts again with the defaults.
   */
  load(): void {
    if (this._error()?.status === 400) {
      this._page.set(DEFAULT_PAGE);
      this._size.set(DEFAULT_SIZE);
    }
    this.fetch();
  }

  /**
   * Requests the current page and size.
   * Cancels the previous request first, so a slow older answer can never overwrite a newer one.
   */
  private fetch(): void {
    this.request?.unsubscribe();
    this._loading.set(true);
    this._error.set(null);
    this.request = this.quotes.list(this._page(), this._size()).subscribe({
      next: (data) => {
        this._data.set(data);
        this._loading.set(false);
      },
      error: (err: AppError) => {
        this._data.set(null);
        this._error.set(err);
        this._loading.set(false);
      },
    });
  }

  next(): void {
    if (this.canGoNext()) this.goTo(this._page() + 1, this._size());
  }

  prev(): void {
    this.goTo(Math.max(1, this._page() - 1), this._size());
  }

  /**
   * New size → back to page 1 (the old page number may not exist any more).
   * An empty box is ignored (Number('') would be 0). 0, -5 and 500 are sent on purpose,
   * so the API's own 400 is shown.
   */
  setSize(raw: string): void {
    if (raw.trim() === '') return;
    const size = Number(raw);
    if (!Number.isInteger(size)) return;
    this.goTo(1, size);
  }

  /** Loads only when page or size really changed. */
  private goTo(page: number, size: number): void {
    if (page === this._page() && size === this._size()) return;
    this._page.set(page);
    this._size.set(size);
    this.fetch();
  }
}
