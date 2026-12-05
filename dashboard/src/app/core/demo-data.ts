import type { DailyUsage, Job, Machine, MachineProfile } from './models';

export const MACHINE_PROFILES: MachineProfile[] = [
  {
    id: 'gpu-rtx4090',
    name: 'RTX 4090',
    tagline: 'The default heavy hitter',
    gpu: 'RTX 4090',
    vramGb: 24,
    cpu: '16 vCPU',
    ramGb: 64,
    storageGb: 1024,
    hourlyRate: 0.69,
    region: 'eu-west-1',
    badge: 'Recommended',
    available: true,
  },
  {
    id: 'gpu-rtx3090',
    name: 'RTX 3090',
    tagline: 'Budget GPU for smaller jobs',
    gpu: 'RTX 3090',
    vramGb: 24,
    cpu: '12 vCPU',
    ramGb: 48,
    storageGb: 750,
    hourlyRate: 0.44,
    region: 'eu-west-1',
    available: true,
  },
  {
    id: 'gpu-a100-80',
    name: 'A100 80 GB',
    tagline: 'Large models and long context',
    gpu: 'A100 SXM',
    vramGb: 80,
    cpu: '32 vCPU',
    ramGb: 128,
    storageGb: 2048,
    hourlyRate: 1.89,
    region: 'eu-central-1',
    badge: 'AI training',
    available: true,
  },
  {
    id: 'cpu-build',
    name: 'Build node',
    tagline: 'No GPU, all cores',
    gpu: 'No GPU',
    vramGb: 0,
    cpu: '32 vCPU',
    ramGb: 128,
    storageGb: 2048,
    hourlyRate: 0.19,
    region: 'eu-west-1',
    badge: 'Best value',
    available: true,
  },
];

const iso = (millis: number): string => new Date(millis).toISOString();
const MINUTE = 60_000;
const HOUR = 60 * MINUTE;

export function createDemoMachines(now: number): Machine[] {
  return [
    {
      id: 'm-4090-01',
      name: 'heavy-01',
      profileId: 'gpu-rtx4090',
      status: 'running',
      region: 'eu-west-1',
      gpu: 'RTX 4090',
      vramGb: 24,
      cpu: '16 vCPU',
      ramGb: 64,
      storageGb: 1024,
      hourlyRate: 0.69,
      startedAt: iso(now - (2 * HOUR + 14 * MINUTE + 9_000)),
      statusChangedAt: iso(now - (2 * HOUR + 14 * MINUTE + 9_000)),
      utilization: { gpu: 78, cpu: 46, ram: 61, source: 'demo' },
    },
    {
      id: 'm-3090-01',
      name: 'heavy-02',
      profileId: 'gpu-rtx3090',
      status: 'idle',
      region: 'eu-west-1',
      gpu: 'RTX 3090',
      vramGb: 24,
      cpu: '12 vCPU',
      ramGb: 48,
      storageGb: 750,
      hourlyRate: 0.44,
      statusChangedAt: iso(now - 3 * HOUR),
      utilization: { gpu: 0, cpu: 0, ram: 0, source: 'demo' },
    },
  ];
}

export function createDemoJobs(now: number): Job[] {
  return [
    {
      id: 'job-1042',
      name: 'Unreal shader compile',
      kind: 'build',
      profileId: 'gpu-rtx4090',
      machineId: 'm-4090-01',
      status: 'running',
      progress: 64,
      queuedAt: iso(now - 50 * MINUTE),
      startedAt: iso(now - 38 * MINUTE),
      cost: 0.44,
    },
    {
      id: 'job-1041',
      name: 'Luna-1 fine-tune · 7B',
      kind: 'training',
      profileId: 'gpu-rtx4090',
      machineId: 'm-4090-01',
      status: 'running',
      progress: 38,
      queuedAt: iso(now - 2 * HOUR - 6 * MINUTE),
      startedAt: iso(now - 2 * HOUR),
      cost: 1.54,
    },
    {
      id: 'job-1040',
      name: 'City sample · light bake',
      kind: 'render',
      profileId: 'gpu-rtx4090',
      status: 'queued',
      progress: 0,
      queuedAt: iso(now - 6 * MINUTE),
      cost: 0,
    },
    {
      id: 'job-1039',
      name: 'Engine build · Win64',
      kind: 'build',
      profileId: 'gpu-rtx4090',
      machineId: 'm-4090-01',
      status: 'completed',
      progress: 100,
      queuedAt: iso(now - 5 * HOUR - 10 * MINUTE),
      startedAt: iso(now - 5 * HOUR),
      finishedAt: iso(now - 4 * HOUR - 36 * MINUTE),
      cost: 0.28,
    },
    {
      id: 'job-1038',
      name: 'Luna-1 eval suite',
      kind: 'training',
      profileId: 'gpu-rtx4090',
      status: 'completed',
      progress: 100,
      queuedAt: iso(now - 7 * HOUR),
      startedAt: iso(now - 6 * HOUR - 40 * MINUTE),
      finishedAt: iso(now - 5 * HOUR - 20 * MINUTE),
      cost: 0.91,
    },
    {
      id: 'job-1037',
      name: 'Texture import batch',
      kind: 'unreal',
      profileId: 'gpu-rtx3090',
      status: 'failed',
      progress: 72,
      queuedAt: iso(now - 9 * HOUR),
      startedAt: iso(now - 8 * HOUR - 45 * MINUTE),
      finishedAt: iso(now - 8 * HOUR - 20 * MINUTE),
      cost: 0.19,
    },
    {
      id: 'job-1036',
      name: 'City sample · shader build',
      kind: 'unreal',
      profileId: 'gpu-rtx4090',
      status: 'completed',
      progress: 100,
      queuedAt: iso(now - 26 * HOUR),
      startedAt: iso(now - 25 * HOUR - 40 * MINUTE),
      finishedAt: iso(now - 24 * HOUR - 55 * MINUTE),
      cost: 0.52,
    },
  ];
}

export function createDemoUsage(now: number): DailyUsage[] {
  const costs = [2.4, 3.1, 1.8, 4.2, 3.6, 5.1, 4.4, 2.8, 3.9, 5.6, 4.1, 2.9, 4.8, 3.4];
  const hours = [3.5, 4.5, 2.6, 6.1, 5.2, 7.4, 6.4, 4.1, 5.7, 8.1, 5.9, 4.2, 7.0, 4.9];
  const jobs = [1, 2, 1, 3, 2, 4, 3, 2, 3, 4, 3, 2, 3, 2];
  const formatter = new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric' });

  const dayStart = new Date(now);
  dayStart.setHours(0, 0, 0, 0);
  const elapsedHours = Math.max(0, (now - dayStart.getTime()) / HOUR);
  // Leave room for the 2h14m the demo machine has already been running today.
  const baseHours = Math.max(0.4, elapsedHours - 2.24);

  return costs.map((cost, index) => {
    const date = new Date(now);
    date.setDate(date.getDate() - (costs.length - 1 - index));
    date.setHours(12, 0, 0, 0);
    const isToday = index === costs.length - 1;
    return {
      date: date.toISOString().slice(0, 10),
      label: formatter.format(date),
      hours: isToday ? Number(baseHours.toFixed(1)) : hours[index],
      cost: isToday ? Number((baseHours * 0.69).toFixed(2)) : cost,
      jobs: isToday ? 2 : jobs[index],
    };
  });
}
