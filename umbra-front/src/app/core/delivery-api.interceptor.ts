import { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '../../environments/environment';

/** The Delivery API key is required for published reads. It does not unlock drafts. */
export const deliveryApiInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.includes('/umbraco/delivery/api/') || !environment.deliveryApiKey) {
    return next(req);
  }

  return next(req.clone({ setHeaders: { 'Api-Key': environment.deliveryApiKey } }));
};
