import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { authInterceptor } from '../auth/auth.interceptor';
import { AuthService } from '../auth/auth.service';
import { errorInterceptor } from '../http/error.interceptor';
import { QuoteDetail } from './quote.models';
import { QuoteForm } from './quote-form';

describe('QuoteForm', () => {
  let fixture: ComponentFixture<QuoteForm>;
  let http: HttpTestingController;

  const settle = () => fixture.whenStable();
  const root = () => fixture.nativeElement as HTMLElement;
  const el = <T extends HTMLElement = HTMLElement>(testId: string) =>
    root().querySelector<T>(`[data-testid="${testId}"]`);
  const text = (testId: string) => el(testId)?.textContent?.trim() ?? null;

  /** Types like a user: sets the value and fires 'input' (no blur, so not touched). */
  const type = (testId: string, value: string) => {
    const input = el<HTMLInputElement | HTMLTextAreaElement>(testId)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const submit = async () => {
    el<HTMLButtonElement>('quote-submit')!.click();
    await settle();
  };
  const saved = (author: string, text: string): QuoteDetail => ({
    id: 7,
    author,
    text,
    createdAt: '2026-12-22T10:00:00+00:00',
    isDeleted: false,
    ownerId: 'user-1',
  });

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [QuoteForm],
      providers: [
        provideZonelessChangeDetection(),
        provideHttpClient(withInterceptors([errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(QuoteForm);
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

  it('shows no errors on first load, and the labels are linked to the fields', () => {
    expect(el('author-error')).toBeNull();
    expect(el('text-error')).toBeNull();
    expect(el('author')!.getAttribute('aria-invalid')).toBeNull();
    expect(el('author')!.getAttribute('aria-describedby')).toBeNull();
    expect(root().querySelector('label[for="quote-author"]')).not.toBeNull();
    expect(root().querySelector('label[for="quote-text"]')).not.toBeNull();
    expect(el('author')!.id).toBe('quote-author');
    expect(el('text')!.id).toBe('quote-text');
    expect(el('author')!.hasAttribute('maxlength')).toBe(false);
    expect(el('text')!.hasAttribute('maxlength')).toBe(false);
  });

  it('shows an error after the field is touched (blur)', async () => {
    el('author')!.dispatchEvent(new Event('blur'));
    await settle();
    expect(text('author-error')).toBe('Author is required.');
    expect(el('text-error')).toBeNull();
  });

  it('empty submit: both errors, aria links, focus on author, nothing sent', async () => {
    const button = el<HTMLButtonElement>('quote-submit')!;
    expect(button.disabled).toBe(false);

    await submit();

    http.expectNone('/api/quotes');
    expect(text('author-error')).toBe('Author is required.');
    expect(text('text-error')).toBe('Text is required.');

    const author = el('author')!;
    expect(author.getAttribute('aria-invalid')).toBe('true');
    expect(author.getAttribute('aria-describedby')).toBe('quote-author-error');
    expect(document.getElementById('quote-author-error')).toBe(el('author-error'));
    expect(el('text')!.getAttribute('aria-describedby')).toBe('quote-text-error');
    expect(document.getElementById('quote-text-error')).toBe(el('text-error'));

    expect(document.activeElement).toBe(author);
  });

  it('removes aria-invalid and aria-describedby when the error is fixed', async () => {
    await submit();
    type('author', 'Ada');
    await settle();

    expect(el('author-error')).toBeNull();
    expect(el('author')!.getAttribute('aria-invalid')).toBeNull();
    expect(el('author')!.getAttribute('aria-describedby')).toBeNull();
    expect(el('text')!.getAttribute('aria-invalid')).toBe('true');
  });

  it('rejects only spaces', async () => {
    type('author', '   ');
    type('text', ' \t ');
    await submit();

    http.expectNone('/api/quotes');
    expect(text('author-error')).toBe('Author is required.');
    expect(text('text-error')).toBe('Text is required.');
    expect(document.activeElement).toBe(el('author'));
  });

  it('author: 201 characters is rejected, 200 is sent', async () => {
    type('author', 'a'.repeat(201));
    type('text', 'Hello');
    await submit();

    http.expectNone('/api/quotes');
    expect(text('author-error')).toBe('Author must be 200 characters or fewer (now 201).');
    expect(el<HTMLInputElement>('author')!.value.length).toBe(201); // not cut silently
    expect(document.activeElement).toBe(el('author'));

    type('author', 'a'.repeat(200));
    await submit();
    const req = http.expectOne('/api/quotes');
    expect((req.request.body as { author: string }).author.length).toBe(200);
    req.flush(saved('a'.repeat(200), 'Hello'), { status: 201, statusText: 'Created' });
  });

  it('counts the untrimmed length, like the API (199 letters + 2 spaces = 201)', async () => {
    type('author', ` ${'a'.repeat(199)} `);
    type('text', 'Hello');
    await submit();

    http.expectNone('/api/quotes');
    expect(text('author-error')).toContain('(now 201)');
  });

  it('text: 1001 characters is rejected (focus on text), 1000 is sent', async () => {
    type('author', 'Ada');
    type('text', 'x'.repeat(1001));
    await submit();

    http.expectNone('/api/quotes');
    expect(el('author-error')).toBeNull();
    expect(text('text-error')).toBe('Text must be 1000 characters or fewer (now 1001).');
    expect(document.activeElement).toBe(el('text'));

    type('text', 'x'.repeat(1000));
    await submit();
    const req = http.expectOne('/api/quotes');
    expect((req.request.body as { text: string }).text.length).toBe(1000);
    req.flush(saved('Ada', 'x'.repeat(1000)), { status: 201, statusText: 'Created' });
  });

  it('sends exactly { author, text } as typed, and no ownerId', async () => {
    type('author', 'Ada Lovelace');
    type('text', 'That brain of mine is something more than merely mortal.');
    await submit();

    const req = http.expectOne('/api/quotes');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      author: 'Ada Lovelace',
      text: 'That brain of mine is something more than merely mortal.',
    });
    expect(Object.keys(req.request.body as object)).toEqual(['author', 'text']);
    req.flush(saved('Ada Lovelace', 'x'), { status: 201, statusText: 'Created' });
  });

  it('while saving: shows Saving... and ignores a second submit', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    expect(text('quote-submit')).toBe('Saving...');
    expect(text('quote-status')).toBe('Saving...');
    expect(el('quote-status')!.getAttribute('role')).toBe('status');

    await submit(); // second click while the first is in flight
    const req = http.expectOne('/api/quotes'); // throws if two were sent
    req.flush(saved('Ada', 'Hello'), { status: 201, statusText: 'Created' });
    await settle();

    expect(text('quote-submit')).toBe('Save quote');
  });

  it('makes both fields readonly (not disabled) while saving, editable again after success', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    const author = el<HTMLInputElement>('author')!;
    const textBox = el<HTMLTextAreaElement>('text')!;
    // Words typed now would be erased by reset() on success without ever being sent.
    expect(author.readOnly).toBe(true);
    expect(textBox.readOnly).toBe(true);
    expect(author.disabled).toBe(false);
    expect(textBox.disabled).toBe(false);

    http.expectOne('/api/quotes').flush(saved('Ada', 'Hello'), {
      status: 201,
      statusText: 'Created',
    });
    await settle();

    expect(author.readOnly).toBe(false);
    expect(textBox.readOnly).toBe(false);
  });

  it('makes both fields editable again after a server error', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    expect(el<HTMLInputElement>('author')!.readOnly).toBe(true);
    http.expectOne('/api/quotes').flush(null, { status: 500, statusText: 'Server Error' });
    await settle();

    expect(el<HTMLInputElement>('author')!.readOnly).toBe(false);
    expect(el<HTMLTextAreaElement>('text')!.readOnly).toBe(false);
    expect(el<HTMLInputElement>('author')!.value).toBe('Ada');
  });

  it('201: shows the saved message and clears the form with no errors', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    el('author')!.dispatchEvent(new Event('blur')); // touched before saving
    await submit();

    http.expectOne('/api/quotes').flush(saved('Ada', 'Hello'), {
      status: 201,
      statusText: 'Created',
    });
    await settle();

    expect(text('quote-status')).toBe('Quote saved.');
    expect(el<HTMLInputElement>('author')!.value).toBe('');
    expect(el<HTMLTextAreaElement>('text')!.value).toBe('');
    expect(el('author-error')).toBeNull();
    expect(el('text-error')).toBeNull();
    expect(el('author')!.getAttribute('aria-invalid')).toBeNull();
    expect(el('quote-server-error')).toBeNull();
  });

  it('400: shows the API message from errors.quote, keeps the typed values', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    http.expectOne('/api/quotes').flush(
      {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { quote: ['Author must be between 1 and 200 characters.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();

    expect(text('quote-server-error')).toBe('Author must be between 1 and 200 characters.');
    expect(el('quote-server-error')!.getAttribute('role')).toBe('alert');
    expect(el<HTMLInputElement>('author')!.value).toBe('Ada');
    expect(el<HTMLTextAreaElement>('text')!.value).toBe('Hello');
    expect(text('quote-submit')).toBe('Save quote');
  });

  it('without login: no Authorization header, and the API 401 is shown', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    const req = http.expectOne('/api/quotes');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(text('quote-server-error')).toBe('You are not logged in. Log in, then save again.');
  });

  it('401 on save after login: clears the token and keeps the typed quote', async () => {
    const auth = TestBed.inject(AuthService);
    auth.login({ email: 'a@b.c', password: 'pw' }).subscribe();
    http.expectOne('/api/auth/login').flush({
      accessToken: 'expired-token',
      expiresIn: 900,
      refreshToken: 'r',
      refreshExpiresInDays: 7,
    });
    expect(auth.isLoggedIn()).toBe(true);

    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    const req = http.expectOne('/api/quotes');
    expect(req.request.headers.get('Authorization')).toBe('Bearer expired-token');
    req.flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(auth.token()).toBeNull();
    expect(auth.isLoggedIn()).toBe(false);
    expect(el<HTMLInputElement>('author')!.value).toBe('Ada');
    expect(el<HTMLTextAreaElement>('text')!.value).toBe('Hello');
    expect(text('quote-server-error')).toBe('You are not logged in. Log in, then save again.');
  });

  it('403: shows a friendly message even with no body', async () => {
    type('author', 'Ada');
    type('text', 'Hello');
    await submit();

    http.expectOne('/api/quotes').flush(null, { status: 403, statusText: 'Forbidden' });
    await settle();

    expect(text('quote-server-error')).toBe('You are not allowed to do this.');
    expect(el<HTMLInputElement>('author')!.value).toBe('Ada');
  });
});
