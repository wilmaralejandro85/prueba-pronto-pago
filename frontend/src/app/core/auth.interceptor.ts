import { HttpInterceptorFn } from '@angular/common/http';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const token = localStorage.getItem('pp_token');
  let headers = req.headers;

  if (token) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  if (
    req.method === 'POST' &&
    !req.url.includes('/demo-login') &&
    !headers.has('Idempotency-Key')
  ) {
    headers = headers.set('Idempotency-Key', crypto.randomUUID());
  }

  return next(req.clone({ headers }));
};