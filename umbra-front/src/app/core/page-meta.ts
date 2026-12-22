import { Meta, Title } from '@angular/platform-browser';

export function documentTitle(
  metaTitle: string | null | undefined,
  pageTitle: string | null | undefined,
  label: string,
): string {
  const fromMeta = metaTitle?.trim();
  if (fromMeta) {
    return fromMeta;
  }

  const fromPage = pageTitle?.trim();
  if (fromPage) {
    return fromPage;
  }

  return label;
}

export function applyPageMeta(
  title: Title,
  meta: Meta,
  documentTitleText: string,
  description: string | null | undefined,
): void {
  title.setTitle(documentTitleText);

  const text = description?.trim();
  if (text) {
    meta.updateTag({ name: 'description', content: text });
    return;
  }

  meta.removeTag('name="description"');
}
