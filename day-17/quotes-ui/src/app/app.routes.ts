import { Routes } from '@angular/router';
import { authGuard } from './auth/auth.guard';
import { QuotesPage } from './quotes/quotes-page';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'quotes' },
  { path: 'quotes', component: QuotesPage },
  // Must stay above quotes/:id: the first match wins, so "new" is never read as an id.
  {
    path: 'quotes/new',
    canActivate: [authGuard],
    loadComponent: () => import('./quotes/add-quote-page').then((m) => m.AddQuotePage),
  },
  {
    path: 'quotes/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./quotes/quote-detail-page').then((m) => m.QuoteDetailPage),
  },
  {
    path: 'login',
    loadComponent: () => import('./auth/login-page').then((m) => m.LoginPage),
  },
];
