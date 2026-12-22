import { Component, computed, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth/auth.service';
import { UmbracoService } from './core/umbraco.service';

@Component({
  selector: 'app-root',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  private readonly router = inject(Router);
  protected readonly umbraco = inject(UmbracoService);
  protected readonly auth = inject(AuthService);

  protected readonly copyright = computed(() => {
    const text = this.umbraco.homePage()?.properties.copyRightsText?.trim();
    return text || null;
  });

  constructor() {
    this.umbraco.ensureHome();
  }

  protected retryHome(): void {
    this.umbraco.reloadHome();
  }

  protected backToTop(event: Event): void {
    event.preventDefault();
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    window.scrollTo({ top: 0, left: 0, behavior: reduceMotion ? 'auto' : 'smooth' });
    document.getElementById('top')?.focus({ preventScroll: true });
  }

  protected signOut(): void {
    this.auth.logout().subscribe(() => {
      void this.router.navigateByUrl('/');
    });
  }
}
