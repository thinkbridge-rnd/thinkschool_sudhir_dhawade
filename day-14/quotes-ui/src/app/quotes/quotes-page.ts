import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { LoadError, ListState, PagedResult, QuoteDetail, QuoteListItem } from './quote.models';
import { LoginForm } from '../auth/login-form';
import { QuoteForm } from './quote-form';
import { QuoteSignalForm } from './quote-signal-form';
import { QuotesService, formatLoadError, toLoadError } from './quotes.service';

@Component({
  selector: 'app-quotes-page',
  imports: [DatePipe, LoginForm, QuoteForm, QuoteSignalForm],
  templateUrl: './quotes-page.html',
  styleUrl: './quotes-page.css',
})
export class QuotesPage {
  private readonly quotes = inject(QuotesService);

  // ---- list state ----
  readonly page = signal(1);
  readonly size = signal(10);
  readonly listLoading = signal(false);
  readonly listError = signal<LoadError | null>(null);
  readonly listData = signal<PagedResult<QuoteListItem> | null>(null);

  // ---- detail state ----
  readonly selectedId = signal<number | null>(null);
  readonly detailLoading = signal(false);
  readonly detailError = signal<LoadError | null>(null);
  readonly detail = signal<QuoteDetail | null>(null);

  // ---- derived ----
  readonly totalCount = computed(() => this.listData()?.totalCount ?? 0);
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
    if (this.listLoading()) return 'loading';
    if (this.listError()) return 'error';
    const data = this.listData();
    if (!data || data.totalCount === 0) return 'empty';
    return 'ready';
  });
  /** Next is only possible when the list loaded fine and there is a later page. */
  readonly canGoNext = computed(
    () => this.listState() !== 'error' && this.page() < this.totalPages(),
  );
  readonly listErrorText = computed(() => {
    const e = this.listError();
    return e ? formatLoadError(e) : '';
  });
  readonly detailErrorText = computed(() => {
    const e = this.detailError();
    return e ? formatLoadError(e) : '';
  });

  // Reload the list whenever page or size changes.
  // onCleanup unsubscribes the previous request, so a slow older page can never overwrite a newer one.
  private readonly listLoader = effect((onCleanup) => {
    const page = this.page();
    const size = this.size();
    const sub = untracked(() => {
      this.listLoading.set(true);
      this.listError.set(null);
      return this.quotes.list(page, size).subscribe({
        next: (data) => {
          this.listData.set(data);
          this.listLoading.set(false);
        },
        error: (err: unknown) => {
          this.listData.set(null);
          this.listError.set(toLoadError(err));
          this.listLoading.set(false);
        },
      });
    });
    onCleanup(() => sub.unsubscribe());
  });

  // Reload the detail whenever the selected id changes. Same cancel-the-previous rule.
  private readonly detailLoader = effect((onCleanup) => {
    const id = this.selectedId();
    if (id === null) {
      untracked(() => {
        this.detail.set(null);
        this.detailError.set(null);
        this.detailLoading.set(false);
      });
      return;
    }
    const sub = untracked(() => {
      this.detailLoading.set(true);
      this.detailError.set(null);
      this.detail.set(null);
      return this.quotes.get(id).subscribe({
        next: (q) => {
          this.detail.set(q);
          this.detailLoading.set(false);
        },
        error: (err: unknown) => {
          this.detailError.set(toLoadError(err));
          this.detailLoading.set(false);
        },
      });
    });
    onCleanup(() => sub.unsubscribe());
  });

  select(id: number): void {
    this.selectedId.set(id);
  }

  prev(): void {
    this.page.update((p) => Math.max(1, p - 1));
  }

  next(): void {
    if (!this.canGoNext()) return;
    const target = this.page() + 1;
    if (Number.isInteger(target)) this.page.set(target);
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
    this.size.set(size);
    this.page.set(1);
  }
}
