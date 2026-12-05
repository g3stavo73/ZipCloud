import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { formatDuration, formatMoney, formatRelative } from '../../core/format';
import {
  JOB_KIND_META,
  type Job,
  type JobKind,
  type JobStatus,
  type NewJobRequest,
} from '../../core/models';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { IconComponent } from '../../shared/icon/icon';
import { ModalComponent } from '../../shared/modal/modal';
import { StatCardComponent } from '../../shared/stat-card/stat-card';
import { StatusPillComponent } from '../../shared/status-pill/status-pill';

type JobFilter = 'all' | JobStatus;

@Component({
  selector: 'app-jobs',
  imports: [FormsModule, IconComponent, ModalComponent, StatCardComponent, StatusPillComponent],
  templateUrl: './jobs.html',
  styleUrl: './jobs.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobsPage {
  readonly api = inject(ZipCloudApi);

  readonly kindMeta = JOB_KIND_META;
  readonly money = formatMoney;
  readonly duration = formatDuration;
  readonly relative = formatRelative;

  readonly kinds: Array<{ id: JobKind; label: string }> = [
    { id: 'unreal', label: 'Unreal Engine' },
    { id: 'training', label: 'AI training' },
    { id: 'build', label: 'Build' },
    { id: 'render', label: 'Render' },
  ];

  readonly filters: Array<{ id: JobFilter; label: string }> = [
    { id: 'all', label: 'All' },
    { id: 'running', label: 'Running' },
    { id: 'queued', label: 'Queued' },
    { id: 'completed', label: 'Completed' },
    { id: 'failed', label: 'Failed' },
  ];

  readonly filter = signal<JobFilter>('all');
  readonly search = signal('');
  readonly modalOpen = signal(false);
  readonly draft = signal<NewJobRequest>({ name: '', kind: 'unreal', profileId: 'gpu-rtx4090' });

  readonly counts = computed<Record<JobFilter, number>>(() => {
    const jobs = this.api.jobs();
    return {
      all: jobs.length,
      running: jobs.filter((job) => job.status === 'running').length,
      queued: jobs.filter((job) => job.status === 'queued').length,
      completed: jobs.filter((job) => job.status === 'completed').length,
      failed: jobs.filter((job) => job.status === 'failed').length,
      cancelled: jobs.filter((job) => job.status === 'cancelled').length,
    };
  });

  readonly filteredJobs = computed(() => {
    const filter = this.filter();
    const query = this.search().trim().toLowerCase();
    return this.api.jobs().filter((job) => {
      const matchesFilter = filter === 'all' || job.status === filter;
      const matchesQuery =
        !query ||
        job.name.toLowerCase().includes(query) ||
        job.id.toLowerCase().includes(query) ||
        this.kindMeta[job.kind].label.toLowerCase().includes(query);
      return matchesFilter && matchesQuery;
    });
  });

  readonly jobSpend = computed(() =>
    this.api.jobs().reduce((total, job) => total + this.api.jobCost(job), 0),
  );
  readonly completedToday = computed(() => {
    const dayAgo = this.api.now() - 86_400_000;
    return this.api
      .jobs()
      .filter(
        (job) =>
          job.status === 'completed' && job.finishedAt && Date.parse(job.finishedAt) >= dayAgo,
      ).length;
  });

  openModal(): void {
    this.draft.set({ name: '', kind: 'unreal', profileId: 'gpu-rtx4090' });
    this.modalOpen.set(true);
  }

  updateName(value: string): void {
    this.draft.update((draft) => ({ ...draft, name: value }));
  }

  updateKind(value: string): void {
    this.draft.update((draft) => ({ ...draft, kind: value as JobKind }));
  }

  updateProfile(value: string): void {
    this.draft.update((draft) => ({ ...draft, profileId: value }));
  }

  onSearch(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
  }

  resultSummary(job: Job): string {
    if (!job.resultJson) {
      return '—';
    }
    try {
      const report = JSON.parse(job.resultJson) as {
        checksum?: number;
        wall_time_us?: number;
        matrix_size?: number;
      };
      const wall = report.wall_time_us ? `${(report.wall_time_us / 1000).toFixed(1)} ms` : '—';
      return `${report.matrix_size ?? '?'}² · ${wall} · checksum ${report.checksum ?? '—'}`;
    } catch {
      return 'report attached';
    }
  }

  async submit(): Promise<void> {
    if (await this.api.dispatchJob(this.draft())) {
      this.modalOpen.set(false);
    }
  }

  async cancel(job: Job): Promise<void> {
    await this.api.cancelJob(job.id);
  }

  async retry(job: Job): Promise<void> {
    await this.api.retryJob(job.id);
  }

  clearFilters(): void {
    this.filter.set('all');
    this.search.set('');
  }
}
