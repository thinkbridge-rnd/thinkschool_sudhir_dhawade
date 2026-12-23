import { Component, Injector, afterNextRender, computed, inject, signal } from '@angular/core';
import {
  FormField,
  FormRoot,
  form,
  maxLengthError,
  readonly,
  requiredError,
  schema,
  validate,
} from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { AppError } from '../http/error.interceptor';
import { AUTHOR_MAX, TEXT_MAX } from './quote-form';
import { CreateQuoteRequest } from './quote.models';
import { QuotesService } from './quotes.service';

const emptyQuote = (): CreateQuoteRequest => ({ author: '', text: '' });

/**
 * Same rules as the API: only spaces is rejected, and the length is counted BEFORE trimming.
 * Not the built-in required() and maxLength() rules: [formField] turns those into native
 * attributes, and a native maxlength makes the browser cut the text silently.
 */
function textError(label: string, value: string, max: number) {
  if (value.trim() === '') return requiredError({ message: `${label} is required.` });
  if (value.length > max) {
    return maxLengthError(max, {
      message: `${label} must be ${max} characters or fewer (now ${value.length}).`,
    });
  }
  return undefined;
}

const quoteSchema = schema<CreateQuoteRequest>((quote) => {
  validate(quote.author, ({ value }) => textError('Author', value(), AUTHOR_MAX));
  validate(quote.text, ({ value }) => textError('Text', value(), TEXT_MAX));
  // Set on the root, so both fields inherit it. Nothing typed during the save can be lost.
  readonly(quote, ({ state }) => state.submitting());
});

/** The Signal Forms (experimental) version of QuoteForm. */
@Component({
  selector: 'app-quote-signal-form',
  imports: [FormField, FormRoot],
  templateUrl: './quote-signal-form.html',
  styleUrl: '../forms/form.css',
})
export class QuoteSignalForm {
  private readonly quotes = inject(QuotesService);
  private readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);

  private readonly model = signal(emptyQuote());

  // [formRoot] calls submit(), which marks every field touched, then runs onInvalid or action.
  // While action is running, submit() returns early, so one quote is never saved twice.
  readonly form = form(this.model, quoteSchema, {
    submission: {
      action: () => this.save(),
      onInvalid: () => {
        this.clearMessages();
        this.focusFirstInvalid();
      },
    },
  });

  readonly saved = signal(false);
  /**
   * Not returned from action as a submission error: that would make the form invalid until the
   * text changes, so the same quote could not be saved again after a 401 and a new login.
   */
  readonly serverError = signal<string | null>(null);

  readonly statusText = computed(() => {
    const form = this.form();
    if (form.submitting()) return 'Saving...';
    // Only until the user starts the next quote, so it never shows next to a field error.
    if (this.saved() && !form.dirty() && !form.touched()) return 'Quote saved.';
    return '';
  });

  /** A failed request never rejects: [formRoot] does not handle a rejected submit. */
  private async save(): Promise<void> {
    this.clearMessages();
    const { author, text } = this.model();
    try {
      // Only the request is in here, so every error caught below comes from errorInterceptor.
      await firstValueFrom(this.quotes.create({ author, text }));
    } catch (err: unknown) {
      // What the user typed stays in the form.
      const e = err as AppError;
      if (e.status === 401) {
        this.auth.clearToken(); // shows the login form again
        this.serverError.set(`${e.message} Log in, then save again.`);
      } else {
        this.serverError.set(e.message);
      }
      return;
    }
    this.form().reset(emptyQuote());
    this.saved.set(true);
  }

  private clearMessages(): void {
    this.saved.set(false);
    this.serverError.set(null);
  }

  private focusFirstInvalid(): void {
    // errorSummary() is sorted by position in the DOM.
    const first = this.form().errorSummary()[0]?.fieldTree;
    // After the render, so the error and aria-describedby exist when focus lands.
    afterNextRender(() => first?.().focusBoundControl(), { injector: this.injector });
  }
}
