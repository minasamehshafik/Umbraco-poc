import { environment } from '../../environments/environment';
import { resolveMediaUrl, withImageWidth } from './media-url';
import { NewsItemContent } from './models/delivery.model';

export function newsHeading(item: NewsItemContent): string {
  return item.properties.newsTitle?.trim() || item.name;
}

export function newsImage(item: NewsItemContent, width = 2000): { url: string; alt: string } | null {
  const media = item.properties.featuredImage?.[0];
  const url = withImageWidth(resolveMediaUrl(media?.url, environment.umbracoBaseUrl), width);
  if (!url) {
    return null;
  }

  return { url, alt: media?.name?.trim() || newsHeading(item) };
}
