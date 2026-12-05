import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import type { WritableSignal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { formatBytes, formatRelative } from '../../core/format';
import type { ComputePlan, NewComputePlanRequest } from '../../core/models';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { IconComponent } from '../../shared/icon/icon';
import { StatusPillComponent } from '../../shared/status-pill/status-pill';

@Component({
  selector: 'app-compute',
  imports: [FormsModule, RouterLink, IconComponent, StatusPillComponent],
  templateUrl: './compute.html',
  styleUrl: './compute.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComputePage {
  readonly api = inject(ZipCloudApi);
  readonly bytes = formatBytes;
  readonly relative = formatRelative;

  readonly planName = signal('cpu-ai-plan');
  readonly workload = signal('cpu-matmul');
  readonly framework = signal('native-cli');
  readonly cpuCores = signal(2);
  readonly memoryMb = signal(512);
  readonly acceleratorUnits = signal(0);
  readonly gpuCount = signal(0);
  readonly vramMb = signal(0);
  readonly submitting = signal(false);
  readonly lastPlan = signal<ComputePlan | null>(null);

  readonly capacity = computed(() => this.api.computeCapacity());
  readonly cpuPool = computed(() =>
    this.capacity()?.computePools.find((pool) => pool.id === 'cpu-ai'),
  );
  readonly acceleratorPool = computed(() =>
    this.capacity()?.computePools.find((pool) => pool.id === 'accelerator-ai'),
  );

  constructor() {
    void this.api.refreshCompute();
  }

  refresh(): void {
    void this.api.refreshCompute();
  }

  setText(target: WritableSignal<string>, value: string): void {
    target.set(value);
  }

  setNumber(target: WritableSignal<number>, value: string | number): void {
    const parsed = Number(value);
    target.set(Number.isFinite(parsed) ? Math.max(0, parsed) : 0);
  }

  async submit(): Promise<void> {
    if (this.api.mode() !== 'live' || this.submitting()) return;
    this.submitting.set(true);
    try {
      const request: NewComputePlanRequest = {
        name: this.planName().trim() || 'ai-plan',
        workload: this.workload(),
        framework: this.framework(),
        cpuCores: Math.max(1, Math.round(this.cpuCores())),
        memoryMb: Math.max(1, Math.round(this.memoryMb())),
        acceleratorUnits: Math.max(0, Math.round(this.acceleratorUnits())),
        gpuCount: Math.max(0, Math.round(this.gpuCount())),
        vramMb: Math.max(0, Math.round(this.vramMb())),
      };
      const plan = await this.api.planCompute(request);
      if (plan) this.lastPlan.set(plan);
    } finally {
      this.submitting.set(false);
    }
  }

  planStatus(plan: ComputePlan): 'running' | 'failed' {
    return plan.status === 'feasible' ? 'running' : 'failed';
  }

  planLabel(plan: ComputePlan): string {
    return plan.status === 'feasible' ? 'Feasible' : 'Rejected';
  }

  planResources(plan: ComputePlan): string {
    const parts = [`${plan.cpuCores} cores`, `${plan.memoryMb} MB`];
    if (plan.acceleratorUnits > 0) parts.push(`${plan.acceleratorUnits} artificial units`);
    if (plan.gpuCount > 0) parts.push(`${plan.gpuCount} GPU request`);
    if (plan.vramMb > 0) parts.push(`${plan.vramMb} MB VRAM request`);
    return parts.join(' · ');
  }
}
