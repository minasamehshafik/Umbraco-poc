import { afterNextRender, Component, computed, ElementRef, inject, input } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { environment } from '../../../environments/environment';
import { rewriteMediaUrls } from '../../core/media-url';
import { RichTextValue } from '../../core/models/delivery.model';

@Component({
  selector: 'app-rich-text',
  templateUrl: './rich-text.html',
  styleUrl: './rich-text.scss',
  host: {
    '[class.inverse]': 'tone() === "inverse"',
  },
})
export class RichText {
  private readonly sanitizer = inject(DomSanitizer);
  private readonly host = inject(ElementRef<HTMLElement>);

  readonly value = input<RichTextValue | null>(null);
  /** Light text for copy placed on a dark image or brand background. */
  readonly tone = input<'default' | 'inverse'>('default');

  protected readonly html = computed<SafeHtml | null>(() => {
    const markup = this.value()?.markup?.trim();
    if (!markup) {
      return null;
    }

    const rewritten = rewriteMediaUrls(markup, environment.umbracoBaseUrl);
    return this.sanitizer.bypassSecurityTrustHtml(rewritten);
  });

  constructor() {
    afterNextRender(() => {
      this.host.nativeElement.addEventListener(
        'error',
        (event: Event) => {
          const target = event.target;
          if (!(target instanceof HTMLImageElement) || !target.isConnected) {
            return;
          }

          const note = document.createElement('p');
          note.className = 'missing-image';
          note.textContent = target.alt.trim() || 'Image unavailable';
          target.replaceWith(note);
        },
        true,
      );
    });
  }
}
