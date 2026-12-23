import { Component } from '@angular/core';
import { QuotesPage } from './quotes/quotes-page';

@Component({
  selector: 'app-root',
  imports: [QuotesPage],
  template: '<app-quotes-page />',
})
export class App {}
