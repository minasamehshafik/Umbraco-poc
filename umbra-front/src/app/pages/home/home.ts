import { Component, computed, effect, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { newsHeading, newsImage } from '../../core/news-display';
import { resolveMediaUrl, withImageWidth } from '../../core/media-url';
import { HomePageContent, HomeSection, HeroProperties } from '../../core/models/delivery.model';
import { documentTitle, applyPageMeta } from '../../core/page-meta';
import { UmbracoService } from '../../core/umbraco.service';
import { environment } from '../../../environments/environment';
import { Hero } from '../../shared/hero/hero';
import { NewsCard } from '../../shared/news-card/news-card';
import { RichText } from '../../shared/rich-text/rich-text';

@Component({
  selector: 'app-home',
  imports: [Hero, RichText, RouterLink, NewsCard],
  templateUrl: './home.html',
})
export class HomePage {
  protected readonly umbraco = inject(UmbracoService);
  protected readonly auth = inject(AuthService);
  protected readonly newsHeading = newsHeading;
  protected readonly newsImage = newsImage;
  protected readonly preview = computed(() => this.umbraco.newsItems().slice(0, 6));
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);

  constructor() {
    this.umbraco.ensureHome();
    this.umbraco.reloadNews();

    effect(() => {
      const page = this.umbraco.homePage();
      if (this.umbraco.homeStatus() !== 'ready' || !page) {
        return;
      }

      applyPageMeta(
        this.title,
        this.meta,
        documentTitle(page.properties.metaTitle, page.properties.pageTitle, 'Home'),
        page.properties.metaDescription,
      );
    });
  }

  protected retry(): void {
    this.umbraco.reloadHome();
  }

  protected retryNews(): void {
    this.umbraco.reloadNews();
  }

  protected teaserImage(url: string | null): string | null {
    return withImageWidth(resolveMediaUrl(url, environment.umbracoBaseUrl), 1400);
  }

  protected heroProperties(section: HomeSection): HeroProperties | null {
    if (section.content?.contentType !== 'hero') {
      return null;
    }

    return section.content.properties as HeroProperties;
  }

  /** Id of the hero whose heading is the page h1, when one exists. */
  protected primaryHeroId(page: HomePageContent): string | null {
    const match = (page.properties.sections?.items ?? []).find((section) =>
      Boolean(this.heroProperties(section)?.heading?.trim()),
    );
    return match?.content.id ?? null;
  }
}
