import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { environment } from '../../../environments/environment';
import { AuthService, errorMessages } from '../../core/auth/auth.service';

interface MemberRow {
  key: string;
  name: string;
  email: string;
  roles: string[];
  isApproved: boolean;
  isLockedOut: boolean;
}

const ASSIGNABLE = ['Writers', 'Editors', 'Admins'] as const;

@Component({
  selector: 'app-members-admin',
  templateUrl: './members-admin.html',
})
export class MembersAdminPage {
  private readonly http = inject(HttpClient);
  protected readonly auth = inject(AuthService);
  protected readonly roles = ASSIGNABLE;
  protected readonly members = signal<MemberRow[]>([]);
  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly notice = signal<string | null>(null);

  constructor() {
    inject(Title).setTitle('Members');
    this.load();
  }

  protected load(): void {
    this.status.set('loading');
    this.http.get<MemberRow[]>(`${environment.umbracoBaseUrl}/api/v1/admin/members`).subscribe({
      next: (members) => {
        this.members.set(members);
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  protected hasRole(member: MemberRow, role: string): boolean {
    return member.roles.includes(role);
  }

  protected toggle(member: MemberRow, role: string, checked: boolean): void {
    const roles = new Set(member.roles.filter((item) => ASSIGNABLE.includes(item as (typeof ASSIGNABLE)[number])));
    if (checked) {
      roles.add(role);
    } else {
      roles.delete(role);
    }

    this.notice.set(null);
    this.http
      .put<MemberRow>(`${environment.umbracoBaseUrl}/api/v1/admin/members/${member.key}/roles`, {
        roles: [...roles],
      })
      .subscribe({
        next: (updated) => {
          this.members.update((rows) => rows.map((row) => (row.key === updated.key ? updated : row)));
          this.notice.set(`${updated.name} will see the new role on their next sign-in or token refresh.`);
        },
        error: (error: unknown) => this.notice.set(errorMessages(error).join(' ')),
      });
  }
}
