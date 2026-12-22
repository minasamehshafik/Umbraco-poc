import { DatePipe } from '@angular/common';
import { Component, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-news-card',
  imports: [DatePipe, RouterLink],
  templateUrl: './news-card.html',
})
export class NewsCard {
  readonly heading = input.required<string>();
  readonly summary = input<string | null>(null);
  readonly date = input<string | null>(null);
  readonly imageUrl = input<string | null>(null);
  readonly imageAlt = input('');
  readonly link = input.required<string | unknown[]>();
  readonly query = input<Record<string, string> | null>(null);
  readonly locked = input(false);

  protected readonly imageFailed = signal(false);

  protected onImageError(): void {
    this.imageFailed.set(true);
  }
}
