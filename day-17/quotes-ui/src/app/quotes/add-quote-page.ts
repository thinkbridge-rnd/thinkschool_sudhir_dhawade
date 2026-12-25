import { Component } from '@angular/core';
import { LoginForm } from '../auth/login-form';
import { QuoteForm } from './quote-form';

/** LoginForm stays here so that, after a 401 on save, the user can log in without losing the text. */
@Component({
  selector: 'app-add-quote-page',
  imports: [LoginForm, QuoteForm],
  template: `
    <main>
      <app-login-form />
      <app-quote-form />
    </main>
  `,
  styles: 'main { padding: 1.5rem; font-family: system-ui, sans-serif; }',
})
export class AddQuotePage {}
