import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthResponse, SetupStatusResponse, UserDto, WorkspaceDto } from './models';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  readonly accessToken = signal<string | null>(null);
  readonly user = signal<UserDto | null>(null);
  readonly workspaces = signal<WorkspaceDto[]>([]);
  readonly workspaceId = signal<string | null>(null);
  readonly ready = signal(false);
  readonly requiresBootstrap = signal(false);

  readonly isAuthenticated = computed(() => this.user() !== null);
  readonly currentWorkspace = computed(() =>
    this.workspaces().find((workspace) => workspace.id === this.workspaceId()) ?? null,
  );

  async initialize(): Promise<void> {
    try {
      const status = await firstValueFrom(this.http.get<SetupStatusResponse>('/api/setup/status'));
      this.requiresBootstrap.set(status.requiresBootstrap);
      if (!status.requiresBootstrap) {
        await this.refreshSession();
      }
    } catch {
      this.clearSession();
    } finally {
      this.ready.set(true);
    }
  }

  async bootstrap(payload: {
    displayName: string;
    email: string;
    password: string;
    workspaceName: string;
  }): Promise<void> {
    const response = await firstValueFrom(this.http.post<AuthResponse>('/api/setup/bootstrap', payload));
    this.applySession(response);
    this.requiresBootstrap.set(false);
  }

  async login(email: string, password: string): Promise<void> {
    const response = await firstValueFrom(this.http.post<AuthResponse>('/api/auth/login', { email, password }));
    this.applySession(response);
  }

  async acceptInvitation(token: string, displayName: string, password: string): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<AuthResponse>('/api/invitations/accept', { token, displayName, password }),
    );
    this.applySession(response);
  }

  async refreshSession(): Promise<boolean> {
    try {
      const response = await firstValueFrom(
        this.http.post<AuthResponse>('/api/auth/refresh', {}, { withCredentials: true }),
      );
      this.applySession(response);
      return true;
    } catch {
      this.clearSession();
      return false;
    }
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', {}, { withCredentials: true }));
    } finally {
      this.clearSession();
      await this.router.navigateByUrl('/entrar');
    }
  }

  selectWorkspace(workspaceId: string): void {
    this.workspaceId.set(workspaceId);
  }

  private applySession(response: AuthResponse): void {
    this.accessToken.set(response.accessToken);
    this.user.set(response.user);
    this.workspaces.set(response.workspaces);
    this.workspaceId.set(response.workspaces[0]?.id ?? null);
  }

  private clearSession(): void {
    this.accessToken.set(null);
    this.user.set(null);
    this.workspaces.set([]);
    this.workspaceId.set(null);
  }
}
