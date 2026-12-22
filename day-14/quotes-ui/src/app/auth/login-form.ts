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
import { notBlank } from '../forms/validators';
import { formatLoadError, toLoadError } from '../quotes/quotes.service';
import { AuthService } from './auth.service';

type Field = 'email' | 'password';

@Component({
  selector: 'app-login-form',
  imports: [ReactiveFormsModule],
  templateUrl: './login-form.html',
  styleUrl: '../forms/form.css',
})
export class LoginForm {
  readonly auth = inject(AuthService);
  private readonly injector = inject(Injector);

  readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, notBlank]],
    password: ['', [Validators.required, notBlank]],
  });

  private readonly emailInput = viewChild<ElementRef<HTMLInputElement>>('emailInput');
  private readonly passwordInput = viewChild<ElementRef<HTMLInputElement>>('passwordInput');
  private readonly status = viewChild.required<ElementRef<HTMLElement>>('status');

  readonly submitted = signal(false);
  readonly loggingIn = signal(false);
  readonly serverError = signal<string | null>(null);

  readonly statusText = computed(() => {
    if (this.loggingIn()) return 'Logging in...';
    if (this.auth.isLoggedIn()) return 'Logged in';
    return '';
  });

  showError(field: Field): boolean {
    const c = this.form.controls[field];
    return c.invalid && (c.touched || this.submitted());
  }

  errorFor(field: Field): string {
    return field === 'email' ? 'Email is required.' : 'Password is required.';
  }

  submit(): void {
    if (this.loggingIn()) return;
    this.submitted.set(true);
    this.serverError.set(null);

    if (this.form.invalid) {
      this.focusFirstInvalid();
      return;
    }

    this.loggingIn.set(true);
    this.auth.login(this.form.getRawValue()).subscribe({
      next: () => {
        this.loggingIn.set(false);
        this.form.reset();
        this.submitted.set(false);
        // The form (and the focused field or button in it) is removed on this render.
        // Move focus to "Logged in" so it doesn't fall back to <body>. Only here, never on load.
        afterNextRender(() => this.status().nativeElement.focus(), { injector: this.injector });
      },
      error: (err: unknown) => {
        this.loggingIn.set(false);
        const e = toLoadError(err);
        // 401 has no body: say what it means instead of a bare "Unauthorized".
        this.serverError.set(
          e.status === 401 ? '401: Wrong email or password.' : formatLoadError(e),
        );
      },
    });
  }

  private focusFirstInvalid(): void {
    const target = this.form.controls.email.invalid ? this.emailInput() : this.passwordInput();
    // After the render, so the error and aria-describedby exist when focus lands.
    afterNextRender(() => target?.nativeElement.focus(), { injector: this.injector });
  }
}
