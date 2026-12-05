import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ZipCloudApi } from './zipcloud-api.service';

describe('ZipCloudApi demo mode', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
    localStorage.clear();
    localStorage.setItem('zipcloud.forceDemo', 'true');
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [provideHttpClient()] });
  });

  afterEach(() => {
    vi.useRealTimers();
    localStorage.clear();
  });

  it('seeds a demo fleet, jobs and usage', () => {
    const api = TestBed.inject(ZipCloudApi);

    expect(api.mode()).toBe('demo');
    expect(api.machines().length).toBe(2);
    expect(api.jobs().length).toBeGreaterThan(5);
    expect(api.usage().length).toBe(14);
    expect(api.todaySpend()).toBeGreaterThan(0);
    expect(api.budgetUsed()).toBeGreaterThan(0);
  });

  it('starts a machine and moves it to running', async () => {
    const api = TestBed.inject(ZipCloudApi);
    const before = api.machines().length;

    await api.startMachine('gpu-a100-80');
    expect(api.machines().length).toBe(before + 1);
    expect(api.machines().at(-1)?.status).toBe('starting');

    vi.advanceTimersByTime(2_500);
    expect(api.machines().at(-1)?.status).toBe('running');
    expect(api.machines().at(-1)?.startedAt).toBeTruthy();
  });

  it('allows multiple machines for the same profile', async () => {
    const api = TestBed.inject(ZipCloudApi);
    const before = api.machines().filter((machine) => machine.profileId === 'gpu-rtx4090').length;

    await api.startMachine('gpu-rtx4090');
    await api.startMachine('gpu-rtx4090');

    expect(api.machines().filter((machine) => machine.profileId === 'gpu-rtx4090')).toHaveLength(
      before + 2,
    );
  });

  it('stops a running machine and clears its uptime', async () => {
    const api = TestBed.inject(ZipCloudApi);

    await api.stopMachine('m-4090-01');
    expect(api.machines().find((machine) => machine.id === 'm-4090-01')?.status).toBe('stopping');

    vi.advanceTimersByTime(1_700);
    const machine = api.machines().find((item) => item.id === 'm-4090-01');
    expect(machine?.status).toBe('idle');
    expect(machine?.startedAt).toBeUndefined();
  });

  it('queues, cancels and retries a job', async () => {
    const api = TestBed.inject(ZipCloudApi);
    const before = api.jobs().length;

    expect(
      await api.dispatchJob({ name: 'Shader warmup', kind: 'unreal', profileId: 'gpu-rtx3090' }),
    ).toBe(true);
    expect(api.jobs().length).toBe(before + 1);
    const job = api.jobs()[0];
    expect(job.status).toBe('queued');

    await api.cancelJob(job.id);
    expect(api.jobs().find((item) => item.id === job.id)?.status).toBe('cancelled');

    await api.retryJob(job.id);
    expect(api.jobs().find((item) => item.id === job.id)?.status).toBe('queued');
  });

  it('rejects an empty job name', async () => {
    const api = TestBed.inject(ZipCloudApi);
    expect(await api.dispatchJob({ name: '   ', kind: 'build', profileId: 'cpu-build' })).toBe(
      false,
    );
  });

  it('gives jobs unique ids when dispatched in the same millisecond', async () => {
    const api = TestBed.inject(ZipCloudApi);
    vi.setSystemTime(new Date('2026-12-05T04:00:00Z'));

    await api.dispatchJob({ name: 'First', kind: 'build', profileId: 'cpu-build' });
    await api.dispatchJob({ name: 'Second', kind: 'build', profileId: 'cpu-build' });

    expect(api.jobs()[0].id).not.toBe(api.jobs()[1].id);
  });

  it('persists the monthly budget and API base', () => {
    const api = TestBed.inject(ZipCloudApi);

    api.setBudget(240);
    api.setApiBase('http://localhost:5080');

    expect(api.monthlyBudget()).toBe(240);
    expect(localStorage.getItem('zipcloud.budget')).toBe('240');
    expect(localStorage.getItem('zipcloud.apiBase')).toBe('http://localhost:5080');
  });
});

describe('ZipCloudApi live mode', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
    localStorage.clear();
    localStorage.setItem('zipcloud.forceDemo', 'false');
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    localStorage.clear();
  });

  it('does not invent utilization when the control plane has no telemetry', async () => {
    const api = TestBed.inject(ZipCloudApi);
    const http = TestBed.inject(HttpTestingController);

    http.expectOne('/api/health').flush({
      service: 'zipcloud-control',
      status: 'ok',
      version: '0.5.0',
    });
    await new Promise((resolve) => setTimeout(resolve, 0));

    http.expectOne('/api/machines').flush([
      {
        id: 'alloc-1',
        profileId: 'gpu-rtx4090',
        name: 'heavy-01',
        status: 'running',
        provider: 'local',
        region: 'eu-west-1',
        gpu: 'RTX 4090',
        vramGb: 24,
        cpu: '16 vCPU',
        ramGb: 64,
        storageGb: 1024,
        hourlyRate: 0.69,
        createdAt: '2026-12-05T10:00:00Z',
        startedAt: '2026-12-05T10:00:00Z',
      },
    ]);
    http.expectOne('/api/providers').flush([]);
    http.expectOne('/api/jobs').flush([]);
    http.expectOne('/api/usage').flush([]);
    await new Promise((resolve) => setTimeout(resolve, 0));
    http.expectOne('/api/compute/capacity').flush(ComputeCapacityFixture);
    http.expectOne('/api/compute/plans').flush([]);
    await new Promise((resolve) => setTimeout(resolve, 0));

    expect(api.mode()).toBe('live');
    expect(api.machines()[0].utilization).toEqual({
      gpu: 0,
      cpu: 0,
      ram: 0,
      source: 'unavailable',
    });
    expect(api.computeCapacity()?.logicalCores).toBe(4);
  });

  it('submits a compute plan and appends it to history', async () => {
    const api = TestBed.inject(ZipCloudApi);
    const http = TestBed.inject(HttpTestingController);

    http.expectOne('/api/health').flush({
      service: 'zipcloud-control',
      status: 'ok',
      version: '0.5.0',
    });
    await new Promise((resolve) => setTimeout(resolve, 0));
    http.expectOne('/api/machines').flush([]);
    http.expectOne('/api/providers').flush([]);
    http.expectOne('/api/jobs').flush([]);
    http.expectOne('/api/usage').flush([]);
    await new Promise((resolve) => setTimeout(resolve, 0));
    http.expectOne('/api/compute/capacity').flush(ComputeCapacityFixture);
    http.expectOne('/api/compute/plans').flush([]);
    await new Promise((resolve) => setTimeout(resolve, 0));

    const pending = api.planCompute({
      name: 'cpu plan',
      workload: 'cpu-matmul',
      framework: 'native-cli',
      cpuCores: 2,
      memoryMb: 512,
      acceleratorUnits: 0,
      gpuCount: 0,
      vramMb: 0,
    });
    const request = http.expectOne('/api/compute/plans');
    expect(request.request.method).toBe('POST');
    request.flush({
      id: 'plan-1',
      name: 'cpu plan',
      workload: 'cpu-matmul',
      framework: 'native-cli',
      cpuCores: 2,
      memoryMb: 512,
      acceleratorUnits: 0,
      gpuCount: 0,
      vramMb: 0,
      status: 'feasible',
      reasons: ['Request fits.'],
      planJson: '{}',
      createdAt: '2026-12-05T18:00:00Z',
    });

    const plan = await pending;
    expect(plan?.status).toBe('feasible');
    expect(api.computePlans()).toHaveLength(1);
  });
});

const ComputeCapacityFixture = {
  schema: 'zipcloud.compute.capacity/v1',
  generatedAt: '2026-12-05T18:00:00Z',
  source: 'avant',
  avantSchema: 'avant.fabric/v1',
  logicalCores: 4,
  hostMemoryTotalBytes: 8_589_934_592,
  hostMemoryAvailableBytes: 4_294_967_296,
  computePools: [],
  memoryPools: [],
  frameworkAdapters: [],
  workloads: ['cpu-matmul'],
  distributedExecution: false,
  reservations: false,
  cancellation: false,
  telemetry: 'process-local',
  limitations: [],
};
