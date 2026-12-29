import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.accessToken();
  const workspaceId = auth.workspaceId();

  const headers: Record<string, string> = {};
  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }
  if (workspaceId) {
    headers['X-Workspace-Id'] = workspaceId;
  }

  const authorized = req.clone({
    setHeaders: headers,
    withCredentials: true,
  });

  return next(authorized).pipe(
    catchError((error: HttpErrorResponse) => {
      const isAuthCall = req.url.includes('/api/auth/') || req.url.includes('/api/setup/');
      if (error.status !== 401 || isAuthCall) {
        return throwError(() => error);
      }

      return from(auth.refreshSession()).pipe(
        switchMap((ok) => {
          if (!ok) {
            return throwError(() => error);
          }

          const retryHeaders: Record<string, string> = {};
          const nextToken = auth.accessToken();
          const nextWorkspace = auth.workspaceId();
          if (nextToken) {
            retryHeaders['Authorization'] = `Bearer ${nextToken}`;
          }
          if (nextWorkspace) {
            retryHeaders['X-Workspace-Id'] = nextWorkspace;
          }

          return next(req.clone({ setHeaders: retryHeaders, withCredentials: true }));
        }),
      );
    }),
  );
};
