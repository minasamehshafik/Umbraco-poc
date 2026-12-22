export interface DeliveryRoute {
  path: string;
  queryString: string | null;
  startItem: {
    id: string;
    path: string;
  };
}

/** Rich text as returned by the Umbraco 18 Delivery API. */
export interface RichTextValue {
  markup: string;
  blocks: unknown[];
}

export interface DeliveryContent<TProperties> {
  contentType: string;
  name: string;
  createDate: string;
  updateDate: string;
  route: DeliveryRoute;
  id: string;
  properties: TProperties;
  cultures: Record<string, unknown>;
}

/** Image from an Umbraco media picker on the Delivery API. */
export interface MediaItem {
  focalPoint: { left: number; top: number } | null;
  crops: unknown[];
  id: string;
  name: string;
  mediaType: string;
  url: string;
  extension: string | null;
  width: number | null;
  height: number | null;
  bytes: number | null;
  properties: Record<string, unknown>;
}

export interface HeroProperties {
  heading: string | null;
  subheading: string | null;
  description: RichTextValue | null;
  backgroundImage: MediaItem[] | null;
  imageAltText: string | null;
}

export interface ContentBlock<TType extends string, TProperties> {
  contentType: TType;
  id: string;
  properties: TProperties;
}

/** One entry in the Home block list. Unknown types stay renderable as data only. */
export interface HomeSection {
  content: ContentBlock<'hero', HeroProperties> | ContentBlock<string, Record<string, unknown>>;
  settings: unknown;
}

export interface HomePageProperties {
  metaTitle: string | null;
  metaDescription: string | null;
  pageTitle: string | null;
  bodyText: RichTextValue | null;
  sections: { items: HomeSection[] | null } | null;
  copyRightsText: string | null;
}

export interface AboutUsProperties {
  metaTitle: string | null;
  metaDescription: string | null;
  bodyText: RichTextValue | null;
}

export interface ContactUsProperties {
  bodyText: RichTextValue | null;
}

export interface NewsItemProperties {
  newsTitle: string | null;
  newsSummary: string | null;
  newsContent: RichTextValue | null;
  publishedDate: string | null;
  featuredImage: MediaItem[] | null;
}

/** Paged Delivery API response. `items` is only the current page. */
export interface DeliveryList<TProperties> {
  total: number;
  items: DeliveryContent<TProperties>[];
}

export type HomePageContent = DeliveryContent<HomePageProperties>;
export type AboutUsContent = DeliveryContent<AboutUsProperties>;
export type ContactUsContent = DeliveryContent<ContactUsProperties>;
export type NewsItemContent = DeliveryContent<NewsItemProperties>;

/** Teaser for a members-only story. The body is never included. */
export interface MemberTeaser {
  id: string;
  contentType: string;
  name: string;
  path: string;
  title: string | null;
  summary: string | null;
  author: string | null;
  publishDate: string | null;
  imageUrl: string | null;
}
