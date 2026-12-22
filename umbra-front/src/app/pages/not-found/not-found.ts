import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Meta, Title } from '@angular/platform-browser';
import { applyPageMeta } from '../../core/page-meta';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink],
  templateUrl: './not-found.html',
})
export class NotFoundPage {
  constructor() {
    applyPageMeta(inject(Title), inject(Meta), 'Page not found', null);
  }
}
