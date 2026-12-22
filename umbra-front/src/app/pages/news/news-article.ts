import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Meta, Title } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, Subject, catchError, map, startWith, switchMap } from 'rxjs';
import { newsHeading, newsImage } from '../../core/news-display';
import { NewsItemContent } from '../../core/models/delivery.model';
import { applyPageMeta } from '../../core/page-meta';
import { UmbracoService } from '../../core/umbraco.service';
import { RichText } from '../../shared/rich-text/rich-text';

@Component({
  selector: 'app-news-article',
  imports: [DatePipe, RichText, RouterLink],
  templateUrl: './news-article.html',
})
export class NewsArticlePage {
  private readonly umbraco = inject(UmbracoService);
  private readonly route = inject(ActivatedRoute);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly retry$ = new Subject<void>();
  protected readonly id = toSignal(this.route.paramMap.pipe(map((params) => params.get('id') ?? '')), {
    initialValue: '',
  });

  protected readonly article = signal<NewsItemContent | null>(null);
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly locked = signal(false);
  protected readonly error = signal(false);
  protected readonly newsHeading = newsHeading;
  protected readonly newsImage = newsImage;
  protected readonly teaser = computed(
    () => this.umbraco.teasers().find((item) => item.id === this.id()) ?? null,
  );

  constructor() {
    this.route.paramMap
      .pipe(
        switchMap((params) =>
          this.retry$.pipe(
            startWith(undefined),
            switchMap(() => this.load(params.get('id') ?? '')),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((item) => {
        this.article.set(item);
        this.loading.set(false);
        applyPageMeta(this.title, this.meta, newsHeading(item), item.properties.newsSummary);
      });
  }

  protected retry(): void {
    this.retry$.next();
  }

  private load(id: string) {
    this.loading.set(true);
    this.notFound.set(false);
    this.locked.set(false);
    this.error.set(false);
    this.article.set(null);

    if (!id.trim()) {
      this.loading.set(false);
      this.notFound.set(true);
      this.title.setTitle('News not found');
      return EMPTY;
    }

    return this.umbraco.getNewsItem(id).pipe(
      catchError((error: unknown) => {
        this.loading.set(false);
        if (error instanceof HttpErrorResponse && (error.status === 401 || error.status === 403)) {
          this.locked.set(true);
          this.umbraco.reloadNews();
          this.title.setTitle('Members only');
        } else if (error instanceof HttpErrorResponse && error.status === 404) {
          this.notFound.set(true);
          this.title.setTitle('News not found');
        } else {
          this.error.set(true);
          this.title.setTitle('News');
        }
        return EMPTY;
      }),
    );
  }
}
