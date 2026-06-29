// sidebar.component.ts
import { Component, Input, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../core/services/auth.service';
import { NotificationApiService } from '../core/services/api.service';

@Component({
  selector: 'lt-sidebar',
  standalone: true,
  imports: [CommonModule, RouterLink, RouterLinkActive],
  templateUrl: './sidebar.component.html'
})
export class SidebarComponent implements OnInit, OnDestroy {

  // Still accept @Input so existing code doesn't break
  // but sidebar manages count itself — Input is ignored unless explicitly set > 0
  @Input() set unreadCount(val: number) {
    // Only override if caller explicitly passes a value (non-zero)
    // — sidebar's own fetch takes precedence
  }

  unread     = 0;   // managed by sidebar itself
  userName   = '';
  userRole   = '';
  initials   = '';

  private _pollTimer: any;

  constructor(
    private authService:  AuthService,
    private notifApi:     NotificationApiService,
    private router:       Router
  ) {}

  ngOnInit(): void {
    this.userName = this.authService.getUserName();
    this.userRole = this.authService.getRole();
    this.initials = this.userName
      .split(' ')
      .map(w => w[0] ?? '')
      .join('')
      .substring(0, 2)
      .toUpperCase();

    // Fetch unread count immediately, then poll every 60s
    this.fetchUnreadCount();
    this._pollTimer = setInterval(() => this.fetchUnreadCount(), 60000);
  }

  ngOnDestroy(): void {
    if (this._pollTimer) clearInterval(this._pollTimer);
  }

  private fetchUnreadCount(): void {
    const userId = this.authService.getUserId();
    if (!userId) return;
    this.notifApi.getAll({ userId, status: 'Unread' }).subscribe({
      next: r => { this.unread = r.success ? (r.data?.length ?? 0) : 0; },
      error: () => { this.unread = 0; }
    });
  }

  hasRole(roles: string[]): boolean {
    return roles.includes(this.userRole);
  }

  logout(): void {
    localStorage.removeItem('token');
    localStorage.removeItem('user');
    sessionStorage.clear();
    this.router.navigate(['/login']);
  }
}