import { Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Title } from '@angular/platform-browser';
import { AuthService, errorMessages } from '../../core/auth/auth.service';

@Component({
  selector: 'app-account',
  imports: [ReactiveFormsModule],
  templateUrl: './account.html',
})
export class AccountPage {
  protected readonly auth = inject(AuthService);
  protected readonly nameMessage = signal<string | null>(null);
  protected readonly passwordMessage = signal<string | null>(null);
  protected readonly nameErrors = signal<string[]>([]);
  protected readonly passwordErrors = signal<string[]>([]);

  protected readonly nameForm = new FormGroup({
    name: new FormControl(this.auth.member()?.name ?? '', {
      nonNullable: true,
      validators: [Validators.required, Validators.minLength(2)],
    }),
  });

  protected readonly passwordForm = new FormGroup({
    currentPassword: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    newPassword: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(10)] }),
  });

  constructor() {
    inject(Title).setTitle('Your account');
  }

  protected saveName(): void {
    this.nameErrors.set([]);
    this.nameMessage.set(null);
    if (this.nameForm.invalid) {
      this.nameForm.markAllAsTouched();
      return;
    }

    this.auth.updateName(this.nameForm.controls.name.value).subscribe({
      next: () => this.nameMessage.set('Name saved.'),
      error: (error: unknown) => this.nameErrors.set(errorMessages(error)),
    });
  }

  protected savePassword(): void {
    this.passwordErrors.set([]);
    this.passwordMessage.set(null);
    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }

    const { currentPassword, newPassword } = this.passwordForm.getRawValue();
    this.auth.changePassword(currentPassword, newPassword).subscribe({
      next: () => {
        this.passwordForm.reset();
        this.passwordMessage.set('Password updated.');
      },
      error: (error: unknown) => this.passwordErrors.set(errorMessages(error)),
    });
  }
}
