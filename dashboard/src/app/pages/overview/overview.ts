import {
  ChangeDetectionStrategy,
  Component,
  CUSTOM_ELEMENTS_SCHEMA,
  computed,
  inject,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { JOB_KIND_META } from '../../core/models';
import {
  formatDuration,
  formatMoney,
  formatNumber,
  formatPreciseMoney,
  formatRelative,
  formatUptime,
} from '../../core/format';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { IconComponent } from '../../shared/icon/icon';
import { StatCardComponent } from '../../shared/stat-card/stat-card';
import { StatusPillComponent } from '../../shared/status-pill/status-pill';

@Component({
  selector: 'app-overview',
  imports: [RouterLink, IconComponent, StatCardComponent, StatusPillComponent],
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  templateUrl: './overview.html',
  styleUrl: './overview.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OverviewPage {
  readonly api = inject(ZipCloudApi);

  readonly kindMeta = JOB_KIND_META;
  readonly money = formatMoney;
  readonly preciseMoney = formatPreciseMoney;
  readonly number = formatNumber;
  readonly uptime = formatUptime;
  readonly relative = formatRelative;
  readonly duration = formatDuration;

  readonly primaryMachine = computed(() => this.api.runningMachines()[0] ?? this.api.machines()[0]);
  readonly primaryProfile = computed(() => {
    const machine = this.primaryMachine();
    return machine ? this.api.profileFor(machine.profileId) : undefined;
  });

  readonly recentJobs = computed(() => this.api.jobs().slice(0, 5));
  readonly spendTotal = computed(() =>
    this.api.spendSeries().reduce((total, value) => total + value, 0),
  );
  readonly sparklinePoints = computed(() =>
    JSON.stringify(this.api.spendSeries().map((value) => Number(value.toFixed(2)))),
  );
  readonly sparklineLabels = computed(() => JSON.stringify(this.api.spendLabels()));

  readonly greeting = computed(() => {
    const hour = new Date(this.api.now()).getHours();
    if (hour < 12) return 'Good morning, Operator';
    if (hour < 18) return 'Good afternoon, Operator';
    return 'Good evening, Operator';
  });

  startRecommended(): void {
    void this.api.startMachine('gpu-rtx4090');
  }

  startFirstAvailable(): void {
    const free = this.api.profiles.find(
      (profile) =>
        !this.api
          .machines()
          .some(
            (machine) =>
              machine.profileId === profile.id &&
              (machine.status === 'running' || machine.status === 'starting'),
          ),
    );
    void this.api.startMachine(free?.id ?? 'gpu-rtx4090');
  }

  start(profileId: string): void {
    void this.api.startMachine(profileId);
  }

  stop(machineId: string): void {
    void this.api.stopMachine(machineId);
  }
}
