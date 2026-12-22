import { HttpClient } from '@angular/common/http';
import { Component, inject, OnDestroy, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Title } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { errorMessages } from '../../core/auth/auth.service';
import { DeskItem } from './desk';

const MAX_IMAGE_BYTES = 5 * 1024 * 1024;
const ALLOWED_IMAGE_TYPES = new Set(['image/jpeg', 'image/png', 'image/webp']);

@Component({
  selector: 'app-news-create',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './news-create.html',
})
export class NewsCreatePage implements OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  protected readonly pending = signal(false);
  protected readonly submitted = signal(false);
  protected readonly serverErrors = signal<string[]>([]);
  protected readonly imageError = signal<string | null>(null);
  protected readonly imagePreview = signal<string | null>(null);
  private imageFile: File | null = null;
  private previewUrl: string | null = null;

  protected readonly form = new FormGroup({
    title: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(255)],
    }),
    summary: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
    content: new FormControl('', { nonNullable: true }),
    publishedDate: new FormControl(today(), { nonNullable: true }),
  });

  constructor() {
    inject(Title).setTitle('New story');
  }

  ngOnDestroy(): void {
    this.revokePreview();
  }

  protected invalid(name: 'title' | 'summary' | 'content' | 'publishedDate'): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || this.submitted());
  }

  protected message(name: 'title' | 'summary'): string {
    const errors = this.form.controls[name].errors;
    if (errors?.['required']) {
      return 'This field is required.';
    }
    if (errors?.['maxlength'] && name === 'title') {
      return 'Use 255 characters or fewer.';
    }
    if (errors?.['maxlength']) {
      return 'Use 2000 characters or fewer.';
    }
    return '';
  }

  protected onImage(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    this.imageError.set(null);
    this.revokePreview();
    this.imageFile = null;

    if (!file) {
      return;
    }

    if (!ALLOWED_IMAGE_TYPES.has(file.type)) {
      this.imageError.set('Use a JPEG, PNG, or WebP image.');
      input.value = '';
      return;
    }

    if (file.size > MAX_IMAGE_BYTES) {
      this.imageError.set('The featured image must be 5 MB or smaller.');
      input.value = '';
      return;
    }

    this.imageFile = file;
    this.previewUrl = URL.createObjectURL(file);
    this.imagePreview.set(this.previewUrl);
  }

  protected submit(): void {
    this.submitted.set(true);
    this.serverErrors.set([]);
    if (this.form.invalid || this.imageError() || this.pending()) {
      this.form.markAllAsTouched();
      return;
    }

    const { title, summary, content, publishedDate } = this.form.getRawValue();
    const body = new FormData();
    body.set('title', title.trim());
    if (summary.trim()) {
      body.set('summary', summary.trim());
    }
    if (content.trim()) {
      body.set('content', content.trim());
    }
    if (publishedDate) {
      body.set('publishedDate', publishedDate);
    }
    if (this.imageFile) {
      body.set('image', this.imageFile, this.imageFile.name);
    }

    this.pending.set(true);
    this.http.post<DeskItem>(`${environment.umbracoBaseUrl}/api/v1/editor/news`, body).subscribe({
      next: () => {
        void this.router.navigateByUrl('/manage');
      },
      error: (error: unknown) => {
        this.pending.set(false);
        this.serverErrors.set(errorMessages(error));
      },
    });
  }

  private revokePreview(): void {
    if (this.previewUrl) {
      URL.revokeObjectURL(this.previewUrl);
      this.previewUrl = null;
    }
    this.imagePreview.set(null);
  }
}

function today(): string {
  const now = new Date();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${now.getFullYear()}-${month}-${day}`;
}
