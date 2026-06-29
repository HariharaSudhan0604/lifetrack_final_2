import { Component, OnInit, ChangeDetectorRef } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { CommonModule } from '@angular/common';
import { AuthService } from '../../core/services/auth.service';
import {
  PatientApiService, ProtocolApiService, SiteApiService,
  UserApiService, SiteProtocolApiService,
  EnrollmentApiService, AuditApiService,
  AdverseEventApiService, DeviationApiService,
  VisitApiService, DocumentApiService
} from '../../core/services/api.service';
import { SidebarComponent } from '../../shared/sidebar.component';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterLink, SidebarComponent],
  templateUrl: './dashboard.component.html'
})
export class DashboardComponent implements OnInit {
  userName = ''; userRole = ''; userId = 0; unreadCount = 0;

  // ── Shared ─────────────────────────────────────────────
  totalProtocols    = 0; ongoingProtocols  = 0; upcomingProtocols = 0;
  completedProtocols = 0;
  totalPatients     = 0; activePatients    = 0;
  totalSites        = 0; totalUsers        = 0;
  recentProtocols:  any[] = [];
  recentAuditLogs:  any[] = [];

  // ── Protocol status breakdown (Admin/CTM) ──────────────
  protoOngoing   = 0; protoUpcoming  = 0;
  protoCompleted = 0; protoArchived  = 0;

  // ── Site utilization (Admin) ───────────────────────────
  siteUtil: { name: string; pct: number }[] = [];

  // ── AE metrics ─────────────────────────────────────────
  aeMild = 0; aeModerate = 0; aeSevere = 0; aeCritical = 0;
  aeReported = 0; aeUnderReview = 0; aeResolved = 0; aeEscalated = 0;
  seriousAeRate = 0; aeResolutionRate = 0; aeBacklog = 0;
  aeTotal = 0;
  aeByProtocol: { title: string; mild: number; moderate: number; severe: number; critical: number }[] = [];

  // ── Deviation metrics ──────────────────────────────────
  devMinor = 0; devMajor = 0; devCritical = 0;
  devBacklog = 0; devResolutionRate = 0; devTotal = 0;
  criticalDevCount = 0;

  // ── Document metrics (RO) ──────────────────────────────
  docPending = 0; docApproved = 0; docTotal = 0; docApprovalRate = 0;
  pendingDocs: any[] = [];

  // ── Enrollment/Visit metrics (CTM/Investigator) ────────
  enrollFunnel = { registered: 0, enrolled: 0, active: 0, withdrawn: 0 };
  siteComparison: { name: string; enrollPct: number; visitPct: number }[] = [];
  protocolMilestones: { title: string; pct: number; daysLeft: number }[] = [];
  visitCompliance = 0; rescheduledRate = 0; pendingWithdrawals = 0;
  dropoutRate = 0;

  // ── Investigator specific ──────────────────────────────
  myActivePatients = 0; myProtocols: any[] = [];
  upcomingVisitsList: { date: string; patient: string; label: string; urgency: string }[] = [];
  missedPatients: { name: string; count: number }[] = [];
  myAeReported = 0; myAeResolved = 0;
  myVisitAttendance = 0;
  siteProgress: { protocol: string; site: string; enrolled: number; total: number; pct: number }[] = [];
  invWorkloadMap: { name: string; count: number; rag: string }[] = [];

  // ── Data quality (DM) ──────────────────────────────────
  completenessPerProtocol: { title: string; pct: number }[] = [];
  visitDataCompleteness = 0;

  constructor(
    private authService:     AuthService,
    private patientApi:      PatientApiService,
    private protocolApi:     ProtocolApiService,
    private siteApi:         SiteApiService,
    private userApi:         UserApiService,
    private siteProtocolApi: SiteProtocolApiService,
    private enrollmentApi:   EnrollmentApiService,
    private auditApi:        AuditApiService,
    private aeApi:           AdverseEventApiService,
    private deviationApi:    DeviationApiService,
    private visitApi:        VisitApiService,
    private documentApi:     DocumentApiService,
    private cdr:             ChangeDetectorRef,
    private router:          Router
  ) {}

  ngOnInit(): void {
    this.userName = this.authService.getUserName();
    this.userRole = this.authService.getRole();
    this.userId   = this.authService.getUserId();
    if (this.userRole === 'Patient') { this.router.navigate(['/my-dashboard']); return; }
    this.loadDashboard();
  }

  hasRole(roles: string[]): boolean { return roles.includes(this.userRole); }

  loadDashboard(): void {
    const role = this.userRole;
    if (role === 'Admin')                this.loadAdmin();
    else if (role === 'ClinicalTrialManager') this.loadCTM();
    else if (role === 'RegulatoryOfficer')    this.loadRO();
    else if (role === 'DataManager')          this.loadDM();
    else if (role === 'Investigator')         this.loadInvestigator();
  }

  // ── Admin ──────────────────────────────────────────────
  loadAdmin(): void {
    // Protocols
    this.protocolApi.getAll().subscribe(r => {
      if (!r.success) return;
      const all = r.data ?? [];
      this.protoOngoing   = all.filter(p => p.status === 'Ongoing').length;
      this.protoUpcoming  = all.filter(p => p.status === 'Upcoming').length;
      this.protoCompleted = all.filter(p => p.status === 'Completed').length;
      this.protoArchived  = all.filter(p => p.status === 'Archived').length;
      this.totalProtocols = all.length;
      this.recentProtocols = all.filter(p => p.status !== 'Archived').slice(0, 4);
      this.cdr.detectChanges();
    });
    // Patients
    this.patientApi.getAll().subscribe(r => {
      if (!r.success) return;
      this.totalPatients = r.data.length;
      this.cdr.detectChanges();
    });
    // Enrollments → active patients + funnel
    this.enrollmentApi.getAll().subscribe(r => {
      if (!r.success) return;
      const enrs = r.data ?? [];
      this.activePatients      = enrs.filter((e:any) => e.status === 'Active').length;
      this.pendingWithdrawals  = enrs.filter((e:any) => e.status === 'PendingWithdrawal').length;
      this.cdr.detectChanges();
    });
    // Sites
    this.siteApi.getAll().subscribe(r => {
      if (!r.success) return;
      this.totalSites = r.data.length;
      this.cdr.detectChanges();
    });
    // Users
    this.userApi.getAll().subscribe(r => {
      if (!r.success) return;
      this.totalUsers = r.data.length;
      this.cdr.detectChanges();
    });
    // AEs
    this.aeApi.getAll().subscribe(r => {
      if (!r.success) return;
      const aes = r.data ?? [];
      this.aeTotal        = aes.length;
      this.aeMild         = aes.filter((a:any) => a.severity === 'Mild').length;
      this.aeModerate     = aes.filter((a:any) => a.severity === 'Moderate').length;
      this.aeSevere       = aes.filter((a:any) => a.severity === 'Severe').length;
      this.aeCritical     = aes.filter((a:any) => a.severity === 'Critical').length;
      this.aeBacklog      = aes.filter((a:any) => a.status === 'Reported').length;
      this.aeResolved     = aes.filter((a:any) => a.status === 'Resolved').length;
      this.seriousAeRate  = aes.length > 0 ? Math.round(((this.aeSevere + this.aeCritical) / aes.length) * 1000) / 10 : 0;
      this.aeResolutionRate = aes.length > 0 ? Math.round((this.aeResolved / aes.length) * 1000) / 10 : 0;
      this.cdr.detectChanges();
    });
    // Deviations
    this.deviationApi.getAll().subscribe(r => {
      if (!r.success) return;
      const devs = r.data ?? [];
      this.devBacklog      = devs.filter((d:any) => d.status === 'Reported').length;
      this.criticalDevCount = devs.filter((d:any) => d.severity === 'Critical').length;
      this.cdr.detectChanges();
    });
    // Investigator workload + site utilization via siteProtocols + enrollments
    this.siteProtocolApi.getAll({}).subscribe(spRes => {
      if (!spRes.success) return;
      const sps = spRes.data ?? [];

      // Site utilization: active SiteProtocols per site name
      const siteMap = new Map<string, { active: number; total: number }>();
      sps.forEach((sp:any) => {
        const name = sp.siteName || 'Unknown';
        const entry = siteMap.get(name) ?? { active: 0, total: 0 };
        entry.total++;
        if (sp.status === 'Active') entry.active++;
        siteMap.set(name, entry);
      });
      this.siteUtil = Array.from(siteMap.entries())
        .map(([name, v]) => ({ name, pct: v.total > 0 ? Math.round((v.active / v.total) * 100) : 0 }))
        .sort((a, b) => b.pct - a.pct).slice(0, 6);
      this.cdr.detectChanges();

      this.enrollmentApi.getAll().subscribe(enrRes => {
        if (!enrRes.success) return;
        const enrs = enrRes.data ?? [];
        const invMap = new Map<string, number>();
        sps.forEach((sp:any) => {
          if (!sp.investigatorName) return;
          const myEnrs = enrs.filter((e:any) => e.siteProtocolID === sp.siteProtocolID && e.status === 'Active');
          invMap.set(sp.investigatorName, (invMap.get(sp.investigatorName) ?? 0) + myEnrs.length);
        });
        this.invWorkloadMap = Array.from(invMap.entries())
          .map(([name, count]) => ({ name, count, rag: count > 10 ? 'r' : count > 5 ? 'a' : 'g' }))
          .sort((a,b) => b.count - a.count).slice(0, 5);
        this.cdr.detectChanges();
      });
    });
    // Audit logs
    this.auditApi.getLogs({ page: 1, pageSize: 8 }).subscribe(r => {
      if (r.success) { this.recentAuditLogs = r.data?.logs ?? r.data ?? []; this.cdr.detectChanges(); }
    });
  }

  // ── CTM ────────────────────────────────────────────────
  loadCTM(): void {
    this.protocolApi.getAll().subscribe(r => {
      if (!r.success) return;
      const all = r.data ?? [];
      this.protoOngoing  = all.filter(p => p.status === 'Ongoing').length;
      this.protoUpcoming = all.filter(p => p.status === 'Upcoming').length;
      const activeProtos = all.filter(p => p.status === 'Ongoing' || p.status === 'Upcoming').slice(0, 4);
      const now = new Date();

      // Fetch enrollments to compute per-protocol enrollment rate
      this.enrollmentApi.getAll().subscribe(enrAll => {
        if (!enrAll.success) return;
        const allEnrs = enrAll.data ?? [];

        this.siteProtocolApi.getAll({}).subscribe(spAll => {
          if (!spAll.success) return;
          const allSPs = spAll.data ?? [];

          this.protocolMilestones = activeProtos.map(p => {
            const end      = new Date(p.endDate);
            const days     = Math.max(0, Math.ceil((end.getTime() - now.getTime()) / 86400000));
            const mySPIds  = allSPs.filter((sp:any) => sp.protocolID === p.protocolID).map((sp:any) => sp.siteProtocolID);
            const protoEnrs = allEnrs.filter((e:any) => mySPIds.includes(e.siteProtocolID));
            const active   = protoEnrs.filter((e:any) => e.status === 'Active' || e.status === 'Completed').length;
            const total    = protoEnrs.length;
            return { title: p.title, pct: total > 0 ? Math.round((active / total) * 100) : 0, daysLeft: days };
          });
          this.cdr.detectChanges();
        });
      });
      this.cdr.detectChanges();
    });
    this.patientApi.getAll().subscribe(r => { if (r.success) { this.totalPatients = r.data.length; this.cdr.detectChanges(); }});
    this.enrollmentApi.getAll().subscribe(r => {
      if (!r.success) return;
      const enrs = r.data ?? [];
      this.activePatients     = enrs.filter((e:any) => e.status === 'Active').length;
      this.pendingWithdrawals = enrs.filter((e:any) => e.status === 'PendingWithdrawal').length;
      this.dropoutRate        = enrs.length > 0 ? Math.round((enrs.filter((e:any) => e.status === 'Withdrawn').length / enrs.length) * 1000) / 10 : 0;
      this.enrollFunnel = {
        registered: this.totalPatients,
        enrolled:   enrs.length,
        active:     this.activePatients,
        withdrawn:  enrs.filter((e:any) => e.status === 'Withdrawn').length
      };

      this.cdr.detectChanges();
    });
    this.visitApi.getAll().subscribe(r => {
      if (!r.success) return;
      const visits = r.data ?? [];
      const past   = visits.filter((v:any) => new Date(v.visitDate) <= new Date());
      this.visitCompliance  = past.length > 0 ? Math.round((past.filter((v:any) => v.status === 'Attended').length / past.length) * 1000) / 10 : 0;
      this.rescheduledRate  = visits.length > 0 ? Math.round((visits.filter((v:any) => v.status === 'Rescheduled').length / visits.length) * 1000) / 10 : 0;
      this.cdr.detectChanges();
    });
    // Site comparison — real enrollment% and visit% per site
    this.siteProtocolApi.getAll({}).subscribe(spRes => {
      if (!spRes.success) return;
      const sps = spRes.data ?? [];

      // Fetch all enrollments + visits once, then compute per site
      Promise.all([
        this.enrollmentApi.getAll().toPromise(),
        this.visitApi.getAll().toPromise()
      ]).then(([enrRes, visRes]: any[]) => {
        const allEnrs  = enrRes?.data  ?? [];
        const allVists = visRes?.data  ?? [];

        // Group siteProtocols by site name, pick unique sites
        const siteMap = new Map<string, number[]>();
        sps.forEach((sp:any) => {
          if (!sp.siteName) return;
          if (!siteMap.has(sp.siteName)) siteMap.set(sp.siteName, []);
          siteMap.get(sp.siteName)!.push(sp.siteProtocolID);
        });

        this.siteComparison = Array.from(siteMap.entries()).slice(0, 4).map(([name, spIds]) => {
          const siteEnrs  = allEnrs.filter((e:any)  => spIds.includes(e.siteProtocolID));
          const siteVists = allVists.filter((v:any) => {
            // match visits whose enrollment belongs to this site
            return siteEnrs.some((e:any) => e.enrollmentID === v.enrollmentID);
          });

          const total     = siteEnrs.length;
          const active    = siteEnrs.filter((e:any) => e.status === 'Active' || e.status === 'Completed').length;
          const pastVists = siteVists.filter((v:any) => new Date(v.visitDate) <= new Date());
          const attended  = pastVists.filter((v:any) => v.status === 'Attended').length;

          return {
            name,
            enrollPct: total > 0 ? Math.round((active / total) * 100) : 0,
            visitPct:  pastVists.length > 0 ? Math.round((attended / pastVists.length) * 100) : 0
          };
        });
        this.cdr.detectChanges();
      });
    });
  }

  // ── RO ─────────────────────────────────────────────────
  loadRO(): void {
    this.aeApi.getAll().subscribe(r => {
      if (!r.success) return;
      const aes = r.data ?? [];
      this.aeTotal         = aes.length;
      this.aeReported      = aes.filter((a:any) => a.status === 'Reported').length;
      this.aeUnderReview   = aes.filter((a:any) => a.status === 'UnderReview' || a.status === 'Under Review').length;
      this.aeResolved      = aes.filter((a:any) => a.status === 'Resolved').length;
      this.aeEscalated     = aes.filter((a:any) => a.status === 'Escalated').length;
      this.aeSevere        = aes.filter((a:any) => a.severity === 'Severe').length;
      this.aeCritical      = aes.filter((a:any) => a.severity === 'Critical').length;
      this.seriousAeRate   = aes.length > 0 ? Math.round(((this.aeSevere + this.aeCritical) / aes.length) * 1000) / 10 : 0;
      this.aeResolutionRate = aes.length > 0 ? Math.round((this.aeResolved / aes.length) * 1000) / 10 : 0;
      this.cdr.detectChanges();
    });
    this.deviationApi.getAll().subscribe(r => {
      if (!r.success) return;
      const devs = r.data ?? [];
      this.devTotal         = devs.length;
      this.devMinor         = devs.filter((d:any) => d.severity === 'Minor').length;
      this.devMajor         = devs.filter((d:any) => d.severity === 'Major').length;
      this.devCritical      = devs.filter((d:any) => d.severity === 'Critical').length;
      this.criticalDevCount = this.devCritical;
      this.devBacklog       = devs.filter((d:any) => d.status === 'Reported').length;
      const resolved        = devs.filter((d:any) => d.status === 'Resolved').length;
      this.devResolutionRate = devs.length > 0 ? Math.round((resolved / devs.length) * 1000) / 10 : 0;
      this.cdr.detectChanges();
    });
    this.documentApi.getAll().subscribe(r => {
      if (!r.success) return;
      const docs = r.data ?? [];
      this.docTotal       = docs.length;
      this.docApproved    = docs.filter((d:any) => d.status === 'Approved').length;
      this.docPending     = docs.filter((d:any) => d.status === 'Under Review').length;
      this.docApprovalRate = docs.length > 0 ? Math.round((this.docApproved / docs.length) * 1000) / 10 : 0;
      this.pendingDocs    = docs.filter((d:any) => d.status === 'Under Review').slice(0, 5);
      this.cdr.detectChanges();
    });
    this.protocolApi.getAll().subscribe(r => {
      if (r.success) { this.recentProtocols = (r.data ?? []).slice(0, 4); this.cdr.detectChanges(); }
    });
  }

  // ── DM ─────────────────────────────────────────────────
  loadDM(): void {
    this.aeApi.getAll().subscribe(r => {
      if (!r.success) return;
      const aes = r.data ?? [];
      this.aeTotal    = aes.length;
      this.aeMild     = aes.filter((a:any) => a.severity === 'Mild').length;
      this.aeModerate = aes.filter((a:any) => a.severity === 'Moderate').length;
      this.aeSevere   = aes.filter((a:any) => a.severity === 'Severe').length;
      this.aeBacklog  = aes.filter((a:any) => a.status === 'Reported').length;
      this.cdr.detectChanges();
    });
    this.deviationApi.getAll().subscribe(r => {
      if (!r.success) return;
      const devs = r.data ?? [];
      this.devMinor   = devs.filter((d:any) => d.severity === 'Minor').length;
      this.devMajor   = devs.filter((d:any) => d.severity === 'Major').length;
      this.devBacklog = devs.filter((d:any) => d.status === 'Reported').length;
      this.cdr.detectChanges();
    });
    this.visitApi.getAll().subscribe(r => {
      if (!r.success) return;
      const visits  = r.data ?? [];
      const attended = visits.filter((v:any) => v.status === 'Attended');
      const withNotes = attended.filter((v:any) => v.notes && v.notes.trim().length > 0);
      this.visitDataCompleteness = attended.length > 0 ? Math.round((withNotes.length / attended.length) * 1000) / 10 : 0;
      this.rescheduledRate = visits.length > 0 ? Math.round((visits.filter((v:any) => v.status === 'Rescheduled').length / visits.length) * 1000) / 10 : 0;
      this.cdr.detectChanges();
    });
    // Completeness per protocol — real visit notes % per protocol
    this.protocolApi.getAll().subscribe(pr => {
      if (!pr.success) return;
      const activeProtos = (pr.data ?? []).filter(p => p.status !== 'Archived').slice(0, 5);

      Promise.all([
        this.siteProtocolApi.getAll({}).toPromise(),
        this.enrollmentApi.getAll().toPromise(),
        this.visitApi.getAll().toPromise()
      ]).then(([spRes, enrRes, visRes]: any[]) => {
        const allSPs   = spRes?.data  ?? [];
        const allEnrs  = enrRes?.data ?? [];
        const allVists = visRes?.data ?? [];

        this.completenessPerProtocol = activeProtos.map(p => {
          const mySPIds  = allSPs.filter((sp:any) => sp.protocolID === p.protocolID).map((sp:any) => sp.siteProtocolID);
          const myEnrIds = allEnrs.filter((e:any)  => mySPIds.includes(e.siteProtocolID)).map((e:any) => e.enrollmentID);
          const myVists  = allVists.filter((v:any) => myEnrIds.includes(v.enrollmentID));
          const attended = myVists.filter((v:any)  => v.status === 'Attended');
          const withNotes = attended.filter((v:any) => v.notes && v.notes.trim().length > 0);
          const pct = attended.length > 0 ? Math.round((withNotes.length / attended.length) * 100) : 0;
          return { title: p.title, pct };
        });
        this.cdr.detectChanges();
      });
    });
    this.enrollmentApi.getAll().subscribe(r => {
      if (!r.success) return;
      this.activePatients = r.data.filter((e:any) => e.status === 'Active').length;
      this.cdr.detectChanges();
    });
  }

  // ── Investigator ───────────────────────────────────────
  loadInvestigator(): void {
    this.siteProtocolApi.getAll({ investigatorID: this.userId }).subscribe(spRes => {
      if (!spRes.success) return;
      const sps     = spRes.data ?? [];
      const spIds   = sps.map((sp:any) => sp.siteProtocolID) as number[];
      this.myProtocols = sps;

      if (spIds.length === 0) return;

      // Enrollments
      const enrCalls = spIds.map((id:number) => this.enrollmentApi.getAll({ siteProtocolId: id }).toPromise());
      Promise.all(enrCalls).then((results:any[]) => {
        const allEnrs = results.flatMap(r => r?.data ?? []);
        this.myActivePatients = allEnrs.filter((e:any) => e.status === 'Active').length;

        // Site progress per siteProtocol
        this.siteProgress = sps.slice(0, 3).map((sp:any) => {
          const spEnrs  = allEnrs.filter((e:any) => e.siteProtocolID === sp.siteProtocolID);
          const enrolled = spEnrs.filter((e:any) => e.status === 'Active' || e.status === 'Completed').length;
          const total    = Math.max(spEnrs.length, 1);
          return { protocol: sp.protocolTitle, site: sp.siteName, enrolled, total, pct: Math.round((enrolled / total) * 100) };
        });

        const today   = new Date();
        const weekOut = new Date(today.getTime() + 7 * 86400000);

        this.visitApi.getAll().subscribe(vr => {
          if (!vr.success) return;
          const visits = vr.data ?? [];

          // Filter to visits belonging to my enrollments
          const myEnrIds = new Set(allEnrs.map((e:any) => e.enrollmentID));
          const myVisits = visits.filter((v:any) => myEnrIds.has(v.enrollmentID));

          // Upcoming this week
          this.upcomingVisitsList = myVisits
            .filter((v:any) => {
              const d = new Date(v.visitDate);
              return (v.status === 'Scheduled' || v.status === 'Rescheduled') && d >= today && d <= weekOut;
            })
            .sort((a:any,b:any) => new Date(a.visitDate).getTime() - new Date(b.visitDate).getTime())
            .slice(0, 5)
            .map((v:any) => {
              const d     = new Date(v.visitDate);
              const isToday = d.toDateString() === today.toDateString();
              const isTomorrow = new Date(today.getTime() + 86400000).toDateString() === d.toDateString();
              const label = isToday ? 'Today' : isTomorrow ? 'Tomorrow' :
                d.toLocaleDateString('en-GB', { day:'numeric', month:'short' });
              return {
                date: label,
                patient: `Patient ${v.enrollmentID}`,
                label: v.visitName || 'Visit',
                urgency: isToday ? 'r' : isTomorrow ? 'a' : 'g'
              };
            });

          // Attendance rate
          const past      = myVisits.filter((v:any) => new Date(v.visitDate) <= today);
          const attended  = past.filter((v:any) => v.status === 'Attended').length;
          this.myVisitAttendance = past.length > 0 ? Math.round((attended / past.length) * 1000) / 10 : 0;

          // Missed patients
          const missedMap = new Map<number,number>();
          myVisits.filter((v:any) => v.status === 'Missed').forEach((v:any) => {
            const enr = allEnrs.find((e:any) => e.enrollmentID === v.enrollmentID);
            if (enr) missedMap.set(enr.patientID, (missedMap.get(enr.patientID) ?? 0) + 1);
          });
          this.missedPatients = Array.from(missedMap.entries())
            .map(([pid, count]) => ({ name: `PT-${pid}`, count }))
            .sort((a,b) => b.count - a.count).slice(0, 3);

          this.cdr.detectChanges();
        });

        this.cdr.detectChanges();
      });

      // My AEs
      this.aeApi.getAll().subscribe(r => {
        if (!r.success) return;
        const all = r.data ?? [];
        this.myAeReported = all.filter((a:any) => a.status === 'Reported').length;
        this.myAeResolved = all.filter((a:any) => a.status === 'Resolved').length;
        this.cdr.detectChanges();
      });
    });
  }

  // ── Helpers ────────────────────────────────────────────
  barW(pct: number): string { return Math.min(100, Math.max(0, pct)) + '%'; }
  barColor(pct: number): string {
    if (pct >= 75) return '#639922'; if (pct >= 50) return '#EF9F27'; return '#E24B4A';
  }
  aeBarW(count: number): string {
    const max = Math.max(this.aeMild, this.aeModerate, this.aeSevere, this.aeCritical, 1);
    return Math.round((count / max) * 100) + '%';
  }
  devBarW(count: number): string {
    const max = Math.max(this.devMinor, this.devMajor, this.devCritical, 1);
    return Math.round((count / max) * 100) + '%';
  }
  ragColor(r: string): string {
    return r === 'g' ? '#639922' : r === 'a' ? '#EF9F27' : '#E24B4A';
  }
  urgencyColor(u: string): string {
    return u === 'r' ? '#E24B4A' : u === 'a' ? '#EF9F27' : '#97C459';
  }
  protoBadge(status: string): string {
    const m: Record<string,string> = {
      'Ongoing':'db-badge-green','Upcoming':'db-badge-amber',
      'Completed':'db-badge-blue','Archived':'db-badge-gray'
    };
    return m[status] ?? 'db-badge-gray';
  }
  getDocAge(uploadedAt: string): string {
    const days = Math.floor((new Date().getTime() - new Date(uploadedAt).getTime()) / 86400000);
    return days === 0 ? 'Today' : days === 1 ? '1d ago' : `${days}d ago`;
  }
}