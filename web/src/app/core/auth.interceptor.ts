import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const token = auth.token;
  const authed = token && req.url.startsWith('/api/') ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(authed).pipe(
    catchError((e: HttpErrorResponse) => {
      // Token hết hạn hoặc bị thu hồi: về trang đăng nhập.
      if (e.status === 401 && token) {
        auth.logout();
        void router.navigate(['/login']);
      }
      return throwError(() => e);
    }),
  );
};
