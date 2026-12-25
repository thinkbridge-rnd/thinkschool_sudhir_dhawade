import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { QuotesStore } from './quotes-store';

/** Shows the QuotesStore and calls its methods. Holds no state of its own. */
@Component({
  selector: 'app-quotes-page',
  imports: [RouterLink],
  templateUrl: './quotes-page.html',
  styleUrl: './quotes-page.css',
})
export class QuotesPage {
  protected readonly store = inject(QuotesStore);

  constructor() {
    // Same page and size as last time, but fresh data: a quote just added can appear.
    this.store.load();
  }
}
