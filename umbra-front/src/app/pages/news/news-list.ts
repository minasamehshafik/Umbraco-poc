import { Component, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { newsHeading, newsImage } from '../../core/news-display';
import { UmbracoService } from '../../core/umbraco.service';
import { AuthService } from '../../core/auth/auth.service';
import { resolveMediaUrl, withImageWidth } from '../../core/media-url';
import { environment } from '../../../environments/environment';
import { NewsCard } from '../../shared/news-card/news-card';

@Component({
  selector: 'app-news-list',
  imports: [NewsCard],
  templateUrl: './news-list.html',
})
export class NewsListPage {
  protected readonly umbraco = inject(UmbracoService);
  protected readonly auth = inject(AuthService);
  protected readonly newsHeading = newsHeading;
  protected readonly newsImage = newsImage;

  constructor() {
    inject(Title).setTitle('News');
    this.umbraco.reloadNews();
  }

  protected teaserImage(url: string | null): string | null {
    return withImageWidth(resolveMediaUrl(url, environment.umbracoBaseUrl), 1400);
  }
}
