/** Ask Umbraco for a sharp rendition instead of the original multi-megapixel file. */
export function withImageWidth(url: string | null, width: number): string | null {
  if (!url) {
    return null;
  }

  const hashIndex = url.indexOf('#');
  const hash = hashIndex >= 0 ? url.slice(hashIndex) : '';
  const withoutHash = hashIndex >= 0 ? url.slice(0, hashIndex) : url;
  const [path, query = ''] = withoutHash.split('?');
  const params = new URLSearchParams(query);
  params.set('width', String(width));
  params.set('quality', '80');
  return `${path}?${params.toString()}${hash}`;
}

/** Prefix root-relative Umbraco media URLs. Absolute URLs are left unchanged. */
export function resolveMediaUrl(url: string | null | undefined, baseUrl: string): string | null {
  if (!url) {
    return null;
  }

  const trimmed = url.trim();
  if (!trimmed) {
    return null;
  }

  if (/^https?:\/\//i.test(trimmed) || trimmed.startsWith('//')) {
    return trimmed;
  }

  if (trimmed.startsWith('/media/')) {
    return `${baseUrl.replace(/\/$/, '')}${trimmed}`;
  }

  return trimmed;
}

/** Rewrite `/media/...` values in rich-text `src` and `href` attributes. */
export function rewriteMediaUrls(markup: string, baseUrl: string): string {
  return markup.replace(
    /(\s(?:src|href)\s*=\s*)(["'])(\/media\/[^"']*)\2/gi,
    (_match, attribute: string, quote: string, url: string) => {
      const resolved = resolveMediaUrl(url, baseUrl) ?? url;
      return `${attribute}${quote}${resolved}${quote}`;
    },
  );
}
