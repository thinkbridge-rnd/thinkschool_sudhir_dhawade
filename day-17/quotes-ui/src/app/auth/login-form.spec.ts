import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { errorInterceptor } from '../http/error.interceptor';
import { QuotesService } from '../quotes/quotes.service';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { LoginForm } from './login-form';

const TOKEN = 'secret-access-token';
const tokenBody = {
  accessToken: TOKEN,
  expiresIn: 900,
  refreshToken: 'secret-refresh-token',
  refreshExpiresInDays: 7,
};

describe('LoginForm', () => {
  let fixture: ComponentFixture<LoginForm>;
  let http: HttpTestingController;
  let auth: AuthService;

  const settle = () => fixture.whenStable();
  const root = () => fixture.nativeElement as HTMLElement;
  const el = <T extends HTMLElement = HTMLElement>(testId: string) =>
    root().querySelector<T>(`[data-testid="${testId}"]`);
  const text = (testId: string) => el(testId)?.textContent?.trim() ?? null;
  const type = (testId: string, value: string) => {
    const input = el<HTMLInputElement>(testId)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const submit = async () => {
    el<HTMLButtonElement>('login-submit')!.click();
    await settle();
  };
  const logIn = async () => {
    type('login-email', 'ada@example.com');
    type('login-password', 'correct horse');
    await submit();
    http.expectOne('/api/auth/login').flush(tokenBody);
    await settle();
  };

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [LoginForm],
      providers: [
        provideZonelessChangeDetection(),
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    fixture = TestBed.createComponent(LoginForm);
    await settle();
  });

  // Reset even when verify() throws, so one failing test can't break the tests after it.
  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
    }
  });

  it('has labelled fields and shows no errors on first load', () => {
    expect(root().querySelector('label[for="login-email"]')).not.toBeNull();
    expect(root().querySelector('label[for="login-password"]')).not.toBeNull();
    expect(el('login-email')!.id).toBe('login-email');
    expect(el('login-password')!.id).toBe('login-password');
    expect(el('login-email-error')).toBeNull();
    expect(el('login-email')!.getAttribute('aria-invalid')).toBeNull();
  });

  it('empty submit: errors, aria links, focus on email, nothing sent', async () => {
    await submit();

    http.expectNone('/api/auth/login');
    expect(text('login-email-error')).toBe('Email is required.');
    expect(text('login-password-error')).toBe('Password is required.');
    expect(el('login-email')!.getAttribute('aria-invalid')).toBe('true');
    expect(el('login-email')!.getAttribute('aria-describedby')).toBe('login-email-error');
    expect(document.activeElement).toBe(el('login-email'));
  });

  it('focuses the password when only the password is missing', async () => {
    type('login-email', 'ada@example.com');
    await submit();

    http.expectNone('/api/auth/login');
    expect(el('login-email-error')).toBeNull();
    expect(document.activeElement).toBe(el('login-password'));
  });

  it('success: sends email + password, keeps the token in memory, hides the form, shows Logged in', async () => {
    type('login-email', 'ada@example.com');
    type('login-password', 'correct horse');
    await submit();

    expect(text('login-status')).toBe('Logging in...');
    const req = http.expectOne('/api/auth/login');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ email: 'ada@example.com', password: 'correct horse' });
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush(tokenBody);
    await settle();

    expect(auth.token()).toBe(TOKEN);
    expect(el('login-form')).toBeNull();
    expect(text('login-status')).toBe('Logged in');
    expect(el('login-status')!.getAttribute('role')).toBe('status');
    // Neither the token nor the password is ever shown.
    expect(root().textContent).not.toContain(TOKEN);
    expect(root().textContent).not.toContain('correct horse');
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it('does not move focus on page load', () => {
    expect(document.activeElement).not.toBe(el('login-status'));
    expect(document.activeElement).toBe(document.body);
  });

  it('after a successful login, moves focus to the "Logged in" status (not <body>)', async () => {
    el('login-email')!.focus(); // the user was inside the form
    await logIn();

    const status = el('login-status')!;
    expect(text('login-status')).toBe('Logged in');
    expect(document.activeElement).toBe(status);
    expect(status.getAttribute('tabindex')).toBe('-1');
  });

  it('does not move focus to the status after a failed login', async () => {
    type('login-email', 'ada@example.com');
    type('login-password', 'wrong');
    el('login-password')!.focus();
    await submit();
    http.expectOne('/api/auth/login').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(document.activeElement).toBe(el('login-password'));
  });

  it('wrong password (401, no body): shows the error, stays logged out', async () => {
    type('login-email', 'ada@example.com');
    type('login-password', 'wrong');
    await submit();

    http.expectOne('/api/auth/login').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(auth.token()).toBeNull();
    expect(el('login-form')).not.toBeNull();
    expect(text('login-error')).toBe('Wrong email or password.');
    expect(el('login-error')!.getAttribute('role')).toBe('alert');
    expect(text('login-status')).toBe('');
    expect(el<HTMLInputElement>('login-email')!.value).toBe('ada@example.com');
  });

  it('400: shows errors.credentials from the API', async () => {
    type('login-email', 'ada@example.com');
    type('login-password', 'x');
    await submit();

    http.expectOne('/api/auth/login').flush(
      { status: 400, errors: { credentials: ['Email and password are required.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();

    expect(text('login-error')).toBe('Email and password are required.');
  });

  it('sends the Authorization header only after login, and never on the login request', async () => {
    const quotes = TestBed.inject(QuotesService);

    quotes.create({ author: 'A', text: 'T' }).subscribe({ error: () => {} });
    const before = http.expectOne('/api/quotes');
    expect(before.request.headers.has('Authorization')).toBe(false);
    before.flush(null, { status: 401, statusText: 'Unauthorized' });

    await logIn();

    quotes.create({ author: 'A', text: 'T' }).subscribe();
    const after = http.expectOne('/api/quotes');
    expect(after.request.headers.get('Authorization')).toBe(`Bearer ${TOKEN}`);
    expect(after.request.headers.get('X-User-Authorization')).toBe(`Bearer ${TOKEN}`);
    after.flush({});

    // A login request made while a token exists still carries no header.
    auth.login({ email: 'x@y.z', password: 'p' }).subscribe();
    const login = http.expectOne('/api/auth/login');
    expect(login.request.headers.has('Authorization')).toBe(false);
    login.flush(tokenBody);

    // Requests outside the API never get the token.
    TestBed.inject(HttpClient).get('https://example.com/other').subscribe();
    const outside = http.expectOne('https://example.com/other');
    expect(outside.request.headers.has('Authorization')).toBe(false);
    outside.flush({});
  });

  it('shows the login form again after the token is cleared (401 on save)', async () => {
    await logIn();
    expect(el('login-form')).toBeNull();

    auth.clearToken();
    await settle();

    expect(el('login-form')).not.toBeNull();
    expect(text('login-status')).toBe('');
    expect(el<HTMLInputElement>('login-password')!.value).toBe(''); // reset after the earlier login
  });
});
