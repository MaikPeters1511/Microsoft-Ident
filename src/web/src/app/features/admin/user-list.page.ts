import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AdminFailure, adminFailure } from './admin-errors';
import { AdminNotices } from './admin-notices.component';
import { AccountPage, AdminService } from './admin.service';

@Component({
  selector: 'app-user-list-page',
  imports: [ReactiveFormsModule, RouterLink, TranslocoDirective, AdminNotices],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-list.page.html',
})
export class UserListPage {
  private readonly admin = inject(AdminService);

  protected readonly form = inject(NonNullableFormBuilder).group({ search: [''] });
  protected readonly result = signal<AccountPage | null>(null);
  protected readonly failure = signal<AdminFailure | null>(null);
  protected readonly busy = signal(false);
  protected readonly pages = computed(() => {
    const current = this.result();
    return current ? Math.max(1, Math.ceil(current.total / current.pageSize)) : 1;
  });
  /** Die zuletzt abgeschickte Suche; Tippen ohne Absenden ändert das Blättern nicht. */
  private search = '';

  constructor() {
    this.load(1);
  }

  protected submit(): void {
    this.search = this.form.getRawValue().search.trim();
    this.load(1);
  }

  protected load(page: number): void {
    this.busy.set(true);
    this.failure.set(null);
    this.admin.search(this.search, page).subscribe({
      next: (result) => {
        this.busy.set(false);
        this.result.set(result);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.result.set(null);
        this.failure.set(adminFailure(error));
      },
    });
  }
}
