import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AppError } from '../http/error.interceptor';
import { QuoteDetail } from './quote.models';
import { QuotesService } from './quotes.service';

@Component({
  selector: 'app-quote-detail-page',
  imports: [DatePipe, RouterLink],
  templateUrl: './quote-detail-page.html',
  styleUrl: './quote-detail-page.css',
})
export class QuoteDetailPage {
  private readonly quotes = inject(QuotesService);

  /** The :id route param, always text. */
  readonly id = input.required<string>();

  /** The id as a number, or null when it is not a positive whole number. */
  readonly quoteId = computed(() => {
    const raw = this.id();
    const id = Number(raw);
    return /^\d+$/.test(raw) && id > 0 && Number.isSafeInteger(id) ? id : null;
  });

  readonly detailLoading = signal(false);
  readonly detailError = signal<AppError | null>(null);
  readonly detail = signal<QuoteDetail | null>(null);
  readonly detailErrorText = computed(() => this.detailError()?.message ?? '');

  // Reload the detail whenever the id changes.
  // onCleanup unsubscribes the previous request, so a slow older quote can never overwrite a newer one.
  private readonly detailLoader = effect((onCleanup) => {
    const id = this.quoteId();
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
        error: (err: AppError) => {
          this.detailError.set(err);
          this.detailLoading.set(false);
        },
      });
    });
    onCleanup(() => sub.unsubscribe());
  });
}
