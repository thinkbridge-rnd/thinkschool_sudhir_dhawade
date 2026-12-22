import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService } from '../auth/auth.service';
import { notBlank } from '../forms/validators';
import { QuotesService, formatLoadError, toLoadError } from './quotes.service';

/** Same limits as Quote.Create in the API. Lengths are counted BEFORE trimming, like the API. */
export const AUTHOR_MAX = 200;
export const TEXT_MAX = 1000;

type Field = 'author' | 'text';

@Component({
  selector: 'app-quote-form',
  imports: [ReactiveFormsModule],
  templateUrl: './quote-form.html',
  styleUrl: '../forms/form.css',
})
export class QuoteForm {
  private readonly quotes = inject(QuotesService);
  private readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);

  readonly form = inject(NonNullableFormBuilder).group({
    author: ['', [Validators.required, notBlank, Validators.maxLength(AUTHOR_MAX)]],
    text: ['', [Validators.required, notBlank, Validators.maxLength(TEXT_MAX)]],
  });

  private readonly authorInput = viewChild<ElementRef<HTMLInputElement>>('authorInput');
  private readonly textInput = viewChild<ElementRef<HTMLTextAreaElement>>('textInput');

  readonly submitted = signal(false);
  readonly saving = signal(false);
  readonly saved = signal(false);
  readonly serverError = signal<string | null>(null);

  readonly statusText = computed(() => {
    if (this.saving()) return 'Saving...';
    if (this.saved()) return 'Quote saved.';
    return '';
  });

  /** An error shows only after the field was touched (blurred) or after a submit attempt. */
  showError(field: Field): boolean {
    const c = this.form.controls[field];
    return c.invalid && (c.touched || this.submitted());
  }

  errorFor(field: Field): string {
    const c = this.form.controls[field];
    const label = field === 'author' ? 'Author' : 'Text';
    const max = field === 'author' ? AUTHOR_MAX : TEXT_MAX;
    if (c.hasError('required') || c.hasError('blank')) return `${label} is required.`;
    if (c.hasError('maxlength')) {
      return `${label} must be ${max} characters or fewer (now ${c.value.length}).`;
    }
    return '';
  }

  submit(): void {
    // A second submit while saving is ignored, so one quote is never saved twice.
    if (this.saving()) return;
    this.submitted.set(true);
    this.saved.set(false);
    this.serverError.set(null);

    if (this.form.invalid) {
      this.focusFirstInvalid();
      return;
    }

    this.saving.set(true);
    const { author, text } = this.form.getRawValue();
    this.quotes.create({ author, text }).subscribe({
      next: () => {
        this.saving.set(false);
        this.form.reset();
        this.submitted.set(false);
        this.saved.set(true);
      },
      error: (err: unknown) => {
        this.saving.set(false);
        // What the user typed stays in the form.
        const e = toLoadError(err);
        if (e.status === 401) {
          this.auth.clearToken(); // shows the login form again
          this.serverError.set(`${formatLoadError(e)} Log in, then save again.`);
        } else {
          this.serverError.set(formatLoadError(e));
        }
      },
    });
  }

  private focusFirstInvalid(): void {
    const target = this.form.controls.author.invalid ? this.authorInput() : this.textInput();
    // After the render, so the error and aria-describedby exist when focus lands.
    afterNextRender(() => target?.nativeElement.focus(), { injector: this.injector });
  }
}
