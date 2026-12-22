import { Routes } from '@angular/router';
import { adminGuard, memberGuard, writerGuard } from './core/auth/auth.guard';
import { AboutPage } from './pages/about/about';
import { ContactPage } from './pages/contact/contact';
import { HomePage } from './pages/home/home';
import { NotFoundPage } from './pages/not-found/not-found';

export const routes: Routes = [
  { path: '', component: HomePage },
  { path: 'about-us', component: AboutPage },
  { path: 'contact-us', component: ContactPage },
  {
    path: 'news',
    loadComponent: () => import('./pages/news/news-list').then((m) => m.NewsListPage),
  },
  {
    path: 'news/:id',
    loadComponent: () => import('./pages/news/news-article').then((m) => m.NewsArticlePage),
  },
  {
    path: 'login',
    loadComponent: () => import('./pages/login/login').then((m) => m.LoginPage),
  },
  {
    path: 'register',
    loadComponent: () => import('./pages/register/register').then((m) => m.RegisterPage),
  },
  {
    path: 'account',
    canActivate: [memberGuard],
    loadComponent: () => import('./pages/account/account').then((m) => m.AccountPage),
  },
  {
    path: 'manage',
    canActivate: [writerGuard],
    loadComponent: () => import('./pages/desk/desk').then((m) => m.DeskPage),
  },
  {
    path: 'manage/new',
    canActivate: [writerGuard],
    loadComponent: () => import('./pages/desk/news-create').then((m) => m.NewsCreatePage),
  },
  {
    path: 'manage/members',
    canActivate: [adminGuard],
    loadComponent: () => import('./pages/members-admin/members-admin').then((m) => m.MembersAdminPage),
  },
  { path: '**', component: NotFoundPage },
];
