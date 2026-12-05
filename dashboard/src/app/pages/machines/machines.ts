import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { formatMoney, formatPreciseMoney, formatUptime } from '../../core/format';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { IconComponent } from '../../shared/icon/icon';
import { StatusPillComponent } from '../../shared/status-pill/status-pill';

@Component({
  selector: 'app-machines',
  imports: [RouterLink, IconComponent, StatusPillComponent],
  templateUrl: './machines.html',
  styleUrl: './machines.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MachinesPage {
  readonly api = inject(ZipCloudApi);
  readonly profiles = this.api.profiles;
  readonly money = formatMoney;
  readonly preciseMoney = formatPreciseMoney;
  readonly uptime = formatUptime;

  readonly runningCount = computed(() => this.api.runningMachines().length);
  readonly idleCount = computed(
    () => this.api.machines().filter((machine) => machine.status === 'idle').length,
  );
  readonly hourlyBurn = computed(() =>
    this.api.runningMachines().reduce((total, machine) => total + machine.hourlyRate, 0),
  );
  readonly vramOnline = computed(() =>
    this.api.runningMachines().reduce((total, machine) => total + machine.vramGb, 0),
  );

  start(profileId: string): void {
    void this.api.startMachine(profileId);
  }

  startFirstAvailable(): void {
    const free = this.profiles.find(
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

  stop(machineId: string): void {
    void this.api.stopMachine(machineId);
  }

  profileActiveCount(profileId: string): number {
    return this.api
      .machines()
      .filter(
        (machine) =>
          machine.profileId === profileId &&
          (machine.status === 'running' || machine.status === 'starting'),
      ).length;
  }

  isProfileActive(profileId: string): boolean {
    return this.profileActiveCount(profileId) > 0;
  }
}
