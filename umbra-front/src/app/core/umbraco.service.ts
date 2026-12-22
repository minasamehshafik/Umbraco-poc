import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from './auth/auth.service';
import { CONTENT_PATHS } from './content-paths';
import {
  AboutUsContent,
  ContactUsContent,
  DeliveryList,
  HomePageContent,
  MemberTeaser,
  NewsItemContent,
  NewsItemProperties,
} from './models/delivery.model';

type LoadStatus = 'idle' | 'loading' | 'ready' | 'error';

@Injectable({ providedIn: 'root' })
export class UmbracoService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly origin = environment.umbracoBaseUrl.replace(/\/$/, '');

  private readonly homeState = signal<{ status: LoadStatus; page: HomePageContent | null }>({
    status: 'idle',
    page: null,
  });

  private readonly newsState = signal<{ status: LoadStatus; items: NewsItemContent[] }>({
    status: 'idle',
    items: [],
  });

  private readonly teaserState = signal<{ status: LoadStatus; items: MemberTeaser[] }>({
    status: 'idle',
    items: [],
  });

  private newsRequest = 0;
  private teaserRequest = 0;

  readonly homePage = computed(() => this.homeState().page);
  readonly homeStatus = computed(() => this.homeState().status);
  readonly newsItems = computed(() => this.newsState().items);
  readonly newsStatus = computed(() => this.newsState().status);
  readonly teasers = computed(() => this.teaserState().items);
  readonly teaserStatus = computed(() => this.teaserState().status);

  constructor() {
    let started = false;
    effect(() => {
      const loggedIn = this.auth.isLoggedIn();
      if (!started) {
        started = true;
        void loggedIn;
        return;
      }

      untracked(() => {
        if (this.newsState().status === 'idle') {
          return;
        }

        this.fetchNews();
        this.fetchTeasers();
      });
    });
  }

  ensureHome(): void {
    const status = this.homeState().status;
    if (status === 'loading' || status === 'ready') {
      return;
    }

    this.fetchHome();
  }

  reloadHome(): void {
    if (this.homeState().status === 'loading') {
      return;
    }

    this.fetchHome();
  }

  ensureNews(): void {
    const status = this.newsState().status;
    if (status === 'loading' || status === 'ready') {
      return;
    }

    this.fetchNews();
    this.fetchTeasers();
  }

  reloadNews(): void {
    this.fetchNews();
    this.fetchTeasers();
  }

  getNewsItem(id: string): Observable<NewsItemContent> {
    return this.getByPath<NewsItemContent>(id);
  }

  getAbout(): Observable<AboutUsContent> {
    return this.getByPath<AboutUsContent>(CONTENT_PATHS.about);
  }

  getContact(): Observable<ContactUsContent> {
    return this.getByPath<ContactUsContent>(CONTENT_PATHS.contact);
  }

  private fetchHome(): void {
    this.homeState.update((state) => ({ ...state, status: 'loading' }));
    this.getByPath<HomePageContent>(CONTENT_PATHS.home).subscribe({
      next: (page) => this.homeState.set({ status: 'ready', page }),
      error: () => this.homeState.update((state) => ({ status: 'error', page: state.page })),
    });
  }

  private fetchNews(): void {
    const requestId = ++this.newsRequest;
    if (this.newsState().items.length === 0) {
      this.newsState.update((state) => ({ ...state, status: 'loading' }));
    }

    const params = new HttpParams()
      .set('fetch', `children:${environment.newsContainerKey}`)
      .set('filter', 'contentType:newsItem')
      .set('take', '100');

    this.http
      .get<DeliveryList<NewsItemProperties>>(`${this.origin}/umbraco/delivery/api/v2/content`, {
        headers: { Accept: 'application/json' },
        params,
      })
      .subscribe({
        next: (result) => {
          if (requestId !== this.newsRequest) {
            return;
          }

          const items = [...(result.items ?? [])].sort((left, right) => newsTimestamp(right) - newsTimestamp(left));
          this.newsState.set({ status: 'ready', items });
        },
        error: () => {
          if (requestId !== this.newsRequest) {
            return;
          }

          this.newsState.update((state) => ({
            status: state.items.length > 0 ? 'ready' : 'error',
            items: state.items,
          }));
        },
      });
  }

  private fetchTeasers(): void {
    const requestId = ++this.teaserRequest;
    if (this.auth.isLoggedIn()) {
      this.teaserState.set({ status: 'ready', items: [] });
      return;
    }

    if (this.teaserState().items.length === 0) {
      this.teaserState.update((state) => ({ ...state, status: 'loading' }));
    }

    const params = new HttpParams().set('parentId', environment.newsContainerKey);
    this.http.get<MemberTeaser[]>(`${this.origin}/api/v1/members-only/teasers`, { params }).subscribe({
      next: (items) => {
        if (requestId !== this.teaserRequest) {
          return;
        }

        this.teaserState.set({ status: 'ready', items: items ?? [] });
      },
      error: () => {
        if (requestId !== this.teaserRequest) {
          return;
        }

        this.teaserState.update((state) => ({
          status: state.items.length > 0 ? 'ready' : 'error',
          items: state.items,
        }));
      },
    });
  }

  private getByPath<T>(path: string): Observable<T> {
    const itemPath = path ? `${this.origin}/umbraco/delivery/api/v2/content/item/${path}` : `${this.origin}/umbraco/delivery/api/v2/content/item/`;
    return this.http.get<T>(itemPath, {
      headers: { Accept: 'application/json' },
    });
  }
}

function newsTimestamp(item: NewsItemContent): number {
  const parsed = Date.parse(item.properties.publishedDate ?? '');
  return Number.isNaN(parsed) ? 0 : parsed;
}
