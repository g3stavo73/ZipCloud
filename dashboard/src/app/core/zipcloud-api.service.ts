import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, OnDestroy, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';
import { createDemoJobs, createDemoMachines, createDemoUsage, MACHINE_PROFILES } from './demo-data';
import { isSameMonth, startOfDay } from './format';
import type {
  ConnectionMode,
  ComputeCapacity,
  ComputePlan,
  ControlJob,
  ControlMachine,
  DailyUsage,
  Health,
  Job,
  Machine,
  MachineProfile,
  MachineStatus,
  NewComputePlanRequest,
  ProviderStatus,
  NewJobRequest,
} from './models';
import { ToastService } from './toast.service';

const HOUR = 3_600_000;
const STORAGE = {
  apiBase: 'zipcloud.apiBase',
  budget: 'zipcloud.budget',
  forceDemo: 'zipcloud.forceDemo',
};

@Injectable({ providedIn: 'root' })
export class ZipCloudApi implements OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly toast = inject(ToastService);
  private readonly timers = new Set<ReturnType<typeof setTimeout>>();
  private readonly interval: ReturnType<typeof setInterval>;
  private readonly bootedAt = Date.now();
  private jobCounter = 0;

  readonly profiles: MachineProfile[] = MACHINE_PROFILES;

  readonly apiBase = signal(this.readText(STORAGE.apiBase, '/api'));
  readonly forceDemo = signal(this.readText(STORAGE.forceDemo, 'false') === 'true');
  readonly mode = signal<ConnectionMode>('demo');
  readonly status = signal<'connecting' | 'live' | 'demo'>('connecting');
  readonly health = signal<Health | null>(null);
  readonly providers = signal<ProviderStatus[]>([]);
  readonly computeCapacity = signal<ComputeCapacity | null>(null);
  readonly computePlans = signal<ComputePlan[]>([]);
  readonly computeLoading = signal(false);
  readonly computeError = signal<string | null>(null);
  readonly lastError = signal<string | null>(null);

  readonly machines = signal<Machine[]>(createDemoMachines(this.bootedAt));
  readonly jobs = signal<Job[]>(createDemoJobs(this.bootedAt));
  readonly usage = signal<DailyUsage[]>(createDemoUsage(this.bootedAt));
  readonly now = signal(Date.now());
  readonly monthlyBudget = signal(this.readNumber(STORAGE.budget, 160));

  readonly runningMachines = computed(() =>
    this.machines().filter(
      (machine) => machine.status === 'running' || machine.status === 'starting',
    ),
  );
  readonly activeMachines = computed(
    () =>
      this.machines().filter((machine) => machine.status !== 'idle' && machine.status !== 'offline')
        .length,
  );
  readonly runningJobs = computed(() => this.jobs().filter((job) => job.status === 'running'));
  readonly queuedJobs = computed(() => this.jobs().filter((job) => job.status === 'queued'));
  readonly activeJobs = computed(() =>
    this.jobs().filter((job) => job.status === 'running' || job.status === 'queued'),
  );

  readonly todayUsage = computed(() => this.usage().at(-1));
  readonly todayLiveCost = computed(() =>
    this.runningMachines().reduce((total, machine) => total + this.machineCostToday(machine), 0),
  );
  readonly todaySpend = computed(() => (this.todayUsage()?.cost ?? 0) + this.todayLiveCost());
  readonly todayHours = computed(() => {
    const liveHours = this.runningMachines().reduce(
      (total, machine) => total + this.machineHoursToday(machine),
      0,
    );
    return (this.todayUsage()?.hours ?? 0) + liveHours;
  });

  readonly monthSpend = computed(
    () =>
      this.usage()
        .filter((day) => isSameMonth(day.date, this.now()))
        .reduce((total, day) => total + day.cost, 0) + this.todayLiveCost(),
  );
  readonly budgetRemaining = computed(() => Math.max(0, this.monthlyBudget() - this.monthSpend()));
  readonly budgetUsed = computed(() =>
    Math.min(100, (this.monthSpend() / this.monthlyBudget()) * 100),
  );
  readonly projectedMonth = computed(() => {
    const date = new Date(this.now());
    const day = Math.max(1, date.getDate());
    const daysInMonth = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate();
    return (this.monthSpend() / day) * daysInMonth;
  });
  readonly averagePerDay = computed(() => {
    const date = new Date(this.now());
    return this.monthSpend() / Math.max(1, date.getDate());
  });

  readonly spendSeries = computed(() => {
    const days = this.usage();
    return days.map((day, index) =>
      index === days.length - 1 ? day.cost + this.todayLiveCost() : day.cost,
    );
  });
  readonly spendLabels = computed(() => this.usage().map((day) => day.label));
  readonly usageHoursSeries = computed(() => this.usage().map((day) => day.hours));

  constructor() {
    this.interval = setInterval(() => this.tick(), 1000);
    void this.connect();
  }

  ngOnDestroy(): void {
    clearInterval(this.interval);
    this.timers.forEach((timer) => clearTimeout(timer));
    this.timers.clear();
  }

  async connect(): Promise<boolean> {
    this.status.set('connecting');
    if (this.forceDemo()) {
      this.enterDemo('Demo mode is pinned on. Turn it off in Settings to reach the control plane.');
      return false;
    }

    const base = this.baseUrl();
    try {
      const health = await firstValueFrom(
        this.http.get<Health>(`${base}/health`).pipe(timeout(2500)),
      );
      this.health.set(health);
      await Promise.all([
        this.loadMachines(),
        this.loadProviders(),
        this.loadJobs(),
        this.loadUsage(),
      ]);
      this.mode.set('live');
      this.status.set('live');
      this.lastError.set(null);
      void this.refreshCompute();
      return true;
    } catch {
      if (this.mode() === 'live') this.loadDemoData();
      this.enterDemo('Control plane unreachable — showing demo data.');
      return false;
    }
  }

  async refreshCompute(): Promise<void> {
    if (this.mode() !== 'live') {
      this.computeCapacity.set(null);
      this.computePlans.set([]);
      this.computeError.set(null);
      return;
    }

    this.computeLoading.set(true);
    try {
      const [capacity, plans] = await Promise.all([
        firstValueFrom(
          this.http.get<ComputeCapacity>(`${this.baseUrl()}/compute/capacity`).pipe(timeout(8000)),
        ),
        firstValueFrom(
          this.http.get<ComputePlan[]>(`${this.baseUrl()}/compute/plans`).pipe(timeout(5000)),
        ),
      ]);
      this.computeCapacity.set(capacity);
      this.computePlans.set(plans);
      this.computeError.set(null);
    } catch (error) {
      this.computeCapacity.set(null);
      this.computePlans.set([]);
      this.computeError.set(this.errorMessage(error));
    } finally {
      this.computeLoading.set(false);
    }
  }

  async planCompute(request: NewComputePlanRequest): Promise<ComputePlan | null> {
    if (this.mode() !== 'live') {
      this.toast.push(
        'error',
        'Compute fabric is offline',
        'Connect the control plane with AvanT configured in Settings.',
      );
      return null;
    }

    try {
      const plan = await firstValueFrom(
        this.http
          .post<ComputePlan>(`${this.baseUrl()}/compute/plans`, request)
          .pipe(timeout(15000)),
      );
      this.computePlans.update((plans) => [plan, ...plans]);
      this.computeError.set(null);
      this.toast.push(
        plan.status === 'feasible' ? 'success' : 'info',
        plan.status === 'feasible' ? 'Compute plan feasible' : 'Compute plan rejected',
        plan.reasons[0] ?? plan.name,
      );
      return plan;
    } catch (error) {
      const message = this.errorMessage(error);
      this.computeError.set(message);
      this.toast.push('error', 'Compute plan failed', message);
      return null;
    }
  }

  setApiBase(value: string): void {
    const next = value.trim() || '/api';
    this.apiBase.set(next);
    this.writeText(STORAGE.apiBase, next);
  }

  setForceDemo(value: boolean, reconnect = true): void {
    this.forceDemo.set(value);
    this.writeText(STORAGE.forceDemo, String(value));
    if (value) {
      this.loadDemoData();
      this.enterDemo('Demo mode is pinned on. Turn it off in Settings to reach the control plane.');
    } else if (reconnect) {
      void this.connect();
    }
  }

  setBudget(value: number): void {
    const next = Math.min(10_000, Math.max(1, Math.round(value)));
    this.monthlyBudget.set(next);
    this.writeText(STORAGE.budget, String(next));
  }

  async startMachine(profileId: string): Promise<boolean> {
    const profile = this.profiles.find((item) => item.id === profileId);
    if (!profile) return false;

    if (this.mode() === 'live') {
      try {
        await firstValueFrom(
          this.http
            .post(`${this.baseUrl()}/machines/start?profile=${encodeURIComponent(profileId)}`, {})
            .pipe(timeout(5000)),
        );
        await this.loadMachines();
      } catch {
        this.toast.push(
          'error',
          'Control plane rejected the request',
          'Check the API endpoint in Settings.',
        );
        return false;
      }
      this.toast.push(
        'success',
        'Machine requested',
        `${profile.name} is starting in ${profile.region}.`,
      );
      return true;
    }

    const timestamp = Date.now();
    const machine: Machine = {
      id: `m-${profileId}-${timestamp}`,
      name: `heavy-${String(this.machines().length + 1).padStart(2, '0')}`,
      profileId,
      status: 'starting',
      region: profile.region,
      gpu: profile.gpu,
      vramGb: profile.vramGb,
      cpu: profile.cpu,
      ramGb: profile.ramGb,
      storageGb: profile.storageGb,
      hourlyRate: profile.hourlyRate,
      statusChangedAt: new Date(timestamp).toISOString(),
      utilization: { gpu: 0, cpu: 0, ram: 0, source: 'demo' },
    };
    this.machines.update((machines) => [...machines, machine]);
    this.toast.push(
      'success',
      'Machine requested',
      `${profile.name} is starting in ${profile.region}.`,
    );

    this.later(() => {
      this.machines.update((machines) =>
        machines.map((item) =>
          item.id === machine.id && item.status === 'starting'
            ? {
                ...item,
                status: 'running',
                startedAt: new Date().toISOString(),
                statusChangedAt: new Date().toISOString(),
                utilization: { gpu: 36, cpu: 24, ram: 41, source: 'demo' },
              }
            : item,
        ),
      );
    }, 2400);
    return true;
  }

  async stopMachine(id: string): Promise<void> {
    const machine = this.machines().find((item) => item.id === id);
    if (!machine) return;

    if (this.mode() === 'live') {
      try {
        await firstValueFrom(
          this.http
            .post(`${this.baseUrl()}/machines/stop?id=${encodeURIComponent(id)}`, {})
            .pipe(timeout(5000)),
        );
        await this.loadMachines();
        this.toast.push('info', 'Machine stopped', `${machine.name} was released.`);
      } catch {
        this.toast.push(
          'error',
          'Control plane rejected the request',
          'The machine may still be running.',
        );
      }
      return;
    }

    this.machines.update((machines) =>
      machines.map((item) =>
        item.id === id
          ? { ...item, status: 'stopping', statusChangedAt: new Date().toISOString() }
          : item,
      ),
    );
    this.toast.push('info', 'Stopping machine', `${machine.name} is being released.`);

    this.later(() => {
      this.machines.update((machines) =>
        machines.map((item) =>
          item.id === id && item.status === 'stopping'
            ? {
                ...item,
                status: 'idle',
                startedAt: undefined,
                statusChangedAt: new Date().toISOString(),
                utilization: { gpu: 0, cpu: 0, ram: 0, source: 'demo' },
              }
            : item,
        ),
      );
    }, 1600);
  }

  async dispatchJob(request: NewJobRequest): Promise<boolean> {
    const name = request.name.trim();
    if (!name) return false;

    if (this.mode() === 'live') {
      try {
        await firstValueFrom(
          this.http
            .post(`${this.baseUrl()}/jobs`, {
              name,
              kind: request.kind,
              profileId: request.profileId,
            })
            .pipe(timeout(5000)),
        );
        await this.loadJobs();
        this.toast.push('success', 'Job queued', `${name} is waiting for a machine.`);
        return true;
      } catch {
        this.toast.push(
          'error',
          'Control plane rejected the request',
          'Check the API endpoint in Settings.',
        );
        return false;
      }
    }

    const job: Job = {
      id: `job-${Date.now().toString().slice(-6)}-${++this.jobCounter}`,
      name,
      kind: request.kind,
      profileId: request.profileId,
      status: 'queued',
      progress: 0,
      queuedAt: new Date().toISOString(),
      cost: 0,
    };
    this.jobs.update((jobs) => [job, ...jobs]);
    this.toast.push('success', 'Job queued', `${job.name} is waiting for a machine.`);
    return true;
  }

  async cancelJob(id: string): Promise<void> {
    const job = this.jobs().find((item) => item.id === id);
    if (!job || (job.status !== 'queued' && job.status !== 'running')) return;

    if (this.mode() === 'live') {
      try {
        await firstValueFrom(
          this.http
            .post(`${this.baseUrl()}/jobs/${encodeURIComponent(id)}/cancel`, {})
            .pipe(timeout(5000)),
        );
        await this.loadJobs();
        this.toast.push('info', 'Job cancelled', job.name);
      } catch {
        this.toast.push('error', 'Could not cancel job', 'The job may still be running.');
      }
      return;
    }

    this.jobs.update((jobs) =>
      jobs.map((item) =>
        item.id === id
          ? { ...item, status: 'cancelled', finishedAt: new Date().toISOString() }
          : item,
      ),
    );
    this.toast.push('info', 'Job cancelled', job.name);
  }

  async retryJob(id: string): Promise<void> {
    const job = this.jobs().find((item) => item.id === id);
    if (!job) return;

    if (this.mode() === 'live') {
      try {
        await firstValueFrom(
          this.http
            .post(`${this.baseUrl()}/jobs/${encodeURIComponent(id)}/retry`, {})
            .pipe(timeout(5000)),
        );
        await this.loadJobs();
        this.toast.push('info', 'Job re-queued', job.name);
      } catch {
        this.toast.push('error', 'Could not retry job', 'Check the control plane connection.');
      }
      return;
    }

    this.jobs.update((jobs) =>
      jobs.map((item) =>
        item.id === id
          ? {
              ...item,
              status: 'queued',
              progress: 0,
              cost: 0,
              startedAt: undefined,
              finishedAt: undefined,
              queuedAt: new Date().toISOString(),
            }
          : item,
      ),
    );
    this.toast.push('info', 'Job re-queued', job.name);
  }

  resetDemo(): void {
    this.loadDemoData();
    this.enterDemo('Demo data was reset.');
    this.toast.push('success', 'Demo data reset');
  }

  profileFor(profileId: string): MachineProfile | undefined {
    return this.profiles.find((profile) => profile.id === profileId);
  }

  machineCost(machine: Machine): number {
    if (!machine.startedAt) return 0;
    return (Math.max(0, this.now() - Date.parse(machine.startedAt)) / HOUR) * machine.hourlyRate;
  }

  machineCostToday(machine: Machine): number {
    if (!machine.startedAt) return 0;
    const start = Math.max(Date.parse(machine.startedAt), startOfDay(this.now()));
    return (Math.max(0, this.now() - start) / HOUR) * machine.hourlyRate;
  }

  machineHoursToday(machine: Machine): number {
    if (!machine.startedAt) return 0;
    const start = Math.max(Date.parse(machine.startedAt), startOfDay(this.now()));
    return Math.max(0, this.now() - start) / HOUR;
  }

  jobDuration(job: Job): number {
    if (!job.startedAt) return 0;
    const end = job.finishedAt ? Date.parse(job.finishedAt) : this.now();
    return Math.max(0, (end - Date.parse(job.startedAt)) / 1000);
  }

  jobCost(job: Job): number {
    if (job.cost > 0) return job.cost;
    if (!job.startedAt) return 0;
    const rate = this.profileFor(job.profileId)?.hourlyRate ?? 0;
    return (this.jobDuration(job) / 3600) * rate;
  }

  snapshot(): unknown {
    return {
      exportedAt: new Date().toISOString(),
      mode: this.mode(),
      apiBase: this.apiBase(),
      budget: this.monthlyBudget(),
      machines: this.machines(),
      jobs: this.jobs(),
      usage: this.usage(),
    };
  }

  private tick(): void {
    this.now.set(Date.now());
    if (this.mode() !== 'demo') return;

    const timestamp = Date.now();
    this.machines.update((machines) =>
      machines.map((machine) => {
        if (
          machine.status === 'starting' &&
          timestamp - Date.parse(machine.statusChangedAt) > 2400
        ) {
          return {
            ...machine,
            status: 'running' as MachineStatus,
            startedAt: new Date(timestamp).toISOString(),
            statusChangedAt: new Date(timestamp).toISOString(),
            utilization: { gpu: 36, cpu: 24, ram: 41, source: 'demo' },
          };
        }
        if (
          machine.status === 'stopping' &&
          timestamp - Date.parse(machine.statusChangedAt) > 1600
        ) {
          return {
            ...machine,
            status: 'idle' as MachineStatus,
            startedAt: undefined,
            statusChangedAt: new Date(timestamp).toISOString(),
            utilization: { gpu: 0, cpu: 0, ram: 0, source: 'demo' },
          };
        }
        if (machine.status === 'running') {
          return {
            ...machine,
            utilization: {
              gpu: jitter(machine.utilization.gpu, 32, 97),
              cpu: jitter(machine.utilization.cpu, 18, 88),
              ram: jitter(machine.utilization.ram, 28, 84),
              source: 'demo',
            },
          };
        }
        return machine;
      }),
    );

    this.jobs.update((jobs) =>
      jobs.map((job) => {
        if (job.status !== 'running') return job;
        const next = Math.min(100, job.progress + 0.12 + Math.random() * 0.3);
        if (next >= 100) {
          return {
            ...job,
            progress: 100,
            status: 'completed',
            finishedAt: new Date(timestamp).toISOString(),
          };
        }
        const rate = this.profileFor(job.profileId)?.hourlyRate ?? 0;
        return { ...job, progress: next, cost: job.cost + rate / 3600 };
      }),
    );

    if (this.jobs().filter((job) => job.status === 'running').length < 2) {
      const queued = this.jobs().find((job) => job.status === 'queued');
      if (queued) {
        this.jobs.update((jobs) =>
          jobs.map((job) =>
            job.id === queued.id
              ? {
                  ...job,
                  status: 'running',
                  progress: 1,
                  startedAt: new Date(timestamp).toISOString(),
                }
              : job,
          ),
        );
      }
    }
  }

  private loadDemoData(): void {
    const now = Date.now();
    this.machines.set(createDemoMachines(now));
    this.jobs.set(createDemoJobs(now));
    this.usage.set(createDemoUsage(now));
  }

  async refreshProviders(): Promise<void> {
    try {
      await this.loadProviders();
    } catch {
      this.toast.push(
        'error',
        'Provider status unavailable',
        'Check the control plane connection.',
      );
    }
  }

  private async loadProviders(): Promise<void> {
    const providers = await firstValueFrom(
      this.http.get<ProviderStatus[]>(`${this.baseUrl()}/providers`).pipe(timeout(2500)),
    );
    this.providers.set(providers);
  }

  private async loadJobs(): Promise<void> {
    const jobs = await firstValueFrom(
      this.http.get<ControlJob[]>(`${this.baseUrl()}/jobs`).pipe(timeout(2500)),
    );
    this.jobs.set(
      jobs.map((job) => ({
        id: job.id,
        name: job.name,
        kind: job.kind,
        profileId: job.profileId,
        machineId: job.allocationId,
        status: job.status,
        progress: job.progress,
        queuedAt: job.queuedAt,
        startedAt: job.startedAt,
        finishedAt: job.finishedAt,
        cost: job.cost,
        resultJson: job.resultJson,
      })),
    );
  }

  private async loadUsage(): Promise<void> {
    const usage = await firstValueFrom(
      this.http.get<DailyUsage[]>(`${this.baseUrl()}/usage`).pipe(timeout(2500)),
    );
    this.usage.set(usage);
  }

  private async loadMachines(): Promise<void> {
    const machines = await firstValueFrom(
      this.http.get<ControlMachine[]>(`${this.baseUrl()}/machines`).pipe(timeout(2500)),
    );
    this.machines.set(machines.map((machine) => this.fromControl(machine)));
  }

  private fromControl(machine: ControlMachine): Machine {
    const profile = this.profileFor(machine.profileId ?? machine.id) ?? this.profiles[0];
    const status: MachineStatus =
      machine.status === 'running' || machine.status === 'starting' || machine.status === 'stopping'
        ? machine.status
        : 'idle';
    const existing = this.machines().find((item) => item.id === machine.id);
    const now = new Date().toISOString();
    return {
      id: machine.id,
      name: machine.name || machine.id,
      profileId: profile.id,
      status,
      region: machine.region || profile.region,
      gpu: machine.gpu || profile.gpu,
      vramGb: machine.vramGb || profile.vramGb,
      cpu: machine.cpu || profile.cpu,
      ramGb: machine.ramGb || profile.ramGb,
      storageGb: machine.storageGb || profile.storageGb,
      hourlyRate: machine.hourlyRate ?? profile.hourlyRate,
      startedAt:
        status === 'running' ? (machine.startedAt ?? existing?.startedAt ?? now) : undefined,
      statusChangedAt: machine.startedAt ?? existing?.statusChangedAt ?? now,
      utilization: {
        gpu: 0,
        cpu: 0,
        ram: 0,
        source: 'unavailable',
      },
    };
  }

  private enterDemo(reason: string): void {
    this.mode.set('demo');
    this.status.set('demo');
    this.lastError.set(reason);
    this.computeCapacity.set(null);
    this.computePlans.set([]);
    this.computeError.set(null);
  }

  private errorMessage(error: unknown): string {
    if (typeof error === 'object' && error !== null && 'error' in error) {
      const payload = (error as { error?: unknown }).error;
      if (typeof payload === 'string') return payload;
      if (typeof payload === 'object' && payload !== null && 'error' in payload) {
        const message = (payload as { error?: unknown }).error;
        if (typeof message === 'string') return message;
      }
    }
    return 'The control plane did not return a compute response.';
  }

  private baseUrl(): string {
    const value = this.apiBase().trim().replace(/\/+$/, '');
    return value || '/api';
  }

  private later(callback: () => void, delay: number): void {
    const timer = setTimeout(() => {
      this.timers.delete(timer);
      callback();
    }, delay);
    this.timers.add(timer);
  }

  private readText(key: string, fallback: string): string {
    try {
      return globalThis.localStorage?.getItem(key) ?? fallback;
    } catch {
      return fallback;
    }
  }

  private readNumber(key: string, fallback: number): number {
    const value = Number(this.readText(key, ''));
    return Number.isFinite(value) && value > 0 ? value : fallback;
  }

  private writeText(key: string, value: string): void {
    try {
      globalThis.localStorage?.setItem(key, value);
    } catch {
      // Non-persistent settings still work for the current session.
    }
  }
}

function jitter(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value + (Math.random() * 6 - 3)));
}
