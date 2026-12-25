import { Component, effect, inject, input, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from './auth.service';
import { LoginForm } from './login-form';

@Component({
  selector: 'app-login-page',
  imports: [LoginForm],
  template: '<main><app-login-form /></main>',
  styles: 'main { padding: 1.5rem; font-family: system-ui, sans-serif; }',
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** From ?returnUrl=, set by authGuard. */
  readonly returnUrl = input<string>();

  // Also runs when someone who is already logged in opens /login.
  // navigateByUrl only moves inside this app, so returnUrl can't send the user to another site.
  private readonly leaveWhenLoggedIn = effect(() => {
    if (!this.auth.isLoggedIn()) return;
    const target = untracked(this.returnUrl) || '/quotes';
    // replaceUrl: the Back button doesn't return to the login page.
    void this.router.navigateByUrl(target, { replaceUrl: true });
  });
}
