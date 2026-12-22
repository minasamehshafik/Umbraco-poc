import { Component, computed, input, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { resolveMediaUrl, withImageWidth } from '../../core/media-url';
import { HeroProperties } from '../../core/models/delivery.model';
import { RichText } from '../rich-text/rich-text';

@Component({
  selector: 'app-hero',
  imports: [RichText],
  templateUrl: './hero.html',
  styleUrl: './hero.scss',
})
export class Hero {
  readonly properties = input.required<HeroProperties>();
  /** The first hero heading on the page is the document h1. */
  readonly primary = input(false);

  protected readonly imageFailed = signal(false);

  protected readonly imageUrl = computed(() =>
    withImageWidth(
      resolveMediaUrl(this.properties().backgroundImage?.[0]?.url, environment.umbracoBaseUrl),
      2400,
    ),
  );

  protected readonly imagePosition = computed(() => {
    const point = this.properties().backgroundImage?.[0]?.focalPoint;
    if (!point) {
      return 'center';
    }

    return `${point.left * 100}% ${point.top * 100}%`;
  });

  protected readonly showImage = computed(() => Boolean(this.imageUrl()) && !this.imageFailed());

  protected readonly visible = computed(() => {
    const properties = this.properties();
    return Boolean(
      properties.heading?.trim() ||
        properties.subheading?.trim() ||
        properties.description?.markup?.trim() ||
        this.imageUrl(),
    );
  });

  protected onImageError(): void {
    this.imageFailed.set(true);
  }
}
