import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { catchError, finalize, firstValueFrom, map, Observable, of, shareReplay, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface Member {
  key: string;
  name: string;
  email: string;
  groups: string[];
}

interface AuthResponse {
  accessToken: string;
  expiresIn: number;
  member: Member;
}

const AUTH_API = `${environment.umbracoBaseUrl}/api/v1/auth`;

/**
 * Member session: the access token stays in memory, and the refresh token is an httpOnly cookie
 * sent only to /api/v1/auth. A returning browser is restored with a silent refresh.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  private readonly token = signal<string | null>(null);
  private readonly currentMember = signal<Member | null>(null);
  private refreshTimer?: ReturnType<typeof setTimeout>;
  private refreshInFlight?: Observable<boolean>;

  readonly member = this.currentMember.asReadonly();
  readonly isLoggedIn = computed(() => this.currentMember() !== null);
  readonly canWrite = computed(() => this.hasAnyRole('Writers', 'Editors', 'Admins'));
  readonly canPublish = computed(() => this.hasAnyRole('Editors', 'Admins'));
  readonly isAdmin = computed(() => this.hasAnyRole('Admins'));

  accessToken(): string | null {
    return this.token();
  }

  init(): Promise<boolean> {
    return firstValueFrom(this.refresh());
  }

  login(email: string, password: string): Observable<Member> {
    return this.http
      .post<AuthResponse>(`${AUTH_API}/login`, { email, password }, { withCredentials: true })
      .pipe(map((response) => this.start(response)));
  }

  register(name: string, email: string, password: string): Observable<Member> {
    return this.http
      .post<AuthResponse>(`${AUTH_API}/register`, { name, email, password }, { withCredentials: true })
      .pipe(map((response) => this.start(response)));
  }

  refresh(): Observable<boolean> {
    this.refreshInFlight ??= this.http
      .post<AuthResponse>(`${AUTH_API}/refresh`, null, { withCredentials: true })
      .pipe(
        map((response) => {
          this.start(response);
          return true;
        }),
        catchError(() => {
          this.clear();
          return of(false);
        }),
        finalize(() => (this.refreshInFlight = undefined)),
        shareReplay(1),
      );
    return this.refreshInFlight;
  }

  logout(): Observable<void> {
    return this.http.post<void>(`${AUTH_API}/logout`, null, { withCredentials: true }).pipe(
      catchError(() => of(undefined)),
      finalize(() => this.clear()),
    );
  }

  updateName(name: string): Observable<Member> {
    return this.http.put<Member>(`${AUTH_API}/me`, { name }).pipe(tap((member) => this.currentMember.set(member)));
  }

  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.http.post<void>(`${AUTH_API}/me/password`, { currentPassword, newPassword });
  }

  private hasAnyRole(...roles: string[]): boolean {
    const groups = this.currentMember()?.groups ?? [];
    return roles.some((role) => groups.includes(role));
  }

  private start(response: AuthResponse): Member {
    this.token.set(response.accessToken);
    this.currentMember.set(response.member);
    clearTimeout(this.refreshTimer);
    const renewInMs = Math.max(10, response.expiresIn - 60) * 1000;
    this.refreshTimer = setTimeout(() => this.refresh().subscribe(), renewInMs);
    return response.member;
  }

  private clear(): void {
    clearTimeout(this.refreshTimer);
    this.token.set(null);
    this.currentMember.set(null);
  }
}

/** Maps an API problem onto form messages. One title covers a bad email and a bad password. */
export function errorMessages(error: unknown): string[] {
  if (!(error instanceof HttpErrorResponse)) {
    return ['Something went wrong.'];
  }

  const problem = error.error as { title?: string; errors?: Record<string, string[]> } | null;
  const validation = Object.values(problem?.errors ?? {}).flat();
  if (validation.length) {
    return validation;
  }

  if (error.status === 429) {
    return ['Too many attempts. Please wait a minute and try again.'];
  }

  return [problem?.title ?? 'Something went wrong.'];
}
