import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Meta, Title } from '@angular/platform-browser';
import { EMPTY, Subject, catchError, switchMap } from 'rxjs';
import { ContactUsContent } from '../../core/models/delivery.model';
import { applyPageMeta } from '../../core/page-meta';
import { UmbracoService } from '../../core/umbraco.service';
import { RichText } from '../../shared/rich-text/rich-text';

@Component({
  selector: 'app-contact',
  imports: [RichText],
  templateUrl: './contact.html',
})
export class ContactPage {
  private readonly umbraco = inject(UmbracoService);
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly loadTrigger = new Subject<void>();

  protected readonly page = signal<ContactUsContent | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal(false);

  constructor() {
    this.loadTrigger
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          this.error.set(false);
          return this.umbraco.getContact().pipe(
            catchError(() => {
              this.loading.set(false);
              this.error.set(true);
              return EMPTY;
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((page) => {
        this.page.set(page);
        this.loading.set(false);
        applyPageMeta(this.title, this.meta, 'Contact Us', null);
      });

    this.loadTrigger.next();
  }

  protected retry(): void {
    this.loadTrigger.next();
  }
}
