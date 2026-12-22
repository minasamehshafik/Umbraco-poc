import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthService, errorMessages } from '../../core/auth/auth.service';

export interface DeskItem {
  key: string;
  title: string;
  summary: string | null;
  publishedDate: string | null;
  published: boolean;
  membersOnly: boolean;
  membersOnlyInherited: boolean;
}

@Component({
  selector: 'app-desk',
  imports: [DatePipe, RouterLink],
  templateUrl: './desk.html',
})
export class DeskPage {
  private readonly http = inject(HttpClient);
  protected readonly auth = inject(AuthService);
  protected readonly items = signal<DeskItem[]>([]);
  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly notice = signal<string | null>(null);

  constructor() {
    inject(Title).setTitle('News desk');
    this.load();
  }

  protected load(): void {
    this.status.set('loading');
    this.http.get<DeskItem[]>(`${environment.umbracoBaseUrl}/api/v1/editor/news`).subscribe({
      next: (items) => {
        this.items.set(items);
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  protected publish(item: DeskItem): void {
    this.act(item, 'publish');
  }

  protected unpublish(item: DeskItem): void {
    this.act(item, 'unpublish');
  }

  protected toggleAccess(item: DeskItem): void {
    this.notice.set(null);
    this.http
      .put<DeskItem>(`${environment.umbracoBaseUrl}/api/v1/editor/news/${item.key}/access`, {
        membersOnly: !item.membersOnly,
      })
      .subscribe({
        next: (updated) => this.replace(updated),
        error: (error: unknown) => this.notice.set(errorMessages(error).join(' ')),
      });
  }

  private act(item: DeskItem, action: 'publish' | 'unpublish'): void {
    this.notice.set(null);
    this.http.post<DeskItem>(`${environment.umbracoBaseUrl}/api/v1/editor/news/${item.key}/${action}`, null).subscribe({
      next: (updated) => this.replace(updated),
      error: (error: unknown) => this.notice.set(errorMessages(error).join(' ')),
    });
  }

  private replace(updated: DeskItem): void {
    this.items.update((items) => items.map((item) => (item.key === updated.key ? updated : item)));
  }
}
